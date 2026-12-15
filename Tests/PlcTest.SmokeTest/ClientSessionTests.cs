using PlcTest.Client.ClientInterface;
using PlcTest.Client.ClientProtocolManagement.Inovance;
using PlcTest.Client.ClientProtocolManagement.Omron;
using PlcTest.Client.ClientProtocolManagement.Siemens;
using PlcTest.Client.PlcClient;
using PlcTest.Client.PlcClient.Omron;
using PlcTest.Client.PlcClient.Siemens;
using PlcTest.Models;
using PlcTest.Server.PlcServer;
using PlcTest.Server.PlcServer.Inovance;
using PlcTest.Server.PlcServer.Omron;
using PlcTest.Server.PlcServer.Siemens;
using PlcTest.Server.ServerProtocolManagement.Inovance;
using PlcTest.Server.ServerProtocolManagement.Omron;
using PlcTest.Server.ServerProtocolManagement.Siemens;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace PlcTest.SmokeTest
{
    internal static partial class Program
    {
        private sealed class SessionLink : IClientCommunication
        {
            private readonly LoopbackServerCommunication _server;
            private readonly object _io = new object();
            private volatile bool _connected;
            private int _connections;
            private int _frames;

            public SessionLink(LoopbackServerCommunication server) { _server = server; }
            public bool IsConnected => _connected;
            public int Connections => Volatile.Read(ref _connections);
            public int Frames => Volatile.Read(ref _frames);
            public Action BeforeReply { get; set; }
            public Func<byte[], byte[]> ChangeReply { get; set; }

            public void ConnectServer() { Interlocked.Increment(ref _connections); _connected = true; }
            public void DisconnectServer() { _connected = false; }

            public byte[] SendAndReceiveData(byte[] data, ResponseFrameLengthResolver resolver)
            {
                lock (_io)
                {
                    if (!_connected) throw new InvalidOperationException("测试链路已断开");
                    Interlocked.Increment(ref _frames);
                    _server.Feed(data);
                    BeforeReply?.Invoke();
                    return ChangeReply == null ? _server.LastResponse : ChangeReply(_server.LastResponse);
                }
            }
        }

        private static void TestClientTransactions()
        {
            var wire = new LoopbackServerCommunication();
            var server = new InovancePlcServer(wire, new InovanceModbusTcpServerProtocol());
            var link = new SessionLink(wire);
            var client = new CommunicationPlcClient(link, new InovanceModbusTcpClientProtocol());
            var address = PlcAddress.Word(MemoryArea.D, 100);
            server.OpenServer();
            link.ConnectServer();
            try
            {
                using (var written = new ManualResetEventSlim())
                using (var reading = new ManualResetEventSlim())
                using (var built = new ManualResetEventSlim())
                {
                    // 第一笔写已生效、响应尚未返回。修复后读必须在组包前等待，故不能无限等第二帧。
                    link.BeforeReply = () =>
                    {
                        if (link.Frames != 1) return;
                        written.Set();
                        if (!reading.Wait(3000)) throw new TimeoutException("并发读未启动");
                        built.Wait(200);
                    };
                    Action<CommFrame> observe = f =>
                    {
                        if (f.Direction == CommFrameDirection.Send && written.IsSet) built.Set();
                    };
                    client.FrameLogged += observe;
                    var write = Task.Run(() => client.WriteWord(address, 1234));
                    bool started = written.Wait(3000);
                    reading.Set();
                    var read = client.ReadWord(address);
                    bool done = write.Wait(3000);
                    Check("并发监视与写入：事务号与内存一致", started && done && write.Result.IsSuccess
                        && read.IsSuccess && read.Data == 1234 && server.ReadWord(address).Data == 1234,
                        done ? write.Result.ErrorMsg ?? read.ErrorMsg : "写入未结束");
                    client.FrameLogged -= observe;
                    link.BeforeReply = null;
                }

                int received = 0;
                client.FrameLogged += frame =>
                {
                    if (frame.Direction == CommFrameDirection.Receive) throw new Exception("observer failed");
                };
                client.FrameLogged += frame => { if (frame.Direction == CommFrameDirection.Receive) received++; };
                var result = client.WriteWord(address, 2345);
                Check("接收日志异常不改变已完成写入，后续订阅者仍收到帧",
                    result.IsSuccess && server.ReadWord(address).Data == 2345 && received == 1, result.ErrorMsg);
                int logged = 0;
                server.MessageLogged += text => throw new Exception("observer failed");
                server.MessageLogged += text => logged++;
                client.MessageLogged += text => throw new Exception("observer failed");
                var again = client.WriteWord(address, 3456);
                Check("两端文本日志异常不影响收发", again.IsSuccess && logged >= 2
                    && server.ReadWord(address).Data == 3456, again.ErrorMsg);
                client.FrameLogged += frame => { if (frame.HasData) frame.Data[0] ^= 0xff; };
                server.FrameLogged += frame => { if (frame.HasData) frame.Data[0] ^= 0xff; };
                var snapshot = client.ReadWord(address);
                Check("日志数据是快照，不能篡改通讯帧", snapshot.IsSuccess && snapshot.Data == 3456, snapshot.ErrorMsg);
                link.ChangeReply = bytes => { bytes[1] ^= 1; return bytes; };
                var mismatch = client.WriteWord(address, 123);
                Check("事务不匹配不是明确拒绝，写入可能已生效", !mismatch.IsSuccess && mismatch.Kind == ErrorKind.Protocol
                    && mismatch.Outcome == WriteOutcome.Unknown && server.ReadWord(address).Data == 123, mismatch.ErrorMsg);
                link.ChangeReply = bytes => { bytes[11] ^= 1; return bytes; };
                var echo = client.WriteWord(address, 13);
                Check("Modbus 写回显与请求不符不能确认为成功", !echo.IsSuccess && echo.Kind == ErrorKind.Protocol
                    && echo.Outcome == WriteOutcome.Unknown, echo.ErrorMsg);
                link.ChangeReply = null;
                link.BeforeReply = () => throw new TimeoutException("测试超时");
                var timeout = client.ReadWord(address);
                Check("接收真实超时仍报告传输失败", !timeout.IsSuccess && timeout.Kind == ErrorKind.Transport
                    && timeout.ErrorMsg.Contains("测试超时"), timeout.ErrorMsg);
            }
            finally { client.Disconnect(); server.CloseServer(); }
        }

        private static void TestWriteProgress()
        {
            var wire = new LoopbackServerCommunication();
            var link = new SessionLink(wire);
            var server = new S7PlcServer(wire, new SiemensS71200ServerProtocol());
            var protocol = new SiemensS71200ClientProtocol();
            var client = new S7PlcClient(link, protocol);
            server.OpenServer();
            try
            {
                var address = PlcAddress.Word(MemoryArea.M, 0, null, 1000);
                var values = new short[address.Length];
                var offline = client.WriteWordArray(address, values);
                Check("未就绪写入标记为未发送", offline.Kind == ErrorKind.Transport && offline.Outcome == WriteOutcome.NotSent
                    && offline.CompletedPoints == 0 && link.Frames == 0, offline.ErrorMsg);
                client.Connect();
                var invalid = client.WriteWordArray(address, new short[1]);
                Check("长度错误未发送", invalid.Kind == ErrorKind.Validation && invalid.Outcome == WriteOutcome.NotSent
                    && !invalid.FailedSegment.HasValue && link.Frames == 2, invalid.ErrorMsg);
                var plan = protocol.PlanWrite(address);
                int prefix = plan[0].Length + plan[1].Length;
                // 恰有两段可以写进模拟器的 64 KB，第三段越界，由模拟器明确拒绝。
                var end = PlcAddress.Word(MemoryArea.M, 65536 - prefix * 2, null, values.Length);
                values[prefix - 1] = 9;
                var rejected = client.WriteWordArray(end, values);
                Check("第三段被拒绝保留原始结束码、段号、前两段逻辑点数", !rejected.IsSuccess
                    && rejected.Kind == ErrorKind.DeviceEndCode && rejected.EndCode == 5 && rejected.Outcome == WriteOutcome.Rejected
                    && rejected.FailedSegment == 3 && rejected.CompletedPoints == prefix
                    && server.ReadWord(PlcAddress.Word(MemoryArea.M, 65534)).Data == 9, rejected.ErrorMsg);
                int start = link.Frames;
                link.BeforeReply = () => { if (link.Frames == start + 2) throw new TimeoutException("应答丢失"); };
                values[plan[0].Length] = 11;
                var lost = client.WriteWordArray(address, values);
                Check("第二段已生效但无应答，只报告第一段已确认，不重试", !lost.IsSuccess && lost.Kind == ErrorKind.Transport
                    && lost.Outcome == WriteOutcome.Unknown && lost.FailedSegment == 2 && lost.CompletedPoints == plan[0].Length
                    && link.Frames == start + 2 && server.ReadWord(plan[1]).Data == 11, lost.ErrorMsg);
                link.BeforeReply = null;
                var done = client.WriteWordArray(address, values);
                Check("全部确认时报告总点数", done.IsSuccess && done.CompletedPoints == address.Length
                    && done.Outcome == WriteOutcome.Confirmed && !done.FailedSegment.HasValue, done.ErrorMsg);
            }
            finally { client.Disconnect(); server.CloseServer(); }
        }

        private static void TestReconnect(bool siemens)
        {
            string name = siemens ? "S7" : "FINS";
            int frames = siemens ? 2 : 1;
            var wire = new LoopbackServerCommunication();
            var link = new SessionLink(wire);
            PlcServerBase server = siemens
                ? (PlcServerBase)new S7PlcServer(wire, new SiemensS71200ServerProtocol())
                : new OmronFinsServer(wire, new OmronFinsTcpServerProtocol());
            var s7 = new SiemensS71200ClientProtocol();
            var fins = new OmronFinsTcpClientProtocol();
            CommunicationPlcClient client = siemens
                ? (CommunicationPlcClient)new S7PlcClient(link, s7) : new OmronPlcClient(link, fins);
            server.OpenServer();
            try
            {
                bool premature = false;
                link.BeforeReply = () => { if (client.IsConnected) premature = true; };
                var first = client.Connect();
                Check(name + " 首次握手完成前不得就绪", first.IsSuccess && !premature
                    && client.IsConnected && link.Frames == frames, first.ErrorMsg);
                link.DisconnectServer();
                bool ready = SpinWait.SpinUntil(() => link.Connections >= 2 && client.IsConnected, 4500);
                Check(name + " 自动重连必须重做完整握手", ready && link.Frames == 2 * frames,
                    "连接=" + link.Connections + " 帧=" + link.Frames);
                client.Disconnect();
                Check(name + " 断开清除协商结果", !client.IsConnected && (siemens
                    ? s7.NegotiatedPduLength == 0 : !fins.IsHandshaked && fins.Sa1 == 0 && fins.Da1 == 0), "");
                link.ChangeReply = bytes => new byte[0];
                var failed = client.Connect();
                Check(name + " 重新握手失败时关闭传输", !failed.IsSuccess && !client.IsConnected && !link.IsConnected,
                    failed.ErrorMsg);
                link.ConnectServer();
                int before = link.Frames;
                var read = client.ReadWord(PlcAddress.Word(siemens ? MemoryArea.M : MemoryArea.D, 0));
                Check(name + " 仅传输接通不能发送业务帧", !read.IsSuccess && link.Frames == before, read.ErrorMsg);
                client.Disconnect();

                link.ChangeReply = bytes => throw new System.IO.InvalidDataException("握手帧头无效");
                var invalid = client.Connect();
                Check(name + " 握手定帧错误属于协议错误", invalid.Kind == ErrorKind.Protocol
                    && !client.IsConnected && !link.IsConnected, invalid.ErrorMsg);
                link.ChangeReply = bytes => throw new TimeoutException("握手超时");
                var timeout = client.Connect();
                Check(name + " 握手超时仍属于传输错误", timeout.Kind == ErrorKind.Transport
                    && !client.IsConnected && !link.IsConnected, timeout.ErrorMsg);

                if (siemens)
                {
                    link.ChangeReply = bytes => new byte[] { 3, 0, 0, 7, 2, 0xD0, 0 };
                    var cut = client.Connect();
                    Check("S7 缺少目标引用的 COTP 确认不越界", cut.Kind == ErrorKind.Protocol
                        && !link.IsConnected, cut.ErrorMsg);
                    link.ChangeReply = bytes => { if (bytes.Length == 27) bytes[12] ^= 1; return bytes; };
                    var stale = client.Connect();
                    Check("S7 不接受其他请求的 Setup 应答", stale.Kind == ErrorKind.Protocol
                        && !link.IsConnected && !s7.IsSessionEstablished, stale.ErrorMsg);
                    client.Disconnect();
                    link.ChangeReply = bytes => { if (bytes.Length == 27) bytes[25] = bytes[26] = 0; return bytes; };
                    var empty = client.Connect();
                    Check("S7 不以零长度 PDU 建立会话", empty.Kind == ErrorKind.Protocol
                        && !link.IsConnected && !s7.IsSessionEstablished, empty.ErrorMsg);
                }
                else
                {
                    link.ChangeReply = bytes => BuildFinsResponse(new byte[2], new byte[2]);
                    var business = client.Connect();
                    Check("FINS 读写应答不能代替握手", business.Kind == ErrorKind.Protocol
                        && !link.IsConnected && !fins.IsHandshaked, business.ErrorMsg);
                    client.Disconnect();
                    link.ChangeReply = bytes => { bytes[11] = 2; return bytes; };
                    var wrong = client.Connect();
                    Check("FINS 节点响应长度正确也要检查命令字", wrong.Kind == ErrorKind.Protocol
                        && !link.IsConnected && !fins.IsHandshaked, wrong.ErrorMsg);
                    client.Disconnect();
                    link.ChangeReply = bytes => { bytes[11] = 1; return bytes; };
                    var reply = client.Connect();
                    Check("FINS 兼容命令字为 1 的节点响应", reply.IsSuccess && client.IsConnected
                        && fins.Sa1 == 2 && fins.Da1 == 1, reply.ErrorMsg);
                }
            }
            finally { client.Disconnect(); server.CloseServer(); }
        }
    }
}
