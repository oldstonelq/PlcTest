using PlcTest.Client.ClientInterface;
using PlcTest.Models;
using PlcTest.Protocols;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PlcTest.Client.PlcClient
{
    /// <summary>
    /// PLC 客户端通用实现：持有通讯对象与协议对象，负责连接/断开、心跳重连、
    /// 8 个读写的“拼包 → 发送 → 解析”骨架，以及把通讯/协议异常收敛为失败 Result。
    /// 厂商差异通过组合注入：通讯方式 + 协议实现；位/字能否访问由协议声明的
    /// <see cref="IPlcClientProtocol.GetAreaAccess"/> 决定，客户端不再自带第二套规则。
    /// </summary>
    public class CommunicationPlcClient : IPlcClient
    {
        /// <summary>
        /// 通讯方式接口
        /// </summary>
        protected IClientCommunication _comm;
        /// <summary>
        /// 通讯协议接口
        /// </summary>
        protected IPlcClientProtocol _communicationProtocol;

        /// <summary>
        /// 当前使用的协议实例（只读）。
        /// 调用方要按厂商配置协议参数时用它，例如：
        /// <c>(client.Protocol as IDataFormatConfigurable).DataFormat = DataFormat.BADC;</c>
        /// </summary>
        public IPlcClientProtocol Protocol
        {
            get { return _communicationProtocol; }
        }

        // 协议的流水号、响应校验和分段计划属于同一笔事务，不能只锁传输层的收发。
        private readonly object _transactionGate = new object();
        private volatile bool _sessionReady;
        private CancellationTokenSource _cts;
        /// <summary>
        /// 心跳线程
        /// </summary>
        private Task _connectTask;
        /// <summary>
        /// 显示交互信息
        /// </summary>
        public event Action<string> MessageLogged;
        /// <summary>
        /// 结构化通讯帧事件（方向 + 原始字节），供报文视图着色与复制。
        /// </summary>
        public event Action<CommFrame> FrameLogged;

        /// <summary>
        /// 供子类在握手等额外流程中输出通讯日志（事件只能在声明类内触发）。
        /// 同时抛给旧字符串事件和新帧事件，界面订阅任意一个都能收到。
        /// </summary>
        protected void RaiseCommMessage(string message)
        {
            RaiseCommFrame(CommFrame.Note(message));
        }

        /// <summary>
        /// 抛一条收发帧：<c>MessageLogged</c> 收到与原来逐字相同的文本，
        /// <c>FrameLogged</c> 额外带上方向与原始字节。
        /// </summary>
        /// <param name="frame">帧</param>
        protected void RaiseCommFrame(CommFrame frame)
        {
            frame?.Publish(MessageLogged, FrameLogged);
        }

        /// <summary>
        /// 连接状态
        /// </summary>
        public bool IsConnected => _sessionReady && _comm.IsConnected;

        /// <summary>
        /// 当前协议支持的软元件区域（界面只展示这些，避免出现这台 PLC 上不存在的软元件）。
        /// </summary>
        /// <returns>受支持的区域，按枚举声明顺序</returns>
        public IReadOnlyList<MemoryArea> GetSupportedAreas()
        {
            var areas = new List<MemoryArea>();
            foreach (MemoryArea area in Enum.GetValues(typeof(MemoryArea)))
            {
                AreaAccess access;
                if (TryGetAreaAccess(area, out access))
                {
                    areas.Add(area);
                }
            }
            return areas;
        }

        /// <summary>
        /// 该区域在当前协议下允许的访问方式。
        /// </summary>
        /// <param name="area">软元件区域</param>
        /// <returns>允许的访问方式</returns>
        public AreaAccess GetAreaAccess(MemoryArea area)
        {
            if (_communicationProtocol == null)
            {
                throw new InvalidOperationException("协议未初始化，无法查询软元件区域");
            }
            return _communicationProtocol.GetAreaAccess(area);
        }

        /// <summary>
        /// 探测协议是否认识该区域——各协议支持的软元件范围不同，认不出的会抛异常。
        /// </summary>
        private bool TryGetAreaAccess(MemoryArea area, out AreaAccess access)
        {
            access = AreaAccess.None;
            if (_communicationProtocol == null)
            {
                return false;
            }
            try
            {
                access = _communicationProtocol.GetAreaAccess(area);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }


        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="comm">通讯方式</param>
        /// <param name="protocol">协议实现</param>
        public CommunicationPlcClient(IClientCommunication comm, IPlcClientProtocol protocol)
        {
            _comm = comm ?? throw new ArgumentNullException(nameof(comm));
            _communicationProtocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
            // 无握手协议可直接复用调用方已打开的传输；需要握手的必须经 Connect 建立会话。
            _sessionReady = !RequiresHandshake;
        }

        private bool RequiresHandshake => _communicationProtocol is IS7SessionProtocol
            || _communicationProtocol is IOmronFinsClientProtocol;

        #region 公有方法
        /// <summary>
        /// 连接方法：同步建立连接，成功后再启动后台心跳（断线自动重连）。
        /// </summary>
        /// <returns>连接结果；失败时 ErrorMsg 为具体原因（超时、IP 错误等）</returns>
        public virtual Result<bool> Connect()
        {
            if (Monitor.IsEntered(_transactionGate))
                return Result<bool>.Fail("不能在通讯回调内重入连接", ErrorKind.Validation);
            lock (_transactionGate)
            {
                var result = OpenSession();
                if (result.IsSuccess) StartHeartBeat();
                return result;
            }
        }

        // 首连和自动重连共用此入口。仅在事务锁内执行，成功之前不对外公布就绪。
        private Result<bool> OpenSession()
        {
            try
            {
                if (IsConnected) return Result<bool>.Success(true);
                ResetSession();
                if (!_comm.IsConnected) _comm.ConnectServer();
                if (!_comm.IsConnected)
                    return Result<bool>.Fail("连接失败: 通讯对象未能建立连接", ErrorKind.Transport);
                var result = EstablishSession();
                if (!result.IsSuccess) return result;
                if (!_comm.IsConnected)
                    return Result<bool>.Fail("握手期间连接已断开", ErrorKind.Transport);
                _sessionReady = true;
                return result;
            }
            catch (Exception ex)
            {
                _sessionReady = false;
                return Result<bool>.Fail("连接失败: " + ex.Message, ErrorKind.Transport);
            }
            finally
            {
                if (!_sessionReady) CloseSession();
            }
        }

        protected virtual Result<bool> EstablishSession()
        {
            return RequiresHandshake ? Result<bool>.Fail("该协议需使用支持握手的客户端", ErrorKind.Protocol)
                : Result<bool>.Success(true);
        }

        private void ResetSession()
        {
            _sessionReady = false;
            (_communicationProtocol as IClientSessionState)?.ResetSession();
        }

        private void CloseSession()
        {
            ResetSession();
            try { _comm.DisconnectServer(); } catch { }
        }
        /// <summary>
        /// 断开连接方法：停止心跳并关闭底层连接，保留通讯对象，之后仍可再次 Connect()。
        /// 等待当前事务结束，不等待心跳延时。旧心跳获取锁后还会核对取消令牌。
        /// </summary>
        public virtual void Disconnect()
        {
            lock (_transactionGate)
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;
                _connectTask = null;
                CloseSession();
            }
        }

        public Result<bool> ReadBit(PlcAddress address) => First(ReadBitArray(address));
        public Result<short> ReadWord(PlcAddress address)
            => Execute(address, AreaAccess.Word, a => AddressLayout.For(Protocol).ElementCount(a) == 1
                ? First(ReadSegments<short>(a, _communicationProtocol.ParseReadWordResponse))
                : Result<short>.Fail("读取多个字请使用 ReadWordArray", ErrorKind.Validation));
        public Result<bool> WriteBit(PlcAddress address, bool value) => WriteBitArray(address, new[] { value });
        public Result<bool> WriteWord(PlcAddress address, short value) => WriteWordArray(address, new[] { value });

        public Result<bool[]> ReadBitArray(PlcAddress address)
            => Execute(address, AreaAccess.Bit, a => ReadSegments<bool>(a, _communicationProtocol.ParseReadBitResponse));

        public Result<short[]> ReadWordArray(PlcAddress address)
            => Execute(address, AreaAccess.Word, a => ReadSegments<short>(a, _communicationProtocol.ParseReadWordResponse));

        public Result<bool> WriteBitArray(PlcAddress address, bool[] values)
            => Write(address, AreaAccess.Bit, values, _communicationProtocol.GetWriteBitData);

        public Result<bool> WriteWordArray(PlcAddress address, short[] values)
            => Write(address, AreaAccess.Word, values, _communicationProtocol.GetWriteWordData);

        private Result<bool> Write<T>(PlcAddress address, AreaAccess access, T[] values, Func<T[], byte[]> encode)
        {
            var result = Execute(address, access, a => WriteSegments(a, values, encode));
            // 门禁、规划或组包阶段失败：还没把本段交给传输层。
            if (!result.Outcome.HasValue) result.Outcome = WriteOutcome.NotSent;
            return result;
        }

        private static Result<T> First<T>(Result<T[]> result)
        {
            if (!result.IsSuccess)
                return result.CopyFailure<T>();
            if (result.Data == null || result.Data.Length == 0)
                return ProtocolError<T>("响应未包含请求的数据");
            return new Result<T> { IsSuccess = true, Data = result.Data[0], CompletedPoints = result.CompletedPoints };
        }

        private Result<T> Execute<T>(PlcAddress address, AreaAccess access, Func<PlcAddress, Result<T>> operation)
        {
            // Monitor 允许同线程重入；日志回调不能在解析前插入另一笔请求。
            if (Monitor.IsEntered(_transactionGate))
                return Result<T>.Fail("不能在通讯回调内重入同一客户端", ErrorKind.Validation);
            lock (_transactionGate)
            {
                try
                {
                    if (address == null) return Result<T>.Fail("地址不能为空", ErrorKind.Validation);
                    var request = new PlcAddress(address.Area, address.Address, access == AreaAccess.Bit, address.DbNumber, address.Length);
                    string error = CheckAddress(request, access);
                    if (error != null) return Result<T>.Fail(error, ErrorKind.Validation);
                    if (!IsConnected) return Result<T>.Fail("PLC 会话尚未就绪", ErrorKind.Transport);
                    return operation(request);
                }
                catch (Exception ex)
                {
                    return ProtocolError<T>(ex.Message);
                }
            }
        }

        private Result<T> Exchange<T>(Func<byte[]> build, Func<byte[], Result<T>> parse, bool write)
        {
            bool attempted = false;
            Result<T> result;
            try
            {
                byte[] packet = build();
                if (packet == null || packet.Length == 0) return ProtocolError<T>("请求报文为空");
                if (!IsConnected) return Result<T>.Fail("PLC 会话已断开", ErrorKind.Transport);
                attempted = true;
                if (!TrySendAndReceive(packet, out var response, out var error, out var kind))
                    result = Result<T>.Fail(error, kind);
                else
                {
                    string mismatch = (Protocol as IResponseMatcher)?.MatchResponse(packet, response);
                    result = mismatch != null ? ProtocolError<T>(mismatch)
                        : parse(response) ?? ProtocolError<T>("协议未返回解析结果");
                }
                if (!result.IsSuccess && result.Kind == ErrorKind.None) result.Kind = ErrorKind.Protocol;
            }
            catch (Exception ex)
            {
                result = ProtocolError<T>(ex.Message);
            }
            if (write)
            {
                result.Outcome = !attempted ? WriteOutcome.NotSent : result.IsSuccess ? WriteOutcome.Confirmed
                    : result.Kind == ErrorKind.DeviceEndCode ? WriteOutcome.Rejected : WriteOutcome.Unknown;
            }
            return result;
        }

        private Result<T[]> ReadSegments<T>(PlcAddress address, Func<byte[], int, Result<T[]>> parse)
        {
            var plan = PlanSegments(address, false);
            var layout = AddressLayout.For(Protocol);
            T[] all = plan.Count > 1 ? new T[layout.ElementCount(address)] : null;
            int at = 0;
            int completed = 0;
            for (int i = 0; i < plan.Count; i++)
            {
                PlcAddress part = plan[i];
                var one = Exchange(() => Protocol.BuildCompletePack(Protocol.BuildReadData(part)),
                    response => parse(response, part.Length), false);
                int count = layout.ElementCount(part);
                if (one.IsSuccess && (one.Data == null || one.Data.Length != count))
                    one = ProtocolError<T[]>($"响应数据数量与预期的 {count} 个值不符");
                if (!one.IsSuccess)
                {
                    one.CompletedPoints = completed;
                    one.FailedSegment = i + 1;
                    if (plan.Count > 1) one.ErrorMsg = $"第 {i + 1}/{plan.Count} 段读取失败：{one.ErrorMsg}";
                    return one;
                }
                completed += part.Length;
                if (plan.Count == 1) all = one.Data;
                else Array.Copy(one.Data, 0, all, at, count);
                at += count;
            }
            return new Result<T[]> { IsSuccess = true, Data = all, CompletedPoints = completed };
        }

        private Result<bool> WriteSegments<T>(PlcAddress address, T[] values, Func<T[], byte[]> encode)
        {
            if (values == null || values.Length == 0)
                return Result<bool>.Fail("写入数据为空", ErrorKind.Validation);
            var layout = AddressLayout.For(Protocol);
            int expected = layout.ElementCount(address);
            if (values.Length != expected)
                return Result<bool>.Fail($"{address.Length} 点需要 {expected} 个值，实际 {values.Length} 个", ErrorKind.Validation);
            var plan = PlanSegments(address, true);

            int at = 0;
            int completed = 0;
            for (int i = 0; i < plan.Count; i++)
            {
                PlcAddress part = plan[i];
                var one = Exchange(() =>
                {
                    T[] slice = values;
                    if (plan.Count > 1)
                    {
                        slice = new T[layout.ElementCount(part)];
                        Array.Copy(values, at, slice, 0, slice.Length);
                    }
                    at += slice.Length;
                    return Protocol.BuildCompletePack(Protocol.BuildWriteData(part, encode(slice)));
                }, Protocol.ParseWriteResponse, true);
                if (!one.IsSuccess)
                {
                    one.CompletedPoints = completed;
                    one.FailedSegment = i + 1;
                    if (plan.Count > 1) one.ErrorMsg = $"第 {i + 1}/{plan.Count} 段写入失败：{one.ErrorMsg}";
                    return one;
                }
                completed += part.Length;
            }
            return new Result<bool> { IsSuccess = true, Data = true, CompletedPoints = completed, Outcome = WriteOutcome.Confirmed };
        }
        #endregion

        #region 私有方法
        /// <summary>
        /// 取分段计划。协议不实现 <see cref="IFrameSegmentProtocol"/> 时返回「一段」，
        /// 调用方就永远只走单帧路径——三菱/汇川/欧姆龙的行为不会因为这次改动而变化。
        /// </summary>
        private IReadOnlyList<PlcAddress> PlanSegments(PlcAddress address, bool isWrite)
        {
            IFrameSegmentProtocol segment = _communicationProtocol as IFrameSegmentProtocol;
            if (segment == null)
            {
                return new[] { address };
            }

            IReadOnlyList<PlcAddress> plan = isWrite ? segment.PlanWrite(address) : segment.PlanRead(address);
            return plan == null || plan.Count == 0 ? new[] { address } : plan;
        }

        /// <summary>
        /// 校验地址是否可用于本次操作：地址非空、长度为正、区域支持所需的访问方式。
        /// </summary>
        /// <param name="address">统一地址模型</param>
        /// <param name="needed">本次操作需要的访问方式</param>
        /// <returns>null 表示校验通过，否则为错误信息</returns>
        private string CheckAddress(PlcAddress address, AreaAccess needed)
        {
            AreaAccess allowed;
            try
            {
                allowed = _communicationProtocol.GetAreaAccess(address.Area);
            }
            catch (Exception ex)
            {
                // 协议不认识该区域（各协议支持的软元件范围不同）
                return "不支持的软元件区域: " + ex.Message;
            }

            if ((allowed & needed) == 0)
            {
                string kind = needed == AreaAccess.Bit ? "位" : "字";
                return $"软元件区域 {address.Area} 不支持{kind}访问";
            }

            return AddressLayout.For(Protocol).Validate(address, Protocol.GetMaxIndex(address.Area));
        }

        /// <summary>
        /// 构造一个“协议异常”失败结果，统一协议层拼包/解析抛出的异常信息
        /// </summary>
        private static Result<T> ProtocolError<T>(string message)
        {
            return Result<T>.Fail("协议异常: " + message, ErrorKind.Protocol);
        }

        /// <summary>
        /// 发送报文并接收响应，把通讯层异常统一收敛成失败结果，不让异常穿到 UI 线程
        /// </summary>
        /// <param name="pack">完整请求报文</param>
        /// <param name="response">响应报文</param>
        /// <param name="error">失败原因</param>
        /// <returns>True:通讯成功 False:通讯失败</returns>
        protected bool TrySendAndReceive(byte[] pack, out byte[] response, out string error)
            => TrySendAndReceive(pack, out response, out error, out _);

        protected bool TrySendAndReceive(byte[] pack, out byte[] response, out string error, out ErrorKind kind)
        {
            response = null;
            error = null;
            kind = ErrorKind.Transport;
            try
            {
                if (_comm == null)
                {
                    error = "通讯对象已释放";
                    return false;
                }

                RaiseCommFrame(CommFrame.Send(pack));
                // 由协议决定"这一帧多长"，通讯层据此读满，不再靠静默超时猜帧尾
                response = _comm.SendAndReceiveData(pack, _communicationProtocol.GetResponseFrameLength);

                // 通讯层正常路径要么返回数据、要么抛异常；返回 null 只可能来自自定义/替身实现。
                // 这里显式判掉：原先这行会走到 BitConverter.ToString(null) 抛 NRE，
                // 被下面的 catch 变成"通讯异常: 值不能为 null"，把真正的原因盖住了。
                if (response == null || response.Length == 0)
                {
                    error = "通讯异常: 未收到响应";
                    return false;
                }

                RaiseCommFrame(CommFrame.Receive(response));
                return true;
            }
            catch (System.IO.InvalidDataException ex)
            {
                kind = ErrorKind.Protocol;
                error = "响应帧错误: " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = "通讯异常: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 启动心跳任务（内部使用；调用方应通过 <see cref="Connect"/> 触发）
        /// </summary>
        private void StartHeartBeat()
        {
            if (_connectTask != null && !_connectTask.IsCompleted)
            {
                return;
            }
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            _connectTask = Task.Run(() => HeartBeatLoop(token), token);
        }

        /// <summary>
        /// 心跳循环，用于在连接断开时自动重连
        /// </summary>
        /// <param name="token">取消令牌</param>
        private async Task HeartBeatLoop(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await Task.Delay(1000, token).ConfigureAwait(false);
                    lock (_transactionGate)
                    {
                        if (token.IsCancellationRequested) return;
                        var result = OpenSession();
                        if (!result.IsSuccess) RaiseCommMessage("自动重连失败: " + result.ErrorMsg);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 取消时安全退出
            }
        }
        #endregion
    }
}
