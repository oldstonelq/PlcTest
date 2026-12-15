using PlcTest.Client.ClientCommunication;
using PlcTest.Client.ClientProtocolManagement.Inovance;
using PlcTest.Server.ServerCommunication;
using PlcTest.Server.ServerProtocolManagement.Inovance;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PlcTest.SmokeTest
{
    internal static partial class Program
    {
        private static void TestTcpFraming()
        {
            byte[] request = { 0, 1, 0, 0, 0, 6, 1, 3, 0, 100, 0, 1 };
            var next = (byte[])request.Clone();
            next[1] = 2;
            var server = new TcpServerCommunication("127.0.0.1", 0)
            {
                FrameLengthResolver = new InovanceModbusTcpServerProtocol().GetRequestFrameLength
            };
            var frames = new BlockingCollection<byte[]>();
            server.DataReceived += (frame, session) => frames.Add(frame);
            server.Start();
            try
            {
                int port = ((IPEndPoint)server.ListenSocket.LocalEndPoint).Port;
                using (var sender = new TcpClient("127.0.0.1", port))
                {
                    var stream = sender.GetStream();
                    stream.Write(request, 0, request.Length);
                    bool first = TakeFrame(frames, request);
                    stream.Write(next, 0, next.Length);
                    Check("TCP 分开发送依序分派", first && TakeFrame(frames, next), "");
                    var both = request.Concat(next).ToArray();
                    stream.Write(both, 0, both.Length);
                    Check("TCP 合并发送仍依序分派两帧", TakeFrame(frames, request) && TakeFrame(frames, next), "");
                    stream.Write(request, 0, 3);
                }
                using (var sender = new TcpClient("127.0.0.1", port))
                {
                    sender.GetStream().Write(next, 0, next.Length);
                    Check("TCP 重连不复用前连接的半帧", TakeFrame(frames, next), "");
                }
            }
            finally { server.Stop(); }
            TestSplitResponse(request, 6);
            TestSplitResponse(request, 3);
            var protocol = new InovanceModbusTcpClientProtocol();
            Check("MBAP 头未收全时等待，非法长度则拒绝",
                protocol.GetResponseFrameLength(request, request, 4) == 0 &&
                protocol.GetResponseFrameLength(request, new byte[6], 6) == -2, "");
            var mc = new Client.ClientProtocolManagement.Melsec.MelsecMc4EAsciiClientProtocol();
            var reply = System.Text.Encoding.ASCII.GetBytes("D40000FF03FF0000040000");
            Check("4E ASCII 按实际响应头判长", mc.GetResponseFrameLength(null, reply, 17) == 0 &&
                mc.GetResponseFrameLength(null, reply, reply.Length) == reply.Length, "");
            byte[] joined = request.Concat(next).ToArray();
            bool allSplits = true;
            for (int split = 1; split < joined.Length; split++)
            {
                var input = new FakeFrameTransport(joined.Take(split).ToArray(), joined.Skip(split).ToArray());
                var framesBuffer = new Protocols.StreamFrameBuffer();
                allSplits &= ResponseFrameAssembler.ReadFrame(null, protocol.GetResponseFrameLength, input, framesBuffer).SequenceEqual(request);
                allSplits &= ResponseFrameAssembler.ReadFrame(null, protocol.GetResponseFrameLength, input, framesBuffer).SequenceEqual(next);
            }
            Check("两帧在所有位置拆分均保持内容和顺序", allSplits, "");
        }
        private static bool TakeFrame(BlockingCollection<byte[]> frames, byte[] expected)
        {
            byte[] frame;
            return frames.TryTake(out frame, 1500) && frame.SequenceEqual(expected);
        }

        private static void TestSplitResponse(byte[] request, int split)
        {
            byte[] reply = { 0, 1, 0, 0, 0, 5, 1, 3, 2, 0, 42 };
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var client = new TcpClientCommunication("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
            try
            {
                client.ConnectServer();
                using (var peer = listener.AcceptTcpClient())
                using (var probed = new ManualResetEventSlim())
                {
                    var protocol = new InovanceModbusTcpClientProtocol();
                    var read = Task.Run(() => client.SendAndReceiveData(request, (sent, bytes, count) =>
                    {
                        probed.Set();
                        return protocol.GetResponseFrameLength(sent, bytes, count);
                    }));
                    var stream = peer.GetStream();
                    stream.Write(reply, 0, split);
                    // 确认首段到达后再制造超过旧空闲阈值、短于读超时的间隔。
                    bool first = probed.Wait(1500);
                    bool endedEarly = read.Wait(150);
                    stream.Write(reply, split, reply.Length - split);
                    Check("TCP 延迟拆包 " + split + "+" + (reply.Length - split),
                        first && !endedEarly && read.Wait(2000) && read.Result.SequenceEqual(reply),
                        endedEarly ? "提前返回 " + read.Result.Length + " 字节" : "");
                }
            }
            finally { client.DisconnectServer(); listener.Stop(); }
        }
    }
}
