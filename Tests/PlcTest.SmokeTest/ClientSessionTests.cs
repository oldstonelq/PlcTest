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
                    return _server.LastResponse;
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
            }
            finally { client.Disconnect(); server.CloseServer(); }
        }
    }
}
