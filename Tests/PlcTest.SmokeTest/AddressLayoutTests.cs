using PlcTest.Client.ClientProtocolManagement.Inovance;
using PlcTest.Client.PlcClient;
using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.PlcServer.Inovance;
using PlcTest.Server.PlcServer.Siemens;
using PlcTest.Server.ServerProtocolManagement.Inovance;
using PlcTest.Server.ServerProtocolManagement.Siemens;
using System.Linq;

namespace PlcTest.SmokeTest
{
    internal static partial class Program
    {
        private static void TestAddressLayout()
        {
            var wire = new LoopbackServerCommunication();
            var server = new InovancePlcServer(wire, new InovanceModbusTcpServerProtocol());
            var client = new CommunicationPlcClient(new ServerBackedClientCommunication(wire),
                new InovanceModbusTcpClientProtocol());
            var narrow = PlcAddress.Word(MemoryArea.CN, 100);
            var wide = PlcAddress.Word(MemoryArea.CN, 205);
            var pair = new short[] { 3, 5 };
            server.OpenServer();
            try
            {
                Check("CN100 仍按单字访问", client.WriteWord(narrow, 12).IsSuccess && server.ReadWord(narrow).Data == 12, "");
                Check("CN205 一点两字经协议往返", client.WriteWordArray(wide, pair).IsSuccess
                    && client.ReadWordArray(wide).Data.SequenceEqual(pair), "");
                var local = server.ReadWordArray(wide);
                Check("CN205 一点本地读也返回两字", local.IsSuccess && local.Data.SequenceEqual(pair), local.ErrorMsg);
                server.ResetRegisterValues(wide, 1);
                Check("CN205 局部清零覆盖两字、不影响 CN100", client.ReadWordArray(wide).Data.SequenceEqual(new short[2])
                    && server.ReadWord(narrow).Data == 12, "");
                Check("CN205 本地写拒绝半点", !server.WriteWordArray(wide, new short[] { 9 }).IsSuccess
                    && server.WriteWordArray(wide, pair).IsSuccess && client.ReadWordArray(wide).Data.SequenceEqual(pair), "");
                Check("单字 API 不截断或覆盖半个宽点", !server.WriteWord(wide, 99).IsSuccess
                    && !server.ReadWord(wide).IsSuccess && !client.ReadWord(wide).IsSuccess
                    && client.ReadWordArray(wide).Data.SequenceEqual(pair), "");
                var two = PlcAddress.Word(MemoryArea.CN, 205, null, 2);
                var four = new short[] { 1, 2, 3, 4 };
                Check("两端按宽度推算点数且不修改输入地址", AddressLayout.For(client.Protocol).ForWrite(wide, 4).Length == 2
                    && AddressLayout.For(server).ForWrite(wide, 2).Length == 1 && wide.Length == 1, "");
                Check("两个宽点共四字", server.WriteWordArray(two, four).IsSuccess && client.ReadWordArray(two).Data.SequenceEqual(four), "");
                server.ResetRegisterValues(wide, 1);
                Check("清零宽点不碰下一个点", server.ReadWordArray(two).Data.SequenceEqual(new short[] { 0, 0, 3, 4 }), "");
                var cross = PlcAddress.Word(MemoryArea.CN, 199, null, 2);
                Check("跨段和超出机型上限的访问被拒绝", !server.ReadWordArray(cross).IsSuccess
                    && client.ReadWordArray(cross).Kind == ErrorKind.Validation
                    && !server.ReadWordArray(PlcAddress.Word(MemoryArea.D, 8511, null, 2)).IsSuccess, "");
                Check("负地址和溢出的长度在组包前被拦截", client.ReadWord(PlcAddress.Word(MemoryArea.D, -1)).Kind == ErrorKind.Validation
                    && client.ReadWordArray(PlcAddress.Word(MemoryArea.D, 2, null, int.MaxValue)).Kind == ErrorKind.Validation, "");
            }
            finally { server.CloseServer(); }

            var s7 = new S7PlcServer(new LoopbackServerCommunication(), new SiemensS71200ServerProtocol());
            var db1 = PlcAddress.Word(MemoryArea.DB, 0, 1);
            var second = AddressLayout.For(s7).Advance(db1, 1);
            Check("连续 DB 字推进两字节且保留块号", second.Address == 2 && second.DbNumber == 1, "");
            Check("S7 超长区间不会溢出到有效地址", !s7.ReadWordArray(PlcAddress.Word(MemoryArea.M, 4, null, int.MaxValue)).IsSuccess
                && !s7.TryAddRegister(MemoryArea.M, int.MaxValue), "");
        }
    }
}
