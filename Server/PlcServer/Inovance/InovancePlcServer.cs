using PlcTest.Protocols;
using PlcTest.Models;
using PlcTest.Server.ServerInterface;
using System;
using System.Collections.Generic;
using System.Linq;

namespace PlcTest.Server.PlcServer.Inovance
{
    /// <summary>
    /// 汇川 Modbus 从站模拟服务端。
    /// 内部维护两张按 Modbus 地址索引的表：线圈（位）与保持寄存器（16 位），
    /// 地址映射与客户端共用 <see cref="InovanceDeviceCatalog"/>。
    /// </summary>
    public class InovancePlcServer : PlcServerBase, IAddressLayoutProvider
    {
        AddressLayout IAddressLayoutProvider.Layout => AddressLayout.Inovance(CpuModel);

        /// <summary>Modbus 地址空间大小（0 ~ 65535）</summary>
        private const int AddressSpace = 65536;

        /// <summary>Modbus 协议实现</summary>
        private readonly IModbusServerProtocol _protocol;
        /// <summary>软元件存储的并发锁</summary>
        private readonly object _memoryLock = new object();

        /// <summary>线圈表（按 Modbus 地址索引）</summary>
        private readonly bool[] _coils = new bool[AddressSpace];
        /// <summary>保持寄存器表（按 Modbus 地址索引）</summary>
        private readonly short[] _registers = new short[AddressSpace];

        /// <summary>软元件地址映射所用的机型</summary>
        public InovanceCpuModel CpuModel { get; set; }

        /// <summary>
        /// 本服务端支持的软元件区域：按当前机型从软元件表取（Easy 比 H3U 少一半）。
        /// </summary>
        public override IReadOnlyList<MemoryArea> GetSupportedAreas()
        {
            return InovanceDeviceCatalog.All
                .Where(spec => InovanceDeviceCatalog.Contains(spec.Area, CpuModel))
                .Select(spec => spec.Area)
                .ToList();
        }
        /// <summary>构造</summary>
        /// <param name="comm">服务端通讯方式</param>
        /// <param name="protocol">Modbus 协议实现</param>
        /// <param name="cpuModel">汇川机型，决定软元件范围，默认 H3U</param>
        public InovancePlcServer(IServerCommunication comm, IModbusServerProtocol protocol, InovanceCpuModel cpuModel = InovanceCpuModel.H3U)
            : base(comm)
        {
            _protocol = protocol ?? throw new ArgumentNullException(nameof(protocol));
            CpuModel = cpuModel;

            // 把"这一帧有多长"的判断交给协议：TCP 看 MBAP 长度，RTU 按功能码推算
            Communication.FrameLengthResolver = _protocol.GetRequestFrameLength;
        }

        #region 请求处理

        /// <inheritdoc/>
        protected override void HandleFrame(byte[] data, IClientSession client)
        {
            ModbusRequestInfo request = _protocol.ParseRequest(data);
            if (request == null)
            {
                // 报文非法（长度不足 / CRC 不符）：Modbus 从站应当静默丢弃，不回包
                LogFrame(false, data, "报文非法（长度不足或 CRC 不符），已丢弃");
                return;
            }

            LogFrame(false, data);

            byte[] response;
            try
            {
                response = ProcessRequest(request);
            }
            catch
            {
                response = _protocol.BuildExceptionResponse(request, 0x04);
            }

            Communication.SendToClient(response, client);
            LogFrame(true, response);
        }

        /// <summary>
        /// 按功能码分发。异常码：0x01 非法功能、0x02 非法数据地址、0x03 非法数据值。
        /// </summary>
        private byte[] ProcessRequest(ModbusRequestInfo request)
        {
            lock (_memoryLock)
            {
                if (request.StartAddress + Math.Max((int)request.Quantity, 1) - 1 > 0xFFFF)
                {
                    return _protocol.BuildExceptionResponse(request, 0x02);
                }

                switch (request.FunctionCode)
                {
                    // 读线圈 / 离散量
                    case 0x01:
                    case 0x02:
                        {
                            if (request.Quantity < 1 || request.Quantity > InovanceModbusLimits.MaxReadCoils)
                                return _protocol.BuildExceptionResponse(request, 0x03);

                            bool[] bits = new bool[request.Quantity];
                            for (int i = 0; i < bits.Length; i++)
                            {
                                bits[i] = _coils[request.StartAddress + i];
                            }
                            return _protocol.BuildReadCoilsResponse(request, bits);
                        }

                    // 读保持寄存器 / 输入寄存器
                    case 0x03:
                    case 0x04:
                        {
                            if (request.Quantity < 1 || request.Quantity > InovanceModbusLimits.MaxReadRegisters)
                                return _protocol.BuildExceptionResponse(request, 0x03);

                            short[] words = new short[request.Quantity];
                            for (int i = 0; i < words.Length; i++)
                            {
                                words[i] = _registers[request.StartAddress + i];
                            }
                            return _protocol.BuildReadRegistersResponse(request, words);
                        }

                    // 写单个线圈：只有 0xFF00 表示 ON
                    case 0x05:
                        {
                            if (request.SingleValue != 0xFF00 && request.SingleValue != 0x0000)
                                return _protocol.BuildExceptionResponse(request, 0x03);

                            _coils[request.StartAddress] = request.SingleValue == 0xFF00;
                            return _protocol.BuildWriteResponse(request);
                        }

                    // 写单个寄存器
                    case 0x06:
                        _registers[request.StartAddress] = (short)request.SingleValue;
                        return _protocol.BuildWriteResponse(request);

                    // 写多个线圈
                    case 0x0F:
                        {
                            if (request.Quantity > InovanceModbusLimits.MaxWriteCoils)
                                return _protocol.BuildExceptionResponse(request, 0x03);
                            if (request.WriteData == null || request.WriteData.Length * 8 < request.Quantity)
                                return _protocol.BuildExceptionResponse(request, 0x03);

                            for (int i = 0; i < request.Quantity; i++)
                            {
                                _coils[request.StartAddress + i] =
                                    (request.WriteData[i / 8] & (1 << (i % 8))) != 0;
                            }
                            return _protocol.BuildWriteResponse(request);
                        }

                    // 写多个寄存器
                    case 0x10:
                        {
                            if (request.Quantity > InovanceModbusLimits.MaxWriteRegisters)
                                return _protocol.BuildExceptionResponse(request, 0x03);
                            if (request.WriteData == null || request.WriteData.Length < request.Quantity * 2)
                                return _protocol.BuildExceptionResponse(request, 0x03);

                            for (int i = 0; i < request.Quantity; i++)
                            {
                                _registers[request.StartAddress + i] =
                                    (short)((request.WriteData[i * 2] << 8) | request.WriteData[i * 2 + 1]);
                            }
                            return _protocol.BuildWriteResponse(request);
                        }

                    default:
                        return _protocol.BuildExceptionResponse(request, 0x01);
                }
            }
        }

        #endregion

        #region 软元件访问

        /// <summary>
        /// 把统一的软元件地址换算成 Modbus 地址与位/字属性。
        /// </summary>
        private bool TryResolve(PlcAddress address, out int start, out int count, out bool isBit, out string error)
        {
            start = count = 0;
            isBit = false;
            var layout = AddressLayout.For(this);
            error = layout.Validate(address);
            if (error != null) return false;

            var spec = InovanceDeviceCatalog.Get(address.Area, CpuModel);
            start = spec.ResolveStartAddress(address.Address);
            count = layout.ElementCount(address);
            isBit = spec.Space == InovanceAddressSpace.Coil;
            if (start >= 0 && start <= AddressSpace - count) return true;
            error = "换算后的范围超出 Modbus 地址空间";
            return false;
        }

        public override Result<bool> ReadBit(PlcAddress address) => ReadSingle(address, _coils);
        public override Result<short> ReadWord(PlcAddress address) => ReadSingle(address, _registers);
        public override Result<bool[]> ReadBitArray(PlcAddress address) => ReadValues(address, _coils);
        public override Result<short[]> ReadWordArray(PlcAddress address) => ReadValues(address, _registers);
        public override Result<bool> WriteBit(PlcAddress address, bool value) => WriteBitArray(address, new[] { value });
        public override Result<bool> WriteWord(PlcAddress address, short value) => WriteWordArray(address, new[] { value });
        public override Result<bool> WriteBitArray(PlcAddress address, bool[] values) => WriteValues(address, _coils, values);
        public override Result<bool> WriteWordArray(PlcAddress address, short[] values) => WriteValues(address, _registers, values);

        private Result<T> ReadSingle<T>(PlcAddress address, T[] memory)
        {
            if (!TryResolve(address, out int start, out int count, out bool isBit, out string error))
                return Result<T>.Fail(error, ErrorKind.Validation);
            if (isBit != (typeof(T) == typeof(bool)) || count != 1)
                return Result<T>.Fail("区域类型不匹配或需要使用数组读取", ErrorKind.Validation);
            lock (_memoryLock) { return Result<T>.Success(memory[start]); }
        }

        private Result<T[]> ReadValues<T>(PlcAddress address, T[] memory)
        {
            if (!TryResolve(address, out int start, out int count, out bool isBit, out string error))
                return Result<T[]>.Fail(error, ErrorKind.Validation);
            if (isBit != (typeof(T) == typeof(bool)))
                return Result<T[]>.Fail("区域不支持本次访问方式", ErrorKind.Validation);
            var values = new T[count];
            lock (_memoryLock) { Array.Copy(memory, start, values, 0, count); }
            return Result<T[]>.Success(values);
        }

        private Result<bool> WriteValues<T>(PlcAddress address, T[] memory, T[] values)
        {
            if (!TryResolve(address, out int start, out int count, out bool isBit, out string error))
                return Result<bool>.Fail(error, ErrorKind.Validation);
            if (isBit != (typeof(T) == typeof(bool)))
                return Result<bool>.Fail("区域不支持本次访问方式", ErrorKind.Validation);
            if (values == null || values.Length != count)
                return Result<bool>.Fail($"{address.Length} 点需要 {count} 个值", ErrorKind.Validation);
            lock (_memoryLock) { Array.Copy(values, 0, memory, start, count); }
            return Result<bool>.Success(true);
        }

        #endregion

        #region 寄存器表

        /// <summary>
        /// 该区域在当前机型下的编号上限；不支持的软元件返回 -1。
        /// </summary>
        private int GetMaxIndex(MemoryArea area)
        {
            InovanceDeviceSpec spec;
            if (!InovanceDeviceCatalog.Contains(area, CpuModel))
                return -1;
            spec = InovanceDeviceCatalog.Get(area, CpuModel);
            return spec.GetMaxIndex(CpuModel);
        }

        /// <inheritdoc/>
        public override int GetRegisterCount(MemoryArea area)
        {
            int maxIndex = GetMaxIndex(area);
            return maxIndex >= 0 ? maxIndex + 1 : 0;
        }

        /// <inheritdoc/>
        public override bool ContainsRegister(MemoryArea area, int address)
        {
            int maxIndex = GetMaxIndex(area);
            return maxIndex >= 0 && address >= 0 && address <= maxIndex;
        }

        /// <inheritdoc/>
        public override bool TryAddRegister(MemoryArea area, int address)
        {
            return ContainsRegister(area, address);
        }

        /// <summary>
        /// 汇川服务端按「整片地址空间一直有效」建模，不像三菱/欧姆龙那样维护地址登记表，
        /// 因此没有地址可删。这里退化为把该区域的值全部清零——界面读数会归零，
        /// 但客户端仍能访问（不会报「地址不存在」）。
        /// </summary>
        public override void RemoveAllRegisters(MemoryArea area)
        {
            ResetAllRegisterValues(area);
        }

        /// <inheritdoc/>
        public override void ResetRegisterValues(MemoryArea area, int start, int length)
        {
            var address = new PlcAddress(area, start, false, null, length);
            if (!TryResolve(address, out int offset, out int count, out bool isBit, out _)) return;
            lock (_memoryLock)
            {
                if (isBit) Array.Clear(_coils, offset, count);
                else Array.Clear(_registers, offset, count);
            }
        }

        /// <summary>
        /// 把指定区域的全部寄存器恢复初始值（保留地址）。
        /// 必须**按地址段逐段清**：`CN` 的 C0–C199 在 0xF400、C200–C255 在 0xF700，
        /// 只按基地址清前 N 个寄存器会漏掉 32 位那一段。
        /// </summary>
        public override void ResetAllRegisterValues(MemoryArea area)
        {
            InovanceDeviceSpec spec;
            try
            {
                spec = InovanceDeviceCatalog.Get(area, CpuModel);
            }
            catch
            {
                // 该区域在当前机型下不存在，没什么可清的
                return;
            }

            lock (_memoryLock)
            {
                foreach (InovanceRegisterSegment segment in spec.Segments)
                {
                    int points = segment.EndIndex - segment.StartIndex + 1;
                    int start = segment.BaseAddress;
                    int count = points * segment.RegistersPerPoint;

                    if (start < 0 || start >= AddressSpace || count <= 0)
                    {
                        continue;
                    }
                    if (start + count > AddressSpace)
                    {
                        count = AddressSpace - start;
                    }

                    if (spec.Space == InovanceAddressSpace.Coil)
                    {
                        Array.Clear(_coils, start, count);
                    }
                    else
                    {
                        Array.Clear(_registers, start, count);
                    }
                }
            }
        }

        #endregion
    }
}
