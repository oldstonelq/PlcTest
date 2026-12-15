using PlcTest.Client;
using PlcTest.Client.ClientCommunication;
using PlcTest.Client.ClientInterface;
using PlcTest.Client.ClientProtocolManagement.Inovance;
using PlcTest.Client.ClientProtocolManagement.Melsec;
using PlcTest.Client.ClientProtocolManagement.Omron;
using PlcTest.Client.ClientProtocolManagement.Siemens;
using PlcTest.Client.PlcClient;
using PlcTest.Client.PlcClient.Omron;
using PlcTest.Models;
using PlcTest.Tool;
using PlcTest.Server;
using PlcTest.Server.PlcServer;
using PlcTest.Server.PlcServer.Inovance;
using PlcTest.Server.PlcServer.Omron;
using PlcTest.Server.ServerProtocolManagement.Omron;
using PlcTest.Server.PlcServer.Melsec;
using PlcTest.Server.ServerCommunication;
using PlcTest.Server.ServerInterface;
using PlcTest.Server.ServerProtocolManagement.Inovance;
using PlcTest.Server.ServerProtocolManagement.Melsec;
using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using PlcTest.Protocols;
using PlcTest.View.Controls;
using PlcTest.View.Forms;
using PlcTest.View.Support;

namespace PlcTest.SmokeTest
{
    /// <summary>
    /// 客户端改动的冒烟验证（不依赖任何测试框架，dotnet run 即可）。
    /// 覆盖：协议帧长推断、位/字门禁与归一化、Builder 厂商校验。
    /// </summary>
    internal static partial class Program
    {
        private static int _failed;

        private static int Main()
        {
            TestMelsec3EBinaryRoundTrip();
            TestMelsec3EAsciiRoundTrip();
            TestMelsec4EBinaryRoundTrip();
            TestMelsec1EBinaryLength();
            TestMelsec1EBinaryWriteResponse();
            TestMelsec1EAsciiLength();
            TestModbusTcpLength();
            TestModbusRtuLength();
            TestSiemensLength();
            TestSiemensFrames();
            TestSiemensServerRoundTrip();
            TestSiemensMultiVarAndSegment();
            TestSiemensWorkspaceForm();
            TestAreaAccessRules();
            TestMelsecDeviceTable();
            TestMelsec1EDeviceTable();
            TestMelsec4EDeviceTable();
            TestInovanceDeviceTable();
            TestSupportedAreas();
            TestInovance32BitCounter();
            TestInovanceQuantityLimits();
            TestDataFormat();
            TestServerEndToEnd();
            TestServerBuilder();
            TestBuilderUseProtocol();
            TestSerialServerStartStop();
            TestServerSupportedAreas();
            TestServerResetAll();
            TestResponseFrameAssembler();
            TestDeviceAreaInfoProvider();
            TestProtocolCapability();
            TestAddressTextParser();
            TestCommFrameText();
            TestFrameLogView();
            TestFrameLogViewDesignerSurface();
            TestMonitorGridDesignerSurface();
            TestAddressInputDesignerSurface();
            TestWorkspaceFormDesignerSurface();
            TestServerWorkspaceDesignerSurface();
            TestFixedWindowChrome();
            TestAddressInputPanel();
            TestSiemensDbAddressPanel();
            TestMonitorDetailView();
            TestMonitorButtons();
            TestMonitorGrid();
            TestWorkspaceForm();
            TestServerWorkspaceForm();
            TestProtocolOptionCatalog();
            TestProtocolOptionsApply();
            TestProtocolOptionFrames();
            TestConnectSettingsFormOptions();
            TestProtocolTypeCompleteness();
            TestConnectSettingsForm();
            TestAddressNormalization();
            TestErrorModel();
            TestClientTransactions();
            TestReconnect(true);
            TestReconnect(false);
            TestTcpFraming();
            TestAddressLayout();
            TestWriteProgress();
            TestWorkspaceOperations();

            Console.WriteLine();
            Console.WriteLine(_failed == 0 ? "全部通过" : $"失败 {_failed} 项");
            return _failed == 0 ? 0 : 1;
        }

        #region 帧长推断

        private static void TestMelsec3EBinaryRoundTrip()
        {
            var client = new MelsecMc3EBinaryClientProtocol();
            var server = new MelsecMc3EBinaryServerProtocol();

            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 10)));
            byte[] data = Concat(server.BuildEndCodeResponse(0), server.BuildWordReadResponse(Enumerable.Range(1, 10).Select(i => (short)i).ToArray()));
            byte[] response = Concat(server.BuildResponseHeader(request, data.Length), data);

            int length = client.GetResponseFrameLength(request, response, response.Length);
            Check("3E Binary 帧长 = 实际响应长度", length == response.Length, $"{length} vs {response.Length}");

            var parsed = client.ParseReadWordResponse(response, 10);
            Check("3E Binary 能解析自己算出的整帧", parsed.IsSuccess && parsed.Data[9] == 10, parsed.ErrorMsg ?? "");
        }

        private static void TestMelsec3EAsciiRoundTrip()
        {
            var client = new MelsecMc3EAsciiClientProtocol();
            var server = new MelsecMc3EAsciiServerProtocol();

            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4)));
            byte[] data = Concat(server.BuildEndCodeResponse(0), server.BuildWordReadResponse(new short[] { 1234, -2, 0, 7 }));
            byte[] response = Concat(server.BuildResponseHeader(request, data.Length), data);

            int length = client.GetResponseFrameLength(request, response, response.Length);
            Check("3E ASCII 帧长 = 实际响应长度", length == response.Length, $"{length} vs {response.Length}");
        }

        private static void TestMelsec4EBinaryRoundTrip()
        {
            var client = new MelsecMc4EBinaryClientProtocol();
            var server = new MelsecMc4EBinaryServerProtocol();

            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 10, null, 3)));
            byte[] data = Concat(server.BuildEndCodeResponse(0), server.BuildWordReadResponse(new short[] { 1, 2, 3 }));
            byte[] response = Concat(server.BuildResponseHeader(request, data.Length), data);

            int length = client.GetResponseFrameLength(request, response, response.Length);
            Check("4E Binary 帧长 = 实际响应长度", length == response.Length, $"{length} vs {response.Length}");
        }

        private static void TestMelsec1EBinaryLength()
        {
            var client = new MelsecMc1EBinaryClientProtocol();

            // 1E 二进制响应头 = 副头部(1) + 结束代码(1) = 2 字节（手册 6.2 节：正常 80H 00H）
            byte[] wordRead = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 10)));
            Check("1E Binary 字读取 10 点帧长 22", client.GetResponseFrameLength(wordRead, new byte[22], 22) == 2 + 20, "");

            byte[] bitRead = client.BuildCompletePack(client.BuildReadData(PlcAddress.Bit(MemoryArea.M, 0, null, 9)));
            Check("1E Binary 位读取 9 点帧长 7", client.GetResponseFrameLength(bitRead, new byte[7], 7) == 2 + 5, "");

            byte[] write = client.BuildCompletePack(client.BuildWriteData(PlcAddress.Word(MemoryArea.D, 0, null, 1), new byte[2]));
            Check("1E Binary 写响应帧长 2", client.GetResponseFrameLength(write, new byte[2], 2) == 2, "");

            // 真机实测场景：D0 起 50 点，PLC 返回 102 字节，原先按 3 字节头算成 103 → 卡在"帧未收全"
            byte[] read50 = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 50)));
            int len50 = client.GetResponseFrameLength(read50, new byte[102], 102);
            Check("1E Binary 读 D0 起 50 点帧长 = 102（与真机一致）", len50 == 102, len50.ToString());

            // 结束代码 5BH（异常响应）时另有 2 字节错误信息
            byte[] abnormal = new byte[] { 0x81, 0x5B, 0x12, 0x00 };
            int lenAbnormal = client.GetResponseFrameLength(read50, abnormal, abnormal.Length);
            Check("1E Binary 结束代码 5B → 帧长 4", lenAbnormal == 4, lenAbnormal.ToString());

            // 解析：结束码只有 1 字节，数据首字节非 0 时不能被误当成结束码高字节
            byte[] wordResponse = new byte[] { 0x81, 0x00, 0x34, 0x12, 0xFF, 0xFF };
            var parsed = client.ParseReadWordResponse(wordResponse, 2);
            Check("1E Binary 解析 D 字数据（首字节 0x34 不被当作结束码）",
                parsed.IsSuccess && parsed.Data[0] == 0x1234 && parsed.Data[1] == -1,
                parsed.ErrorMsg ?? "");

            // 结束代码 0x02 必须判失败，且 EndCode 正确
            var failed = client.ParseReadWordResponse(new byte[] { 0x81, 0x02, 0x00, 0x00 }, 1);
            Check("1E Binary 结束代码 0x02 → 失败且带 EndCode",
                !failed.IsSuccess && failed.Kind == ErrorKind.DeviceEndCode && failed.EndCode == 0x02,
                $"{failed.Kind}/{failed.EndCode}");

            // 副头部必须按指令码置位：字读响应 0x81
            Check("1E Binary 字读响应副头部 = 0x81",
                new MelsecMc1EBinaryServerProtocol().BuildResponseHeader(read50, 0)[0] == 0x81,
                "");
        }

        /// <summary>
        /// 1E Binary 写请求的响应只有「副头部 + 1 字节结束码」，并验证写入真的落到了服务端寄存器
        /// </summary>
        private static void TestMelsec1EBinaryWriteResponse()
        {
            var client = new MelsecMc1EBinaryClientProtocol();
            var comm = new LoopbackServerCommunication();
            var server = new MelsecPlcServer(comm, new MelsecMc1EBinaryServerProtocol());
            server.OpenServer();

            byte[] writeReq = client.BuildCompletePack(
                client.BuildWriteData(PlcAddress.Word(MemoryArea.D, 20, null, 1),
                    client.GetWriteWordData(new short[] { 4660 })));
            comm.Feed(writeReq);

            byte[] response = comm.LastResponse;
            Check("1E Binary 写响应 = 副头部 0x83 + 结束码，共 2 字节",
                response != null && response.Length == 2 && response[0] == 0x83 && response[1] == 0x00,
                response == null ? "无响应" : BitConverter.ToString(response));

            Result<bool> writeResult = client.ParseWriteResponse(response);
            Check("1E Binary 写响应解析成功", writeResult.IsSuccess, writeResult.ErrorMsg ?? "");

            byte[] readReq = client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.D, 20, null, 1)));
            comm.Feed(readReq);
            Result<short[]> readBack = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("1E Binary 写后读回 D20 = 4660", readBack.IsSuccess && readBack.Data[0] == 4660,
                (readBack.ErrorMsg ?? "") + " | resp=" + (comm.LastResponse == null ? "null" : BitConverter.ToString(comm.LastResponse)));
        }

        private static void TestMelsec1EAsciiLength()
        {
            var client = new MelsecMc1EAsciiClientProtocol();

            byte[] wordRead = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 10)));
            Check("1E ASCII 字读取帧长 44", client.GetResponseFrameLength(wordRead, new byte[44], 44) == 4 + 40, "");

            byte[] bitRead = client.BuildCompletePack(client.BuildReadData(PlcAddress.Bit(MemoryArea.M, 0, null, 10)));
            Check("1E ASCII 位读取帧长 14", client.GetResponseFrameLength(bitRead, new byte[14], 14) == 4 + 10, "");

            byte[] write = client.BuildCompletePack(client.BuildWriteData(PlcAddress.Word(MemoryArea.D, 0, null, 1), new byte[4]));
            Check("1E ASCII 写响应帧长 4", client.GetResponseFrameLength(write, new byte[4], 4) == 4, "");
        }

        private static void TestModbusTcpLength()
        {
            var client = new InovanceModbusTcpClientProtocol();
            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 10)));

            // MBAP(7) + 功能码(1) + 字节数(1) + 数据(20)
            byte[] response = new byte[9 + 20];
            response[4] = 0x00;
            response[5] = (byte)(3 + 20);
            response[6] = 0x01;
            response[7] = 0x03;
            response[8] = 20;

            Check("Modbus TCP 帧长", client.GetResponseFrameLength(request, response, response.Length) == response.Length, "");
        }

        private static void TestModbusRtuLength()
        {
            var client = new InovanceModbusRtuClientProtocol();
            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 4)));

            // 地址(1) + 功能码(1) + 字节数(1) + 数据(8) + CRC(2)
            byte[] response = new byte[5 + 8];
            response[0] = 0x01;
            response[1] = 0x03;
            response[2] = 8;
            Check("Modbus RTU 读帧长", client.GetResponseFrameLength(request, response, response.Length) == response.Length, "");

            byte[] write = client.BuildCompletePack(client.BuildWriteData(PlcAddress.Word(MemoryArea.D, 0, null, 1), new byte[2]));
            Check("Modbus RTU 写帧长 8", client.GetResponseFrameLength(write, new byte[8], 8) == 8, "");
        }

        private static void TestSiemensLength()
        {
            var client = new SiemensS71200ClientProtocol();
            byte[] request = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.M, 0, null, 2)));

            int total = 4 + 3 + 10 + 4;
            byte[] response = new byte[total];
            response[0] = 0x03;
            response[2] = (byte)(total >> 8);
            response[3] = (byte)(total & 0xFF);

            Check("西门子 TPKT 帧长", client.GetResponseFrameLength(request, response, response.Length) == total, "");
        }

        /// <summary>
        /// 西门子 S7：用博客园那篇文章给出的报文做基准，逐字节核对。
        /// 西门子没有服务端实现，端到端往返测不了，只能靠外部样本卡住帧结构——
        /// 否则「客户端与服务端共用同一个错误假设」那类假通过会再次发生。
        /// </summary>
        private static void TestSiemensFrames()
        {
            var client = new SiemensS71200ClientProtocol();

            // ---- 1. 两段握手帧 ----
            byte[] cotp = client.BuildCotpConnectRequest();
            byte[] expectedCotp =
            {
                0x03, 0x00, 0x00, 0x16,
                0x11, 0xE0, 0x00, 0x00, 0x00, 0x01, 0x00,
                0xC1, 0x02, 0x10, 0x00,
                0xC2, 0x02, 0x03, 0x01,
                0xC0, 0x01, 0x0A
            };
            Check("S7 COTP 连接请求 = 22 字节", cotp.SequenceEqual(expectedCotp), BitConverter.ToString(cotp));

            byte[] setup = client.BuildSetupCommunicationRequest();
            byte[] expectedSetup =
            {
                0x03, 0x00, 0x00, 0x19,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00,
                0xF0, 0x00, 0x00, 0x03, 0x00, 0x03, 0x03, 0xC0
            };
            Check("S7 Setup Communication = 25 字节（申请 PDU 960）", setup.SequenceEqual(expectedSetup), BitConverter.ToString(setup));

            // ---- 2. 读 M2000 起 2 字（4 字节）----
            byte[] read = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.M, 2000, null, 2)));
            byte[] expectedRead =
            {
                0x03, 0x00, 0x00, 0x1F,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0E, 0x00, 0x00,
                0x04, 0x01, 0x12, 0x0A, 0x10, 0x02, 0x00, 0x04, 0x00, 0x00, 0x83, 0x00, 0x3E, 0x80
            };
            expectedRead[11] = read[11];
            expectedRead[12] = read[12];
            Check("S7 读 M2000 4 字节 = 31 字节（参数 14 + 数据 0）",
                read.SequenceEqual(expectedRead), BitConverter.ToString(read));

            // ---- 3. 写 M2000 起 2 字（4 字节）----
            short[] words = { 0x1234, 0x5678 };
            byte[] write = client.BuildCompletePack(client.BuildWriteData(
                PlcAddress.Word(MemoryArea.M, 2000, null, words.Length),
                client.GetWriteWordData(words)));
            byte[] expectedWrite =
            {
                0x03, 0x00, 0x00, 0x27,
                0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x0E, 0x00, 0x08,
                0x05, 0x01, 0x12, 0x0A, 0x10, 0x02, 0x00, 0x04, 0x00, 0x00, 0x83, 0x00, 0x3E, 0x80,
                0x00, 0x04, 0x00, 0x20,
                0x12, 0x34, 0x56, 0x78
            };
            expectedWrite[11] = write[11];
            expectedWrite[12] = write[12];
            Check("S7 写 M2000 4 字节 = 39 字节（参数 14 + 数据 8）",
                write.SequenceEqual(expectedWrite), BitConverter.ToString(write));
            Check("S7 写数据项长度按位填 0x0020（旧实现填字节数 0x0004）",
                write[write.Length - 6] == 0x00 && write[write.Length - 5] == 0x20,
                BitConverter.ToString(write, write.Length - 6, 2));

            // ---- 4. 字读的元素数：0x02(BYTE) 的单位是字节，10 字要填 20 ----
            byte[] read10 = client.BuildCompletePack(client.BuildReadData(PlcAddress.Word(MemoryArea.M, 0, null, 10)));
            Check("S7 字读 10 点 → 元素数 20 字节",
                read10[23] == 0x00 && read10[24] == 20,
                BitConverter.ToString(read10, 23, 2));

            // ---- 4b. 非 DB 区的块号字段必须是 0：填了非 0，PLC 会去对应 DB 里找这个区 ----
            // （DB 区的构帧验证放在方法末尾，因为 BuildCompletePack 会自增 PDU 引用，
            //   插在中间会让后面依赖 read10 引用值的响应解析全部对不上）
            Check("S7 非 DB 区：块号字段为 0",
                read10[25] == 0x00 && read10[26] == 0x00,
                BitConverter.ToString(read10, 25, 2));

            // ---- 5. 响应解析：数据项按头部参数长度定位 ----
            byte[] okResponse = BuildS7DataResponse(read10, new byte[] { 0xFF, 0x04, 0x00, 0x20, 0x12, 0x34, 0x56, 0x78 });
            var parsedWords = client.ParseReadWordResponse(okResponse, 2);
            Check("S7 字读响应解析（不依赖写死的 23 偏移）",
                parsedWords.IsSuccess && parsedWords.Data[0] == 0x1234 && parsedWords.Data[1] == 0x5678,
                parsedWords.IsSuccess ? BitConverter.ToString(parsedWords.Data.Select(v => (byte)(v >> 8)).ToArray()) : parsedWords.ErrorMsg);

            // 位数据按 S7 规范打包：3 位占 1 字节，第 0、2 位为 1 → 0b00000101 = 0x05。
            // 旧替身按「每点 1 字节」拼成 01 00 01，正好和旧的错误解析互相印证，属于自洽假通过。
            byte[] bitResponse = BuildS7DataResponse(read10, new byte[] { 0xFF, 0x03, 0x00, 0x03, 0x05 });
            var parsedBits = client.ParseReadBitResponse(bitResponse, 3);
            Check("S7 位读响应解析 = 1/0/1（按位打包）",
                parsedBits.IsSuccess && parsedBits.Data[0] && !parsedBits.Data[1] && parsedBits.Data[2],
                parsedBits.IsSuccess ? string.Join(",", parsedBits.Data) : parsedBits.ErrorMsg);

            // 50 位 = 7 字节。只置第 0 位（0x01）和第 49 位（第 7 字节 bit1 → 0x02），
            // 用来验证「跨字节定位」和「字节内从低到高」两个细节，而不是只验单字节 8 位以内。
            byte[] packedBits = BuildS7DataResponse(read10,
                new byte[] { 0xFF, 0x03, 0x00, 0x32, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02 });
            var packedParsed = client.ParseReadBitResponse(packedBits, 50);
            Check("S7 位读：50 位 7 字节、跨字节按低→高解包",
                packedParsed.IsSuccess
                && packedParsed.Data.Length == 50
                && packedParsed.Data[0]
                && packedParsed.Data[49]
                && packedParsed.Data.Count(v => v) == 2,
                packedParsed.IsSuccess
                    ? string.Join(string.Empty, packedParsed.Data.Select(v => v ? "1" : "0"))
                    : packedParsed.ErrorMsg);

            // 位长度写够了（0x0032=50）但实际只给 3 字节：要和「位数不足」分开报，
            // 否则现场分不清是 PLC 少回了位、还是帧被截断
            byte[] truncatedBits = BuildS7DataResponse(read10,
                new byte[] { 0xFF, 0x03, 0x00, 0x32, 0x01, 0x02, 0x03 });
            var truncatedParsed = client.ParseReadBitResponse(truncatedBits, 50);
            Check("S7 位读：位长度够但字节被截断 → 报「需要 7 字节」",
                !truncatedParsed.IsSuccess
                && (truncatedParsed.ErrorMsg ?? "").Contains("字节"),
                truncatedParsed.ErrorMsg ?? "竟然通过了");


            byte[] errorResponse = BuildS7DataResponse(read10, new byte[] { 0x0A, 0x00 });
            var parsedError = client.ParseReadWordResponse(errorResponse, 2);
            Check("S7 数据项返回码 0x0A（对象不存在）→ 判定失败",
                !parsedError.IsSuccess && (parsedError.ErrorMsg ?? "").Contains("0x0A"),
                parsedError.ErrorMsg ?? "<null>");

            // 头部错误类/错误码非 0：PLC 直接拒了这条作业，数据区根本没有内容
            byte[] headerError = BuildS7DataResponse(read10, new byte[0], 0x81, 0x04);
            var parsedHeaderError = client.ParseReadWordResponse(headerError, 2);
            Check("S7 作业拒绝保留错误类和错误码", parsedHeaderError.Kind == ErrorKind.DeviceEndCode
                && parsedHeaderError.EndCode == 0x8104, parsedHeaderError.ErrorMsg);
            Check("S7 头部错误类 0x81/0x04 → 带出错误类而不是「返回码异常」",
                !parsedHeaderError.IsSuccess
                && (parsedHeaderError.ErrorMsg ?? "").Contains("0x81")
                && (parsedHeaderError.ErrorMsg ?? "").Contains("应用关系"),
                parsedHeaderError.ErrorMsg ?? "<null>");

            // 写响应的数据区只有 1 字节返回码（文档 2.2.2 原文），别按 4 字节数据项头去卡
            byte[] writeOk = BuildS7DataResponse(read10, new byte[] { 0xFF });
            Check("S7 写响应（1 字节返回码 0xFF）解析成功", client.ParseWriteResponse(writeOk).IsSuccess, "");

            byte[] writeFail = BuildS7DataResponse(read10, new byte[] { 0x05, 0x07 });
            var writeFailResult = client.ParseWriteResponse(writeFail);
            Check("S7 写响应返回码 0x05 → 失败并带出错误码",
                !writeFailResult.IsSuccess && (writeFailResult.ErrorMsg ?? "").Contains("0x05")
                && (writeFailResult.ErrorMsg ?? "").Contains("0x07"),
                writeFailResult.ErrorMsg ?? "<null>");

            // ---- 6. PDU 引用不匹配要拦住（防止把上一条命令的迟到响应当成本次结果） ----
            byte[] staleResponse = BuildS7DataResponse(read10, new byte[] { 0xFF, 0x04, 0x00, 0x20, 0x12, 0x34, 0x56, 0x78 });
            staleResponse[12] = (byte)(staleResponse[12] ^ 0xFF);
            var staleResult = client.ParseReadWordResponse(staleResponse, 2);
            Check("S7 PDU 引用不匹配 → 判定失败",
                !staleResult.IsSuccess && (staleResult.ErrorMsg ?? "").Contains("引用"),
                staleResult.ErrorMsg ?? "<null>");

            // ---- 7. 握手响应解析 ----
            byte[] cotpConfirm =
            {
                0x03, 0x00, 0x00, 0x16, 0x11, 0xD0, 0x00, 0x01, 0x00, 0x08, 0x00,
                0xC0, 0x01, 0x0A, 0xC1, 0x02, 0x10, 0x00, 0xC2, 0x02, 0x03, 0x01
            };
            string cotpError;
            Check("S7 COTP 连接确认（0xD0）解析通过",
                client.TryParseCotpConnectResponse(cotpConfirm, out cotpError), cotpError ?? "");

            // 文章给的 27 字节样本：头 12 字节（含 [错误类][错误码] = 00 00），参数 8 字节，
            // PDU 长度在 25–26 字节 = 0x00F0。
            byte[] setupConfirm =
            {
                0x03, 0x00, 0x00, 0x1B,
                0x02, 0xF0, 0x80,
                0x32, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00,
                0x00, 0x00,
                0xF0, 0x00, 0x00, 0x03, 0x00, 0x03, 0x00, 0xF0
            };
            int pduLength;
            string setupError;
            Check("S7 Setup 响应协商出 PDU 240（文章 27 字节样本）",
                client.TryParseSetupCommunicationResponse(setupConfirm, out pduLength, out setupError) && pduLength == 240,
                setupError ?? ("pdu=" + pduLength));
            Check("S7 握手完成后 IsSessionEstablished = true", client.IsSessionEstablished, "");

            // 建链被拒：错误类 0x83（连接资源占满）/ 错误码 0x00。必须当场报出来，
            // 不能像 HSL 那样「假成功」，把错误推到第一次 Read 才暴露。
            byte[] refusedSetup = (byte[])setupConfirm.Clone();
            refusedSetup[17] = 0x83;
            int refusedPdu;
            string refusedError;
            Check("S7 Setup 被拒（0x83 资源不足）→ 握手当场失败并带出错误类",
                !client.TryParseSetupCommunicationResponse(refusedSetup, out refusedPdu, out refusedError)
                && (refusedError ?? "").Contains("0x83") && (refusedError ?? "").Contains("资源不足"),
                refusedError ?? "竟然通过了");

            // COTP 被拒（DR 0x80）也要给出可读原因，而不是等 TPKT 校验失败
            byte[] cotpDr =
            {
                0x03, 0x00, 0x00, 0x16, 0x11, 0x80, 0x00, 0x01, 0x00, 0x08, 0x00,
                0xC0, 0x01, 0x0A, 0xC1, 0x02, 0x10, 0x00, 0xC2, 0x02, 0x03, 0x01
            };
            string drError;
            Check("COTP 收到 DR(0x80) → 提示机架/槽号或连接资源",
                !client.TryParseCotpConnectResponse(cotpDr, out drError)
                && (drError ?? "").Contains("机架"),
                drError ?? "竟然通过了");

            // ---- 用 HSL 虚拟服务端的真实抓包校准：ReadBool("M0", 50) ----
            byte[] hslRequest =
            {
                0x03, 0x00, 0x00, 0x1F, 0x02, 0xF0, 0x80,
                0x32, 0x01, 0x00, 0x00, 0x00, 0x06, 0x00, 0x0E, 0x00, 0x00,
                0x04, 0x01, 0x12, 0x0A, 0x10, 0x01, 0x00, 0x32, 0x00, 0x00, 0x83, 0x00, 0x00, 0x00
            };
            byte[] oursBit = client.BuildCompletePack(client.BuildReadData(PlcAddress.Bit(MemoryArea.M, 0, null, 50)));
            byte[] expectedBit = (byte[])hslRequest.Clone();
            expectedBit[11] = oursBit[11];   // PDU 引用由协议自增
            expectedBit[12] = oursBit[12];
            Check("S7 位读 M0 50 点 = 31 字节（与 HSL 抓包逐字节一致）",
                oursBit.SequenceEqual(expectedBit), BitConverter.ToString(oursBit));

            // HSL 虚拟服务端对 50 位请求只回了 1 位（数据项长度 0x0001）：结构合法但长度不足。
            // 客户端必须判失败，不能把 1 个字节硬当成 50 个点。
            byte[] hslResponse =
            {
                0x03, 0x00, 0x00, 0x1A, 0x02, 0xF0, 0x80,
                0x32, 0x03, 0x00, 0x00, 0x00, 0x06, 0x00, 0x02, 0x00, 0x05, 0x00, 0x00,
                0x04, 0x01, 0xFF, 0x03, 0x00, 0x01, 0x00
            };
            hslResponse[11] = oursBit[11];
            hslResponse[12] = oursBit[12];
            var hslParsed = client.ParseReadBitResponse(hslResponse, 50);
            Check("HSL 只回 1 位却请求 50 位 → 判定「长度不足」",
                !hslParsed.IsSuccess && (hslParsed.ErrorMsg ?? "").Contains("长度不足"),
                hslParsed.ErrorMsg ?? "竟然当成 50 个点解析了");

            // ---- 8. DB 区的构帧：块号进参数区 [8..9]（帧内偏移 25..26），区码 0x84 ----
            // 放在最后做：BuildCompletePack 会自增 PDU 引用，插在中间会打乱上面那些
            // 「用 read10 的引用值拼响应」的断言。
            byte[] dbRead = client.BuildCompletePack(client.BuildReadData(
                PlcAddress.Word(MemoryArea.DB, 10, dbNumber: 3, length: 2)));
            Check("S7 DB 读：区码 0x84、块号 3、字节偏移 10",
                dbRead[25] == 0x00 && dbRead[26] == 0x03
                && dbRead[27] == 0x84
                && dbRead[28] == 0x00 && dbRead[29] == 0x00 && dbRead[30] == 0x50,
                BitConverter.ToString(dbRead));

            byte[] dbWrite = client.BuildCompletePack(client.BuildWriteData(
                PlcAddress.Word(MemoryArea.DB, 10, dbNumber: 5, length: 1), new byte[] { 0x12, 0x34 }));
            Check("S7 DB 写：区码 0x84、块号 5",
                dbWrite[25] == 0x00 && dbWrite[26] == 0x05 && dbWrite[27] == 0x84,
                BitConverter.ToString(dbWrite, 25, 3));

            // ---- 9. Builder 会为 S7 选带握手的客户端 ----
            IPlcClient s7Client = new PlcClientBuilder().UseTcp("127.0.0.1", 102)
                .UseSiemensS71200().Build();
            Check("Builder 为西门子选 S7PlcClient",
                s7Client is PlcTest.Client.PlcClient.Siemens.S7PlcClient, s7Client.GetType().Name);

            bool rejected = false;
            try
            {
                new PlcTest.Client.PlcClient.Siemens.S7PlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            Check("S7PlcClient 传入非 S7 协议 → 构造即抛 ArgumentException", rejected, "");
        }

        /// <summary>
        /// 西门子服务端端到端：客户端组帧 → 服务端应答 → 客户端解析。
        /// 重点验证「位与字共享同一片字节内存」——这是 S7 与三菱最大的不同，
        /// 照抄三菱的「位表 + 字表分离」会在这里立刻失败。
        /// </summary>
        private static void TestSiemensServerRoundTrip()
        {
            var comm = new LoopbackServerCommunication();
            var server = new PlcTest.Server.PlcServer.Siemens.S7PlcServer(
                comm, new PlcTest.Server.ServerProtocolManagement.Siemens.SiemensS71200ServerProtocol());
            server.OpenServer();

            try
            {
                var client = new SiemensS71200ClientProtocol();

                // ---- 1. COTP 握手 ----
                comm.Feed(client.BuildCotpConnectRequest());
                string ccError;
                Check("S7 服务端：COTP 连接确认可解析（目标引用回显）",
                    client.TryParseCotpConnectResponse(comm.LastResponse, out ccError), ccError ?? "");

                // ---- 2. Setup Communication ----
                comm.Feed(client.BuildSetupCommunicationRequest());
                int pdu;
                string setupError;
                Check("S7 服务端：Setup 协商出 960 字节 PDU",
                    client.TryParseSetupCommunicationResponse(comm.LastResponse, out pdu, out setupError) && pdu == 960,
                    setupError ?? pdu.ToString());

                // ---- 3. 字写 → 字读 ----
                server.WriteWord(PlcAddress.Word(MemoryArea.M, 100), 0x1234);
                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Word(MemoryArea.M, 100, null, 1))));
                Result<short[]> words = client.ParseReadWordResponse(comm.LastResponse, 1);
                Check("S7 服务端：MW100 读回 0x1234",
                    words.IsSuccess && words.Data[0] == 0x1234,
                    words.IsSuccess ? words.Data[0].ToString("X4") : words.ErrorMsg);

                // ---- 4. 位与字共享（照抄三菱位字分离会在这里失败）----
                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Bit(MemoryArea.M, 100, null, 16))));
                Result<bool[]> bits = client.ParseReadBitResponse(comm.LastResponse, 16);
                // 0x1234 大端：字节 100 = 0x12(00010010)、字节 101 = 0x34(00110100)
                // 按位展开后只有 1 / 4 / 10 / 12 / 13 这五位为 1
                int trueCount = bits.IsSuccess ? bits.Data.Count(v => v) : -1;
                Check("S7 服务端：写 MW100 后能从 M100 读出对应位（位字共享）",
                    bits.IsSuccess
                    && bits.Data[1] && bits.Data[4] && bits.Data[10] && bits.Data[12] && bits.Data[13]
                    && trueCount == 5,
                    bits.IsSuccess
                        ? string.Join(string.Empty, bits.Data.Select(v => v ? "1" : "0"))
                        : bits.ErrorMsg);

                // ---- 5. 位写 → 位读 ----
                server.WriteBitArray(PlcAddress.Bit(MemoryArea.M, 200, null, 3), new[] { true, false, true });
                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Bit(MemoryArea.M, 200, null, 3))));
                Result<bool[]> written = client.ParseReadBitResponse(comm.LastResponse, 3);
                Check("S7 服务端：位写 1/0/1 后读回一致",
                    written.IsSuccess && written.Data[0] && !written.Data[1] && written.Data[2],
                    written.IsSuccess ? string.Join(",", written.Data) : written.ErrorMsg);

                // ---- 6. 越界必须报错，不能静默返回 0（HSL 那边就是静默）----
                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Word(MemoryArea.M, 65535, null, 2))));
                Result<short[]> overflow = client.ParseReadWordResponse(comm.LastResponse, 2);
                Check("S7 服务端：越界读返回明确错误（不静默给 0）",
                    !overflow.IsSuccess && (overflow.ErrorMsg ?? "").Contains("0x05"),
                    overflow.ErrorMsg ?? "竟然成功了");

                // ---- 7. DB 区：不同块号是独立内存（块号进 key，不能共用一块）----
                server.WriteWord(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 1), 0x1111);
                server.WriteWord(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 2), 0x2222);

                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 1, length: 1))));
                Result<short[]> db1 = client.ParseReadWordResponse(comm.LastResponse, 1);

                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 2, length: 1))));
                Result<short[]> db2 = client.ParseReadWordResponse(comm.LastResponse, 1);

                Check("S7 服务端：DB1.DBW0 与 DB2.DBW0 是两块独立内存",
                    db1.IsSuccess && db2.IsSuccess
                    && db1.Data[0] == 0x1111 && db2.Data[0] == 0x2222,
                    (db1.IsSuccess ? db1.Data[0].ToString("X4") : db1.ErrorMsg)
                    + " / " + (db2.IsSuccess ? db2.Data[0].ToString("X4") : db2.ErrorMsg));

                // 没写过的块读到 0（真实 PLC 上电清零），不是报错
                comm.Feed(client.BuildCompletePack(
                    client.BuildReadData(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 9, length: 1))));
                Result<short[]> db9 = client.ParseReadWordResponse(comm.LastResponse, 1);
                Check("S7 服务端：未写过的 DB9 读到 0",
                    db9.IsSuccess && db9.Data[0] == 0,
                    db9.IsSuccess ? db9.Data[0].ToString() : db9.ErrorMsg);

                // 注册按块区分：DB1 与 DB2 各登记 1 行，总数是 2
                server.TryAddRegister(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 1));
                server.TryAddRegister(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 2));
                Check("S7 服务端：DB 区注册按块区分（DB1/DB2 各一行，共 2 行）",
                    server.GetRegisterCount(MemoryArea.DB) == 2,
                    server.GetRegisterCount(MemoryArea.DB).ToString());

                Check("S7 服务端声明 4 个区域（X/Y/M/DB）",
                    server.GetSupportedAreas().Count == 4,
                    string.Join(",", server.GetSupportedAreas()));

                // ---- 8. Builder 接入 ----
                IPlcServer built = new PlcServerBuilder().UseTcp("127.0.0.1", 102)
                    .UseSiemensS71200().Build();
                Check("服务端 Builder 能为西门子选 S7PlcServer",
                    built is PlcTest.Server.PlcServer.Siemens.S7PlcServer, built.GetType().Name);
            }
            finally
            {
                server.CloseServer();
            }
        }

        /// <summary>
        /// 多变量读写与 PDU 分段。
        /// <para>
        /// 多变量的关键是**逐项独立**：跨区、跨 DB、位字混排一次读回，某项越界不影响其他项；
        /// 分段的关键是**地址推进规则归协议**（S7 的地址是字节偏移，位段必须落在字节边界）。
        /// 这里走真实链路：客户端组帧 → 服务端应答 → 客户端解析 → 服务端内存核对。
        /// </para>
        /// </summary>
        private static void TestSiemensMultiVarAndSegment()
        {
            var serverComm = new LoopbackServerCommunication();
            var server = new PlcTest.Server.PlcServer.Siemens.S7PlcServer(
                serverComm, new PlcTest.Server.ServerProtocolManagement.Siemens.SiemensS71200ServerProtocol());
            server.OpenServer();

            try
            {
                var link = new ServerBackedClientCommunication(serverComm);
                var protocol = new SiemensS71200ClientProtocol();

                // 握手：与 S7PlcClient.Connect 里做的一样，只是这里直接拿协议对象方便调多变量 API
                link.SendAndReceiveData(protocol.BuildCotpConnectRequest(), protocol.GetResponseFrameLength);
                link.SendAndReceiveData(protocol.BuildSetupCommunicationRequest(), protocol.GetResponseFrameLength);
                int pdu;
                string handshakeError;
                bool handshake = protocol.TryParseSetupCommunicationResponse(
                    link.LastResponse, out pdu, out handshakeError);
                Check("多变量：握手协商出 960 字节 PDU",
                    handshake && pdu == 960, handshakeError ?? pdu.ToString());

                // ---- 1. 多变量读：M 区 + DB2 + 位 + 越界项 ----
                server.WriteWord(PlcAddress.Word(MemoryArea.M, 100), 0x1234);
                server.WriteWord(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 2), unchecked((short)0xABCD));
                server.WriteBitArray(PlcAddress.Bit(MemoryArea.M, 10, null, 4), new[] { true, false, true, true });

                var readAddresses = new List<PlcAddress>
                {
                    PlcAddress.Word(MemoryArea.M, 100),
                    PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 2),
                    PlcAddress.Bit(MemoryArea.M, 10, null, 4),
                    PlcAddress.Word(MemoryArea.M, 65535, null, 2),   // 越界，用来验证「逐项独立」
                };

                byte[] multiRead = protocol.BuildMultiVarReadPack(readAddresses);
                Check("多变量读：参数区 = 2 + 12 × 4 字节",
                    multiRead[13] == 0 && multiRead[14] == 50,
                    ((multiRead[13] << 8) | multiRead[14]).ToString());
                Check("多变量读：项数 4、功能码 0x04",
                    multiRead[17] == 0x04 && multiRead[18] == 4,
                    multiRead[17].ToString("X2") + "/" + multiRead[18]);
                Check("多变量读：第 2 项区码 0x84、DB 号 2",
                    multiRead[39] == 0x84 && multiRead[37] == 0x00 && multiRead[38] == 0x02,
                    BitConverter.ToString(multiRead, 37, 3));

                link.SendAndReceiveData(multiRead, protocol.GetResponseFrameLength);
                Result<S7ItemValue[]> values = protocol.ParseMultiVarReadResponse(
                    link.LastResponse, readAddresses);

                Check("多变量读：解析成功且项数一致",
                    values.IsSuccess && values.Data.Length == 4,
                    values.IsSuccess ? values.Data.Length.ToString() : values.ErrorMsg);
                Check("多变量读：MW100 = 0x1234",
                    values.IsSuccess && values.Data[0].IsSuccess && values.Data[0].Words[0] == 0x1234,
                    values.IsSuccess ? DescribeItem(values.Data[0]) : values.ErrorMsg);
                Check("多变量读：DB2.DBW0 = 0xABCD（跨 DB 独立）",
                    values.IsSuccess && values.Data[1].IsSuccess
                    && values.Data[1].Words[0] == unchecked((short)0xABCD),
                    values.IsSuccess ? DescribeItem(values.Data[1]) : values.ErrorMsg);
                Check("多变量读：位项 1/0/1/1",
                    values.IsSuccess && values.Data[2].IsSuccess && values.Data[2].Bits.Length == 4
                    && values.Data[2].Bits[0] && !values.Data[2].Bits[1]
                    && values.Data[2].Bits[2] && values.Data[2].Bits[3],
                    values.IsSuccess ? DescribeItem(values.Data[2]) : values.ErrorMsg);
                Check("多变量读：越界项单独报 0x05，其余项不受影响",
                    values.IsSuccess && !values.Data[3].IsSuccess && values.Data[3].ErrorCode == 0x05,
                    values.IsSuccess ? DescribeItem(values.Data[3]) : values.ErrorMsg);

                // ---- 2. 多变量写：字 + 位 + 另一个 DB ----
                var writeAddresses = new List<PlcAddress>
                {
                    PlcAddress.Word(MemoryArea.M, 200, null, 2),
                    PlcAddress.Bit(MemoryArea.M, 300, null, 10),
                    PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 7, length: 1),
                };
                var writeData = new List<byte[]>
                {
                    protocol.GetWriteWordData(new short[] { 0x1111, 0x2222 }),
                    new byte[] { 1, 0, 1, 1, 0, 0, 1, 0, 1, 1 },
                    new byte[] { 0x00, 0x7B },
                };

                byte[] multiWrite = protocol.BuildMultiVarWritePack(writeAddresses, writeData);
                // 数据区 = (4+4) + (4+2) + (4+2) = 20；位项 10 点打包成 2 字节
                Check("多变量写：参数区 38 字节、数据区 20 字节",
                    ((multiWrite[13] << 8) | multiWrite[14]) == 38
                    && ((multiWrite[15] << 8) | multiWrite[16]) == 20,
                    ((multiWrite[13] << 8) | multiWrite[14]) + "/" + ((multiWrite[15] << 8) | multiWrite[16]));

                link.SendAndReceiveData(multiWrite, protocol.GetResponseFrameLength);
                Result<bool> writeResult = protocol.ParseWriteResponse(link.LastResponse);
                Check("多变量写：整帧返回成功", writeResult.IsSuccess, writeResult.ErrorMsg);

                // 注意：S7 的字地址就是字节地址，MW200 与 MW201 是**重叠**的两个字，
                // 所以连续两个字必须用「起点 200、长度 2」去读，不能分别读 200 和 201
                short[] writtenWords = server.ReadWordArray(
                    PlcAddress.Word(MemoryArea.M, 200, null, 2)).Data;
                Check("多变量写：MW200 起 2 字 = 0x1111/0x2222",
                    writtenWords != null && writtenWords.Length == 2
                    && writtenWords[0] == 0x1111 && writtenWords[1] == 0x2222,
                    writtenWords == null ? "<null>" : string.Join(",", writtenWords.Select(w => w.ToString("X4"))));
                Check("多变量写：位 1/0/1/1/0/0/1/0/1/1",
                    BitsEqual(server.ReadBitArray(PlcAddress.Bit(MemoryArea.M, 300, null, 10)).Data,
                        new[] { true, false, true, true, false, false, true, false, true, true }),
                    DescribeBits(server.ReadBitArray(PlcAddress.Bit(MemoryArea.M, 300, null, 10)).Data));
                Check("多变量写：DB7.DBW0 = 123",
                    server.ReadWord(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 7)).Data == 123,
                    server.ReadWord(PlcAddress.Word(MemoryArea.DB, 0, dbNumber: 7)).Data.ToString());

                // ---- 3. 位写必须是「按位打包」：8 个位只发 1 字节 ----
                byte[] bitWrite = protocol.BuildWriteData(
                    PlcAddress.Bit(MemoryArea.M, 400, null, 8),
                    new byte[] { 1, 0, 1, 0, 1, 0, 1, 0 });
                Check("位写帧：8 个位打包成 1 字节（0x55），长度字段按位 = 8",
                    bitWrite.Length == 19
                    && bitWrite[16] == 0x00 && bitWrite[17] == 0x08
                    && bitWrite[18] == 0x55,
                    "长度 " + bitWrite.Length + "、位长度 " + bitWrite[17] + "、数据 0x" + bitWrite[18].ToString("X2"));

                // ---- 4. 分段计划 ----
                var segment = (IFrameSegmentProtocol)protocol;
                IReadOnlyList<PlcAddress> wordPlan =
                    segment.PlanRead(PlcAddress.Word(MemoryArea.M, 0, null, 1000));
                Check("分段：1000 字拆成 467+467+66，地址按字节推进（934 / 1868）",
                    wordPlan.Count == 3
                    && wordPlan[0].Length == 467
                    && wordPlan[1].Address == 934 && wordPlan[1].Length == 467
                    && wordPlan[2].Address == 1868 && wordPlan[2].Length == 66,
                    string.Join(",", wordPlan.Select(a => a.Address + "+" + a.Length)));

                IReadOnlyList<PlcAddress> bitPlan =
                    segment.PlanRead(PlcAddress.Bit(MemoryArea.M, 0, null, 20000));
                Check("分段：位段长是 8 的倍数、地址按字节推进（7480 = 935 字节）",
                    bitPlan.Count == 3
                    && bitPlan[0].Length == 7480 && bitPlan[1].Address == 935
                    && bitPlan[1].Length == 7480 && bitPlan[2].Address == 1870
                    && bitPlan.All(a => a.Length % 8 == 0),
                    string.Join(",", bitPlan.Select(a => a.Address + "+" + a.Length)));

                Check("分段：不超限时只有 1 段",
                    segment.PlanRead(PlcAddress.Word(MemoryArea.M, 0, null, 467)).Count == 1, "");

                IReadOnlyList<PlcAddress> bitWritePlan =
                    segment.PlanWrite(PlcAddress.Bit(MemoryArea.M, 0, null, 20000));
                Check("分段写：位段 7400/7400/5200，地址按字节推进（925/1850）",
                    bitWritePlan.Count == 3
                    && bitWritePlan[0].Length == 7400
                    && bitWritePlan[1].Address == 925 && bitWritePlan[1].Length == 7400
                    && bitWritePlan[2].Address == 1850 && bitWritePlan[2].Length == 5200,
                    string.Join(",", bitWritePlan.Select(a => a.Address + "+" + a.Length)));

                // ---- 4b. 结构性错误：整条作业不成立时必须是作业级错误，而不是数据项错误 ----
                // 必须重新构帧：BuildMultiVarReadPack 会自增 PDU 引用，
                // 复用几分钟前那份字节数组会被判「响应引用不匹配」，把真实错误盖住
                byte[] zeroItem = protocol.BuildMultiVarReadPack(readAddresses);
                zeroItem[18] = 0x00;                       // 项数改成 0
                link.SendAndReceiveData(zeroItem, protocol.GetResponseFrameLength);
                Result<short[]> zeroResult = protocol.ParseReadWordResponse(link.LastResponse, 1);
                Check("多变量：项数为 0 回作业级错误（错误类 0x81）",
                    !zeroResult.IsSuccess && (zeroResult.ErrorMsg ?? "").Contains("0x81"),
                    zeroResult.ErrorMsg ?? "竟然成功了");

                // 项数与请求不一致：继续按项解析会把后续数据全解错，必须拒绝
                link.SendAndReceiveData(protocol.BuildMultiVarReadPack(readAddresses),
                    protocol.GetResponseFrameLength);
                byte[] tampered = (byte[])link.LastResponse.Clone();
                tampered[20] = 0x05;                       // 参数区 [项数] 改成 5
                Result<S7ItemValue[]> mismatch =
                    protocol.ParseMultiVarReadResponse(tampered, readAddresses);
                Check("多变量：响应项数与请求不一致被拒",
                    !mismatch.IsSuccess && (mismatch.ErrorMsg ?? "").Contains("不一致"),
                    mismatch.ErrorMsg ?? "竟然解析成功");

                // ---- 5. 端到端分段读：一次调用自动发 3 帧并拼接 ----
                short[] expected = new short[1000];
                for (int i = 0; i < expected.Length; i++)
                {
                    expected[i] = (short)(i * 3 + 1);
                }
                server.WriteWordArray(PlcAddress.Word(MemoryArea.M, 0, null, 1000), expected);

                var wordClient = new PlcTest.Client.PlcClient.Siemens.S7PlcClient(link, protocol);
                Check("分段读写使用已完成握手的客户端", wordClient.Connect().IsSuccess, "");
                int framesBefore = link.FrameCount;
                Result<short[]> big = wordClient.ReadWordArray(PlcAddress.Word(MemoryArea.M, 0, null, 1000));
                int framesUsed = link.FrameCount - framesBefore;

                Check("分段读：1000 字一次调用发出 3 帧", framesUsed == 3, framesUsed.ToString());
                Check("分段读：拼接结果与写入完全一致",
                    big.IsSuccess && big.Data.Length == 1000 && big.Data.SequenceEqual(expected),
                    big.IsSuccess
                        ? big.Data.Length + " 项，" + (big.Data.Length > 999 ? big.Data[999].ToString() : "?")
                        : big.ErrorMsg);

                // ---- 5b. 端到端分段位读：20000 位跨 3 帧 ----
                server.WriteBitArray(PlcAddress.Bit(MemoryArea.M, 5000, null, 8),
                    new[] { true, true, false, false, true, false, true, false });

                framesBefore = link.FrameCount;
                Result<bool[]> bigBits = wordClient.ReadBitArray(
                    PlcAddress.Bit(MemoryArea.M, 5000, null, 20000));
                framesUsed = link.FrameCount - framesBefore;

                Check("分段位读：20000 位一次调用发出 3 帧、返回 20000 项",
                    framesUsed == 3 && bigBits.IsSuccess && bigBits.Data.Length == 20000,
                    framesUsed + " 帧 / " + (bigBits.IsSuccess ? bigBits.Data.Length + " 项" : bigBits.ErrorMsg));
                Check("分段位读：位值跨帧保持一致（1/1/0/0/1/0/1/0）",
                    bigBits.IsSuccess
                    && BitsEqual(
                        new[] { bigBits.Data[0], bigBits.Data[1], bigBits.Data[2], bigBits.Data[3],
                                bigBits.Data[4], bigBits.Data[5], bigBits.Data[6], bigBits.Data[7] },
                        new[] { true, true, false, false, true, false, true, false }),
                    bigBits.IsSuccess ? DescribeBits(bigBits.Data.Take(8).ToArray()) : bigBits.ErrorMsg);

                // ---- 6. 端到端分段写 ----
                short[] toWrite = new short[600];
                for (int i = 0; i < toWrite.Length; i++)
                {
                    toWrite[i] = (short)(1000 + i);
                }
                framesBefore = link.FrameCount;
                Result<bool> bigWrite = wordClient.WriteWordArray(
                    PlcAddress.Word(MemoryArea.M, 2000, null, 600), toWrite);
                framesUsed = link.FrameCount - framesBefore;

                Check("分段写：600 字一次调用发出 2 帧", framesUsed == 2, framesUsed.ToString());
                Check("分段写：写入后服务端读回一致",
                    bigWrite.IsSuccess
                    && server.ReadWordArray(PlcAddress.Word(MemoryArea.M, 2000, null, 600))
                        .Data.SequenceEqual(toWrite),
                    bigWrite.IsSuccess ? "已写入" : bigWrite.ErrorMsg);
                wordClient.Disconnect();
            }
            finally
            {
                server.CloseServer();
            }
        }

        /// <summary>把一项多变量读结果转成可读文本，失败时给出错误码。</summary>
        private static string DescribeItem(S7ItemValue item)
        {
            if (item == null)
            {
                return "<null>";
            }
            if (!item.IsSuccess)
            {
                return "错误码 0x" + item.ErrorCode.ToString("X2");
            }
            if (item.IsBit)
            {
                return DescribeBits(item.Bits);
            }
            return item.Words == null ? "<无数据>" : string.Join(",", item.Words.Select(w => w.ToString("X4")));
        }

        private static string DescribeBits(bool[] bits)
        {
            return bits == null ? "<无数据>" : string.Join("", bits.Select(b => b ? "1" : "0"));
        }

        private static bool BitsEqual(bool[] actual, bool[] expected)
        {
            return actual != null && expected != null
                && actual.Length == expected.Length
                && actual.SequenceEqual(expected);
        }

        /// <summary>
        /// 西门子工作台：协议上架后界面要能起来。S7 只有 X/Y/M 三个区且都支持位/字，
        /// 正好验证「软元件列表与默认地址跟着协议走」这条路（默认区不是 D）。
        /// </summary>
        private static void TestSiemensWorkspaceForm()
        {
            Exception error = null;
            string title = null;
            int areaCount = 0;
            string firstAddress = null;
            bool parsed = false;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    IPlcClient client = new PlcClientBuilder().UseTcp("127.0.0.1", 102)
                        .UseSiemensS71200().Build();

                    using (var form = new PlcTest.View.Forms.PlcWorkspaceForm(
                        client, ProtocolType.SiemensS71200, "127.0.0.1:102"))
                    {
                        form.CreateControl();
                        title = form.Text;

                        var list = (System.Windows.Forms.ListBox)typeof(PlcTest.View.Forms.PlcWorkspaceForm)
                            .GetField("_lstAreas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        areaCount = list.Items.Count;

                        var panel = (PlcTest.View.Controls.AddressInputPanel)typeof(PlcTest.View.Forms.PlcWorkspaceForm)
                            .GetField("_addressPanel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        firstAddress = panel.AddressText;
                        parsed = panel.IsValid;
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join(15000);

            Check("西门子工作台可构建（界面上架后不炸）", error == null, error == null ? "" : error.Message);
            Check("西门子工作台标题带协议与地址",
                title != null && title.Contains("西门子 S7-1200") && title.Contains("127.0.0.1:102"),
                title ?? "<null>");
            Check("西门子软元件列表为 X/Y/M/DB 四项", areaCount == 4, areaCount.ToString());
            Check("西门子默认地址落在第一个软元件",
                firstAddress == "X0" && parsed, (firstAddress ?? "<null>") + "/" + parsed);
        }

        /// <summary>
        /// 拼一条 S7 数据响应：TPKT + COTP + S7 头（参数 2 字节）+ 参数 + 数据项。
        /// PDU 引用抄自请求，保证能通过引用校验。
        /// </summary>
        private static byte[] BuildS7DataResponse(byte[] request, byte[] dataItem)
        {
            return BuildS7DataResponse(request, dataItem, 0x00, 0x00);
        }

        /// <summary>
        /// 拼一条 S7 数据响应。注意响应头是 12 字节（比请求多 [错误类][错误码]），
        /// 参数区从偏移 19 开始、数据项从 21 开始——按 10 字节头算会整体错两位。
        /// </summary>
        private static byte[] BuildS7DataResponse(byte[] request, byte[] dataItem, byte errorClass, byte errorCode)
        {
            int total = 7 + 12 + 2 + dataItem.Length;
            byte[] response = new byte[total];
            response[0] = 0x03;
            response[2] = (byte)(total >> 8);
            response[3] = (byte)(total & 0xFF);
            response[4] = 0x02;
            response[5] = 0xF0;
            response[6] = 0x80;
            response[7] = 0x32;
            response[8] = 0x03;               // ROSCTR = Ack-Data
            response[11] = request[11];        // PDU 引用
            response[12] = request[12];
            response[13] = 0x00;
            response[14] = 0x02;               // 参数长度 2
            response[15] = (byte)(dataItem.Length >> 8);
            response[16] = (byte)(dataItem.Length & 0xFF);
            response[17] = errorClass;          // 错误类
            response[18] = errorCode;           // 错误码
            response[19] = 0x04;               // 功能码：读
            response[20] = 0x01;               // 项数
            Array.Copy(dataItem, 0, response, 21, dataItem.Length);
            return response;
        }

        #endregion

        #region 位/字门禁与归一化

        private static void TestAreaAccessRules()
        {
            var melsec = new MelsecMc3EBinaryClientProtocol();
            Check("三菱 D 只支持字", melsec.GetAreaAccess(MemoryArea.D) == AreaAccess.Word, melsec.GetAreaAccess(MemoryArea.D).ToString());
            Check("三菱 M 位字都支持", melsec.GetAreaAccess(MemoryArea.M) == AreaAccess.Both, "");

            // 修复点：SD 是字软元件，原来被"除 D 以外都是位"的规则误判，ReadWord 直接被拒
            Check("三菱 SD 支持字访问（原实现误判为位）", (melsec.GetAreaAccess(MemoryArea.SD) & AreaAccess.Word) != 0, "");

            var inovance = new InovanceModbusTcpClientProtocol();
            Check("汇川 D 支持字访问", (inovance.GetAreaAccess(MemoryArea.D) & AreaAccess.Word) != 0, "");
        }

        /// <summary>
        /// 逐项核对三菱 3E 软元件表：软元件代码、位/字能力、编号进制、默认最大编号。
        /// 期望值全部取自 Document/Melsec/寄存器地址.png（基本型 QCPU 软元件一览）。
        /// </summary>
        private static void TestMelsecDeviceTable()
        {
            var binary = new MelsecMc3EBinaryClientProtocol();
            var ascii = new MelsecMc3EAsciiClientProtocol();

            //                      区域               代码  二进制  访问能力          默认上限
            CheckDevice(MemoryArea.SM, "SM", 0x91, AreaAccess.Both, 1023, binary, ascii);
            CheckDevice(MemoryArea.SD, "SD", 0xA9, AreaAccess.Word, 1023, binary, ascii);
            CheckDevice(MemoryArea.X, "X*", 0x9C, AreaAccess.Both, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.Y, "Y*", 0x9D, AreaAccess.Both, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.M, "M*", 0x90, AreaAccess.Both, 8191, binary, ascii);
            CheckDevice(MemoryArea.L, "L*", 0x92, AreaAccess.Both, 2027, binary, ascii);
            CheckDevice(MemoryArea.F, "F*", 0x93, AreaAccess.Both, 1023, binary, ascii);
            CheckDevice(MemoryArea.V, "V*", 0x94, AreaAccess.Both, 1023, binary, ascii);
            CheckDevice(MemoryArea.B, "B*", 0xA0, AreaAccess.Both, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.D, "D*", 0xA8, AreaAccess.Word, 11135, binary, ascii);
            CheckDevice(MemoryArea.W, "W*", 0xB4, AreaAccess.Word, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.TS, "TS", 0xC1, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.TC, "TC", 0xC0, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.TN, "TN", 0xC2, AreaAccess.Word, 511, binary, ascii);
            CheckDevice(MemoryArea.SS, "SS", 0xC7, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.SC, "SC", 0xC6, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.SN, "SN", 0xC8, AreaAccess.Word, 511, binary, ascii);
            CheckDevice(MemoryArea.CS, "CS", 0xC4, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.CC, "CC", 0xC3, AreaAccess.Bit, 511, binary, ascii);
            CheckDevice(MemoryArea.CN, "CN", 0xC5, AreaAccess.Word, 511, binary, ascii);
            CheckDevice(MemoryArea.SB, "SB", 0xA1, AreaAccess.Both, 0x3FF, binary, ascii);
            CheckDevice(MemoryArea.SW, "SW", 0xB5, AreaAccess.Word, 0x3FF, binary, ascii);
            CheckDevice(MemoryArea.S, "S*", 0x98, AreaAccess.Both, 2027, binary, ascii);
            CheckDevice(MemoryArea.DX, "DX", 0xA2, AreaAccess.Bit, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.DY, "DY", 0xA3, AreaAccess.Bit, 0x7FF, binary, ascii);
            CheckDevice(MemoryArea.Z, "Z*", 0xCC, AreaAccess.Word, 9, binary, ascii);
            CheckDevice(MemoryArea.R, "R*", 0xAF, AreaAccess.Word, 32767, binary, ascii);
            CheckDevice(MemoryArea.ZR, "ZR", 0xB0, AreaAccess.Word, 0xFFFF, binary, ascii);

            // 图中共 28 个软元件区域（功能输入/输出/功能寄存器为访问禁止，未建模）
            Check("软元件表覆盖 28 项且无重复", Melsec3E4EDeviceCatalog.All.Count() == 28,
                Melsec3E4EDeviceCatalog.All.Count().ToString());

            // 编号进制：X/Y/B/W/SB/SW/DX/DY/ZR 为 16 进制，其余 10 进制
            Check("D100 按十进制补零 → 000100",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.D).FormatIndex(100, 6) == "000100",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.D).FormatIndex(100, 6));
            Check("X(31) 按十六进制 → 00001F",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.X).FormatIndex(31, 6) == "00001F",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.X).FormatIndex(31, 6));
            Check("W(17) 按十六进制 → 000011 而非 000017",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.W).FormatIndex(17, 6) == "000011",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.W).FormatIndex(17, 6));
            Check("M100 按十进制 → 000100",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.M).FormatIndex(100, 6) == "000100",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.M).FormatIndex(100, 6));
            Check("ZR 上限 0xFFFF 按十六进制 → 00FFFF",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.ZR).FormatIndex(0xFFFF, 6) == "00FFFF",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.ZR).FormatIndex(0xFFFF, 6));
            Check("R 为十进制（图中标注 10 进制）",
                Melsec3E4EDeviceCatalog.Get(MemoryArea.R).Radix == MelsecDeviceRadix.Decimal, "");

            // 报文层验证：3E ASCII 请求第 32~37 字符就是起始地址
            byte[] dRequest = ascii.BuildCompletePack(ascii.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4)));
            Check("3E ASCII 读 D100 报文地址字段 = 000100（修复前为 000064）",
                Encoding.ASCII.GetString(dRequest, 32, 6) == "000100", Encoding.ASCII.GetString(dRequest, 32, 6));

            byte[] xRequest = ascii.BuildCompletePack(ascii.BuildReadData(PlcAddress.Bit(MemoryArea.X, 31, null, 8)));
            Check("3E ASCII 读 X(31) 报文地址字段 = 00001F",
                Encoding.ASCII.GetString(xRequest, 32, 6) == "00001F", Encoding.ASCII.GetString(xRequest, 32, 6));

            byte[] wWrite = ascii.BuildCompletePack(
                ascii.BuildWriteData(PlcAddress.Word(MemoryArea.W, 17, null, 1), new byte[] { 0x30, 0x30, 0x30, 0x31 }));
            Check("3E ASCII 写 W(17) 报文地址字段 = 000011",
                Encoding.ASCII.GetString(wWrite, 32, 6) == "000011", Encoding.ASCII.GetString(wWrite, 32, 6));

            // 门禁：TS 只能按位（字访问在 PLC 侧会返回 4032H），必须提前拦住
            var tsWordHolder = new CaptureCommunication();
            var tsWordClient = new CommunicationPlcClient(tsWordHolder, new MelsecMc3EBinaryClientProtocol());
            var tsWord = tsWordClient.ReadWord(PlcAddress.Word(MemoryArea.TS, 0));
            Check("ReadWord(TS) 被门禁拒绝且未发报文",
                !tsWord.IsSuccess && tsWordHolder.LastRequest == null, tsWord.ErrorMsg ?? "");

            var tsBitHolder = new CaptureCommunication();
            var tsBitClient = new CommunicationPlcClient(tsBitHolder, new MelsecMc3EBinaryClientProtocol());
            tsBitClient.ReadBit(PlcAddress.Bit(MemoryArea.TS, 0));
            Check("ReadBit(TS) 放行", tsBitHolder.LastRequest != null, "未发出报文");

            var dxHolder = new CaptureCommunication();
            var dxClient = new CommunicationPlcClient(dxHolder, new MelsecMc3EBinaryClientProtocol());
            var dxWord = dxClient.ReadWord(PlcAddress.Word(MemoryArea.DX, 0));
            Check("ReadWord(DX) 被门禁拒绝", !dxWord.IsSuccess && dxHolder.LastRequest == null, dxWord.ErrorMsg ?? "");

            // GetMaxIndex 收进协议接口后，声明了上限的协议自动获得范围校验
            var d3eHolder = new CaptureCommunication();
            var d3eClient = new CommunicationPlcClient(d3eHolder, new MelsecMc3EBinaryClientProtocol());
            var d3eOver = d3eClient.ReadWord(PlcAddress.Word(MemoryArea.D, 11136));
            Check("3E 读 D11136 被范围校验拒绝（上限 11135）",
                !d3eOver.IsSuccess && d3eHolder.LastRequest == null && d3eOver.Kind == ErrorKind.Validation,
                $"{d3eOver.Kind}/{d3eOver.ErrorMsg}");

            // 汇川接入软元件表后同样获得编号范围校验（H3U 的 D 上限 8511）
            var modbusHolder = new CaptureCommunication();
            var modbusClient = new CommunicationPlcClient(modbusHolder, new InovanceModbusTcpClientProtocol());
            var modbusOver = modbusClient.ReadWord(PlcAddress.Word(MemoryArea.D, 9000));
            Check("汇川读 D9000 被范围校验拒绝（H3U 上限 8511）",
                !modbusOver.IsSuccess && modbusHolder.LastRequest == null && modbusOver.Kind == ErrorKind.Validation,
                $"{modbusOver.Kind}/{modbusOver.ErrorMsg}");
        }

        private static void CheckDevice(MemoryArea area, string code, int binaryCode, AreaAccess access,
            int maxIndex, IPlcClientProtocol binaryProtocol, IPlcClientProtocol asciiProtocol)
        {
            var spec = Melsec3E4EDeviceCatalog.Get(area);
            int expectedAsciiWord = (code[0] << 8) | code[1];
            bool ok = spec.AsciiCode == code
                && spec.BinaryCode == binaryCode
                && spec.Access == access
                && spec.DefaultMaxIndex == maxIndex
                && asciiProtocol.GetMemoryCode(area) == expectedAsciiWord
                && binaryProtocol.GetMemoryCode(area) == binaryCode
                && binaryProtocol.GetAreaAccess(area) == access
                && asciiProtocol.GetAreaAccess(area) == access;
            Check($"软元件 {area.ToString().PadRight(2)} {code} 与手册一致", ok,
                $"ascii={spec.AsciiCode}/bin=0x{spec.BinaryCode:X2}/access={spec.Access}/max={spec.DefaultMaxIndex}");
        }

        /// <summary>
        /// 1E 帧软元件表核对（依据 Document/Melsec/1E寄存器地址.png，编号范围取 FX3G/FX3GC 列）。
        /// </summary>
        private static void TestMelsec1EDeviceTable()
        {
            var binary = new MelsecMc1EBinaryClientProtocol();
            var ascii = new MelsecMc1EAsciiClientProtocol();

            //                     区域               代码  码值    访问能力           FX3G 上限
            Check1EDevice(MemoryArea.D, "D ", 0x4420, AreaAccess.Word, 7999, binary, ascii);
            Check1EDevice(MemoryArea.R, "R ", 0x5220, AreaAccess.Word, 23999, binary, ascii);
            Check1EDevice(MemoryArea.TN, "TN", 0x544E, AreaAccess.Word, 319, binary, ascii);
            Check1EDevice(MemoryArea.TS, "TS", 0x5453, AreaAccess.Bit, 319, binary, ascii);
            Check1EDevice(MemoryArea.TC, "TC", 0x5443, AreaAccess.Bit, 319, binary, ascii);
            Check1EDevice(MemoryArea.CN, "CN", 0x434E, AreaAccess.Word, 199, binary, ascii);
            Check1EDevice(MemoryArea.CS, "CS", 0x4353, AreaAccess.Bit, 199, binary, ascii);
            Check1EDevice(MemoryArea.CC, "CC", 0x4343, AreaAccess.Bit, 199, binary, ascii);
            Check1EDevice(MemoryArea.X, "X ", 0x5820, AreaAccess.Both, 127, binary, ascii);
            Check1EDevice(MemoryArea.Y, "Y ", 0x5920, AreaAccess.Both, 127, binary, ascii);
            Check1EDevice(MemoryArea.M, "M ", 0x4D20, AreaAccess.Both, 7679, binary, ascii);
            Check1EDevice(MemoryArea.S, "S ", 0x5320, AreaAccess.Both, 4095, binary, ascii);

            Check("1E 软元件表为 12 项（不含 SM/SD/W/B/Z/ZR）",
                Melsec1EDeviceCatalog.All.Count() == 12, Melsec1EDeviceCatalog.All.Count().ToString());

            // FX3G / FX3GC 上限：起始编号
            Check("FX3G D7999 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.D, 7999, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G D8000 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.D, 8000, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G R23999 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.R, 23999, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G R24000 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.R, 24000, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G X127 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.X, 127, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G X128 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.X, 128, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G M7679 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.M, 7679, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G M7680 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.M, 7680, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G S4095 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.S, 4095, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G S4096 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.S, 4096, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G T319 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.TS, 319, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G T320 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.TS, 320, 1, Melsec1ECpuModel.Fx3G) != null, "");
            Check("FX3G C199 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.CN, 199, 1, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G C200 拒绝", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.CN, 200, 1, Melsec1ECpuModel.Fx3G) != null, "");

            // 连续访问要看末点
            Check("FX3G D7980 读 20 点放行（末点 7999）",
                Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.D, 7980, 20, Melsec1ECpuModel.Fx3G) == null, "");
            Check("FX3G D7990 读 20 点拒绝（末点 8009）",
                Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.D, 7990, 20, Melsec1ECpuModel.Fx3G) != null, "");

            // FX3U / FX3UC 上限更宽，切换机型后应放行
            Check("FX3U R32767 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.R, 32767, 1, Melsec1ECpuModel.Fx3U) == null, "");
            Check("FX3U X255 放行", Melsec1EDeviceCatalog.ValidateIndex(MemoryArea.X, 255, 1, Melsec1ECpuModel.Fx3U) == null, "");

            // 门禁：TS 是触点，只能按位
            var tsWordHolder = new CaptureCommunication();
            var tsWordClient = new CommunicationPlcClient(tsWordHolder, new MelsecMc1EBinaryClientProtocol());
            var tsWord = tsWordClient.ReadWord(PlcAddress.Word(MemoryArea.TS, 0));
            Check("1E ReadWord(TS) 被门禁拒绝且未发报文",
                !tsWord.IsSuccess && tsWordHolder.LastRequest == null, tsWord.ErrorMsg ?? "");

            var tsBitHolder = new CaptureCommunication();
            var tsBitClient = new CommunicationPlcClient(tsBitHolder, new MelsecMc1EBinaryClientProtocol());
            tsBitClient.ReadBit(PlcAddress.Bit(MemoryArea.TS, 0));
            Check("1E ReadBit(TS) 放行", tsBitHolder.LastRequest != null, "未发出报文");

            // 端到端：超范围在客户端就被拦成 Validation，不落到 PLC
            var overHolder = new CaptureCommunication();
            var overClient = new CommunicationPlcClient(overHolder, new MelsecMc1EBinaryClientProtocol());
            var over = overClient.ReadWord(PlcAddress.Word(MemoryArea.D, 8000));
            Check("1E 读 D8000 被范围校验拒绝（Kind=Validation）",
                !over.IsSuccess && overHolder.LastRequest == null && over.Kind == ErrorKind.Validation,
                $"{over.Kind}/{over.ErrorMsg}");

            // 帧结构必须与原实现逐字节一致（本次只改软元件表与范围校验，不动报文）
            byte[] d0 = binary.BuildCompletePack(binary.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 1)));
            byte[] expected = { 0x01, 0xFF, 0x0A, 0x00, 0x00, 0x00, 0x00, 0x00, 0x20, 0x44, 0x01, 0x00 };
            Check("1E Binary 帧结构未变（D0 字读 12 字节）", d0.SequenceEqual(expected), BitConverter.ToString(d0));

            byte[] a = ascii.BuildCompletePack(ascii.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4)));
            Check("1E ASCII 代码字段 4420 @8..11", Encoding.ASCII.GetString(a, 8, 4) == "4420", Encoding.ASCII.GetString(a, 8, 4));
            Check("1E ASCII 编号字段 8 字符十六进制 @12..19", Encoding.ASCII.GetString(a, 12, 8) == "00000064", Encoding.ASCII.GetString(a, 12, 8));
            Check("1E ASCII 总长未变（24 字符）", a.Length == 24, a.Length.ToString());
        }

        private static void Check1EDevice(MemoryArea area, string codeText, int code, AreaAccess access,
            int maxFx3G, IPlcClientProtocol binary, IPlcClientProtocol ascii)
        {
            var spec = Melsec1EDeviceCatalog.Get(area);
            bool ok = spec.CodeText == codeText
                && spec.Code == code
                && spec.Access == access
                && spec.GetMaxIndex(Melsec1ECpuModel.Fx3G) == maxFx3G
                && binary.GetMemoryCode(area) == code
                && ascii.GetMemoryCode(area) == code
                && binary.GetAreaAccess(area) == access
                && ascii.GetAreaAccess(area) == access;
            Check($"1E 软元件 {area.ToString().PadRight(2)} {codeText.Trim()} 与 FX3G 表一致", ok,
                $"code=0x{spec.Code:X4}/access={spec.Access}/max={spec.GetMaxIndex(Melsec1ECpuModel.Fx3G)}");
        }

        /// <summary>
        /// 4E 接入 Melsec3E4EDeviceCatalog 后的核对：应与 3E 完全一致，且修掉原有两处偏差。
        /// </summary>
        private static void TestMelsec4EDeviceTable()
        {
            var binary = new MelsecMc4EBinaryClientProtocol();
            var ascii = new MelsecMc4EAsciiClientProtocol();
            var binary3E = new MelsecMc3EBinaryClientProtocol();

            // 4E 两协议的全部软元件必须与共用表逐项吻合
            int mismatch = 0;
            string firstBad = "";
            foreach (var spec in Melsec3E4EDeviceCatalog.All)
            {
                bool same = binary.GetMemoryCode(spec.Area) == spec.BinaryCode
                    && ascii.GetMemoryCode(spec.Area) == spec.AsciiCodeWord
                    && binary.GetAreaAccess(spec.Area) == spec.Access
                    && ascii.GetAreaAccess(spec.Area) == spec.Access
                    && binary.GetMaxIndex(spec.Area) == spec.DefaultMaxIndex
                    && ascii.GetMaxIndex(spec.Area) == spec.DefaultMaxIndex;
                if (!same)
                {
                    mismatch++;
                    if (firstBad.Length == 0)
                    {
                        firstBad = spec.Area.ToString();
                    }
                }
            }
            Check("4E 两协议与共用表逐项一致（28 项）", mismatch == 0, $"不一致 {mismatch} 项，首个 {firstBad}");
            Check("4E Binary 码值与 3E Binary 完全相同",
                Melsec3E4EDeviceCatalog.All.All(s => binary.GetMemoryCode(s.Area) == binary3E.GetMemoryCode(s.Area)), "");

            // 回归：4E Binary 原来把 TS 与 TC 合并成同一条 return 0xC0
            Check("4E Binary TS = 0xC1（原实现与 TC 合并成 0xC0）",
                binary.GetMemoryCode(MemoryArea.TS) == 0xC1, $"0x{binary.GetMemoryCode(MemoryArea.TS):X2}");
            Check("4E Binary TC = 0xC0", binary.GetMemoryCode(MemoryArea.TC) == 0xC0,
                $"0x{binary.GetMemoryCode(MemoryArea.TC):X2}");

            // 4E ASCII 地址进制：原来读、写两处都按十进制补零
            byte[] d = ascii.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4));
            Check("4E ASCII 读 D100 地址 = 000100（修复前为 000064）",
                Encoding.ASCII.GetString(d, 10, 6) == "000100", Encoding.ASCII.GetString(d, 10, 6));

            byte[] x = ascii.BuildReadData(PlcAddress.Bit(MemoryArea.X, 31, null, 8));
            Check("4E ASCII 读 X(31) 地址 = 00001F",
                Encoding.ASCII.GetString(x, 10, 6) == "00001F", Encoding.ASCII.GetString(x, 10, 6));

            byte[] w = ascii.BuildWriteData(PlcAddress.Word(MemoryArea.W, 17, null, 1),
                new byte[] { 0x30, 0x30, 0x30, 0x31 });
            Check("4E ASCII 写 W(17) 地址 = 000011",
                Encoding.ASCII.GetString(w, 10, 6) == "000011", Encoding.ASCII.GetString(w, 10, 6));

            // 4E 现在也获得编号范围校验与位/字收紧
            var overHolder = new CaptureCommunication();
            var overClient = new CommunicationPlcClient(overHolder, new MelsecMc4EBinaryClientProtocol());
            var over = overClient.ReadWord(PlcAddress.Word(MemoryArea.D, 11136));
            Check("4E 读 D11136 被范围校验拒绝（Kind=Validation）",
                !over.IsSuccess && overHolder.LastRequest == null && over.Kind == ErrorKind.Validation,
                $"{over.Kind}/{over.ErrorMsg}");

            var tsHolder = new CaptureCommunication();
            var tsClient = new CommunicationPlcClient(tsHolder, new MelsecMc4EBinaryClientProtocol());
            var tsWord = tsClient.ReadWord(PlcAddress.Word(MemoryArea.TS, 0));
            Check("4E ReadWord(TS) 被门禁拒绝", !tsWord.IsSuccess && tsHolder.LastRequest == null, tsWord.ErrorMsg ?? "");
        }

        /// <summary>
        /// 汇川 Modbus 软元件表核对（依据 Document/Inovance/Easy寄存器地址.png 与 H3U寄存器地址.png）。
        /// </summary>
        private static void TestInovanceDeviceTable()
        {
            var h3u = new InovanceModbusTcpClientProtocol();
            var easy = new InovanceModbusTcpClientProtocol { CpuModel = InovanceCpuModel.Easy };
            var rtu = new InovanceModbusRtuClientProtocol();

            // 基地址与地址空间（H3U / Easy 基地址相同）
            CheckModbus(MemoryArea.M, 0x0000, AreaAccess.Bit, 8511, 7999);
            CheckModbus(MemoryArea.SM, 0x2400, AreaAccess.Bit, 1023, -1);
            CheckModbus(MemoryArea.B, 0x3000, AreaAccess.Bit, -1, 32767);
            CheckModbus(MemoryArea.S, 0xE000, AreaAccess.Bit, 4095, 4095);
            CheckModbus(MemoryArea.TS, 0xF000, AreaAccess.Bit, 511, -1);
            CheckModbus(MemoryArea.CS, 0xF400, AreaAccess.Bit, 255, -1);
            CheckModbus(MemoryArea.X, 0xF800, AreaAccess.Bit, 255, 1023);
            CheckModbus(MemoryArea.Y, 0xFC00, AreaAccess.Bit, 255, 1023);
            CheckModbus(MemoryArea.D, 0x0000, AreaAccess.Word, 8511, 7999);
            CheckModbus(MemoryArea.SD, 0x2400, AreaAccess.Word, 1023, -1);
            CheckModbus(MemoryArea.R, 0x3000, AreaAccess.Word, 32767, 32767);
            CheckModbus(MemoryArea.TN, 0xF000, AreaAccess.Word, 255, -1);
            CheckModbus(MemoryArea.CN, 0xF400, AreaAccess.Word, 255, -1);

            // 机型独有区
            Check("Easy 有 B 区", InovanceDeviceCatalog.Contains(MemoryArea.B, InovanceCpuModel.Easy), "");
            Check("H3U 没有 B 区", !InovanceDeviceCatalog.Contains(MemoryArea.B, InovanceCpuModel.H3U), "");
            Check("Easy 没有定时器触点", !InovanceDeviceCatalog.Contains(MemoryArea.TS, InovanceCpuModel.Easy), "");
            Check("H3U 有定时器触点", InovanceDeviceCatalog.Contains(MemoryArea.TS, InovanceCpuModel.H3U), "");
            Check("H3U 有特殊寄存器 SD", InovanceDeviceCatalog.Contains(MemoryArea.SD, InovanceCpuModel.H3U), "");
            Check("Easy 没有特殊继电器 SM", !InovanceDeviceCatalog.Contains(MemoryArea.SM, InovanceCpuModel.Easy), "");

            // 报文层：线圈用 01、寄存器用 03，地址 = 基地址 + 编号
            byte[] mM = h3u.BuildReadData(PlcAddress.Bit(MemoryArea.M, 100, null, 1));
            Check("汇川 M100 位读 → 功能码 01 地址 0x0064",
                mM[0] == 0x01 && mM[1] == 0x00 && mM[2] == 0x64, BitConverter.ToString(mM));

            byte[] dD = h3u.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4));
            Check("汇川 D100 字读 → 功能码 03 地址 0x0064",
                dD[0] == 0x03 && dD[1] == 0x00 && dD[2] == 0x64, BitConverter.ToString(dD));

            byte[] xX = h3u.BuildReadData(PlcAddress.Bit(MemoryArea.X, 10, null, 1));
            Check("汇川 X10 → 地址 0xF80A",
                xX[1] == 0xF8 && xX[2] == 0x0A, BitConverter.ToString(xX));

            byte[] yEasy = easy.BuildReadData(PlcAddress.Bit(MemoryArea.Y, 1023, null, 1));
            Check("Easy Y1023 → 地址 0xFFFF（地址空间边界）",
                yEasy[1] == 0xFF && yEasy[2] == 0xFF, BitConverter.ToString(yEasy));

            // 门禁：D 只允许字访问（原来标 Both，ReadBit(D) 会静默读到 M 区）
            var dBitHolder = new CaptureCommunication();
            var dBitClient = new CommunicationPlcClient(dBitHolder, new InovanceModbusTcpClientProtocol());
            var dBit = dBitClient.ReadBit(PlcAddress.Bit(MemoryArea.D, 0));
            Check("汇川 ReadBit(D) 被拒绝（修复：原实现会误读 M0）",
                !dBit.IsSuccess && dBitHolder.LastRequest == null, dBit.ErrorMsg ?? "");

            // 门禁：X/Y 只能按位
            var xWordHolder = new CaptureCommunication();
            var xWordClient = new CommunicationPlcClient(xWordHolder, new InovanceModbusTcpClientProtocol());
            var xWord = xWordClient.ReadWord(PlcAddress.Word(MemoryArea.X, 0));
            Check("汇川 ReadWord(X) 被拒绝", !xWord.IsSuccess && xWordHolder.LastRequest == null, xWord.ErrorMsg ?? "");

            // 范围校验：H3U 的 X 只有 0~255，Easy 有 0~1023
            var h3uOverHolder = new CaptureCommunication();
            var h3uOverClient = new CommunicationPlcClient(h3uOverHolder, new InovanceModbusTcpClientProtocol());
            var h3uOver = h3uOverClient.ReadBit(PlcAddress.Bit(MemoryArea.X, 256));
            Check("H3U X256 被范围校验拒绝（上限 255）",
                !h3uOver.IsSuccess && h3uOverHolder.LastRequest == null && h3uOver.Kind == ErrorKind.Validation,
                $"{h3uOver.Kind}/{h3uOver.ErrorMsg}");

            var easyOkHolder = new CaptureCommunication();
            var easyOkClient = new CommunicationPlcClient(easyOkHolder,
                new InovanceModbusTcpClientProtocol { CpuModel = InovanceCpuModel.Easy });
            easyOkClient.ReadBit(PlcAddress.Bit(MemoryArea.X, 1023));
            Check("Easy X1023 放行（上限 1023）", easyOkHolder.LastRequest != null, "未发出报文");

            // Easy 下选定时器应报"机型没有该软元件"
            var easyTsHolder = new CaptureCommunication();
            var easyTsClient = new CommunicationPlcClient(easyTsHolder,
                new InovanceModbusTcpClientProtocol { CpuModel = InovanceCpuModel.Easy });
            var easyTs = easyTsClient.ReadBit(PlcAddress.Bit(MemoryArea.TS, 0));
            Check("Easy 读 T0 被拒绝（机型无定时器）",
                !easyTs.IsSuccess && easyTsHolder.LastRequest == null, easyTs.ErrorMsg ?? "");

            // RTU 与 TCP 共用同一张表
            Check("RTU 与 TCP 基地址一致",
                rtu.GetMemoryCode(MemoryArea.X) == h3u.GetMemoryCode(MemoryArea.X)
                && rtu.GetMaxIndex(MemoryArea.X) == h3u.GetMaxIndex(MemoryArea.X), "");
        }

        private static void CheckModbus(MemoryArea area, int baseAddress, AreaAccess access,
            int maxH3U, int maxEasy)
        {
            var spec = InovanceDeviceCatalog.Get(
                area, maxH3U >= 0 ? InovanceCpuModel.H3U : InovanceCpuModel.Easy);
            bool ok = spec.BaseAddress == baseAddress
                && spec.Access == access
                && spec.MaxIndexH3U == maxH3U
                && spec.MaxIndexEasy == maxEasy;
            Check($"汇川 {area.ToString().PadRight(2)} 基址 0x{baseAddress:X4} / {access}",
                ok,
                $"base=0x{spec.BaseAddress:X4}/access={spec.Access}/h3u={spec.MaxIndexH3U}/easy={spec.MaxIndexEasy}");
        }

        /// <summary>
        /// 界面下拉框的数据源：每个协议实际支持哪些软元件区域，必须只包含真实的。
        /// </summary>
        private static void TestSupportedAreas()
        {
            var melsec3E = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            Check("3E 暴露 28 个区域", melsec3E.GetSupportedAreas().Count == 28,
                melsec3E.GetSupportedAreas().Count.ToString());
            Check("3E 暴露 SD", melsec3E.GetSupportedAreas().Contains(MemoryArea.SD), "");

            var melsec1E = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc1EBinaryClientProtocol());
            Check("1E 暴露 12 个区域", melsec1E.GetSupportedAreas().Count == 12,
                melsec1E.GetSupportedAreas().Count.ToString());
            Check("1E 不暴露 SM（1E 无此软元件）", !melsec1E.GetSupportedAreas().Contains(MemoryArea.SM), "");
            Check("1E 不暴露 ZR（1E 无此软元件）", !melsec1E.GetSupportedAreas().Contains(MemoryArea.ZR), "");

            var h3u = new CommunicationPlcClient(new CaptureCommunication(), new InovanceModbusTcpClientProtocol());
            Check("汇川 H3U 暴露 12 个区域", h3u.GetSupportedAreas().Count == 12,
                string.Join(",", h3u.GetSupportedAreas().Select(a => a.ToString())));
            Check("H3U 不暴露 B（H3U 无 B 区）", !h3u.GetSupportedAreas().Contains(MemoryArea.B), "");
            Check("H3U 暴露定时器 TN", h3u.GetSupportedAreas().Contains(MemoryArea.TN), "");

            var easy = new CommunicationPlcClient(new CaptureCommunication(),
                new InovanceModbusTcpClientProtocol { CpuModel = InovanceCpuModel.Easy });
            Check("汇川 Easy 暴露 7 个区域", easy.GetSupportedAreas().Count == 7,
                string.Join(",", easy.GetSupportedAreas().Select(a => a.ToString())));
            Check("Easy 不暴露 TS（Easy 无定时器）", !easy.GetSupportedAreas().Contains(MemoryArea.TS), "");
            Check("Easy 暴露 B", easy.GetSupportedAreas().Contains(MemoryArea.B), "");

            // 界面据此决定走位分支还是字分支
            Check("汇川 D 只支持字", h3u.GetAreaAccess(MemoryArea.D) == AreaAccess.Word, h3u.GetAreaAccess(MemoryArea.D).ToString());
            Check("汇川 M 只支持位", h3u.GetAreaAccess(MemoryArea.M) == AreaAccess.Bit, h3u.GetAreaAccess(MemoryArea.M).ToString());
            Check("三菱 M 位字均可", melsec3E.GetAreaAccess(MemoryArea.M) == AreaAccess.Both, melsec3E.GetAreaAccess(MemoryArea.M).ToString());
            Check("三菱 SD 只支持字（界面原先按位处理）",
                melsec3E.GetAreaAccess(MemoryArea.SD) == AreaAccess.Word, melsec3E.GetAreaAccess(MemoryArea.SD).ToString());
        }

        /// <summary>
        /// 汇川 C200–C255 是 32 位计数器：地址另起 0xF700 段、每点占两个寄存器、不支持 0x06 单写。
        /// 手册例子：读写 C205–C208 这 4 个计数器 → 地址 0xF70A，寄存器数量 8。
        /// </summary>
        private static void TestInovance32BitCounter()
        {
            var h3u = new InovanceModbusTcpClientProtocol();
            var cn = InovanceDeviceCatalog.Get(MemoryArea.CN, InovanceCpuModel.H3U);

            // 地址段划分
            Check("CN 分为两段", cn.Segments.Count == 2, cn.Segments.Count.ToString());
            Check("CN 首段 C0~C199 @0xF400，每点 1 寄存器",
                cn.Segments[0].StartIndex == 0 && cn.Segments[0].EndIndex == 199
                && cn.Segments[0].BaseAddress == 0xF400 && cn.Segments[0].RegistersPerPoint == 1, "");
            Check("CN 次段 C200~C255 @0xF700，每点 2 寄存器",
                cn.Segments[1].StartIndex == 200 && cn.Segments[1].EndIndex == 255
                && cn.Segments[1].BaseAddress == 0xF700 && cn.Segments[1].RegistersPerPoint == 2, "");

            // 编号 → 地址
            Check("C0 → 0xF400", cn.ResolveStartAddress(0) == 0xF400, $"0x{cn.ResolveStartAddress(0):X4}");
            Check("C199 → 0xF4C7", cn.ResolveStartAddress(199) == 0xF4C7, $"0x{cn.ResolveStartAddress(199):X4}");
            Check("C200 → 0xF700（原实现会算成 0xF4C8）",
                cn.ResolveStartAddress(200) == 0xF700, $"0x{cn.ResolveStartAddress(200):X4}");
            Check("C205 → 0xF70A（手册例子）",
                cn.ResolveStartAddress(205) == 0xF70A, $"0x{cn.ResolveStartAddress(205):X4}");
            Check("C255 → 0xF76E", cn.ResolveStartAddress(255) == 0xF76E, $"0x{cn.ResolveStartAddress(255):X4}");

            // 点数 → 寄存器个数
            Check("C100 读 1 点 = 1 个寄存器", cn.ResolveRegisterCount(100, 1) == 1, "");
            Check("C205 读 1 点 = 2 个寄存器", cn.ResolveRegisterCount(205, 1) == 2, "");
            Check("C205 读 4 点 = 8 个寄存器（手册例子）", cn.ResolveRegisterCount(205, 4) == 8, "");

            // 报文层
            byte[] readOne = h3u.BuildReadData(PlcAddress.Word(MemoryArea.CN, 205, null, 1));
            Check("读 C205 → 03 / 地址 0xF70A / 数量 2",
                readOne[0] == 0x03 && readOne[1] == 0xF7 && readOne[2] == 0x0A
                && readOne[3] == 0x00 && readOne[4] == 0x02, BitConverter.ToString(readOne));

            byte[] readFour = h3u.BuildReadData(PlcAddress.Word(MemoryArea.CN, 205, null, 4));
            Check("读 C205 起 4 点 → 数量 8", readFour[3] == 0x00 && readFour[4] == 0x08,
                BitConverter.ToString(readFour));

            // 跨段访问必须拒绝
            Check("C190 读 10 点不跨段", cn.CanAccess(190, 10), "");
            Check("C195 读 10 点跨段（末点 204 > 199）", !cn.CanAccess(195, 10), "");

            var crossHolder = new CaptureCommunication();
            var crossClient = new CommunicationPlcClient(crossHolder, new InovanceModbusTcpClientProtocol());
            var cross = crossClient.ReadWordArray(PlcAddress.Word(MemoryArea.CN, 195, null, 10));
            Check("跨段读取被拒且未发报文",
                !cross.IsSuccess && crossHolder.LastRequest == null, cross.ErrorMsg ?? "");

            // 写入：32 位段必须 4 字节、走 0x10
            byte[] w32 = h3u.BuildWriteData(PlcAddress.Word(MemoryArea.CN, 205, null, 1),
                new byte[] { 0x00, 0x03, 0x00, 0x05 });
            Check("写 C205 使用 0x10（32 位寄存器不支持 0x06）", w32[0] == 0x10, BitConverter.ToString(w32));
            Check("写 C205 数量 2、字节数 4",
                w32[3] == 0x00 && w32[4] == 0x02 && w32[5] == 0x04, BitConverter.ToString(w32));

            byte[] w16 = h3u.BuildWriteData(PlcAddress.Word(MemoryArea.CN, 100, null, 1),
                new byte[] { 0x00, 0x07 });
            Check("写 C100（16 位）仍用 0x06", w16[0] == 0x06, BitConverter.ToString(w16));

            // 写入长度不匹配要被挡住
            var wBadHolder = new CaptureCommunication();
            var wBadClient = new CommunicationPlcClient(wBadHolder, new InovanceModbusTcpClientProtocol());
            var wBad = wBadClient.WriteWordArray(PlcAddress.Word(MemoryArea.CN, 205, null, 1), new short[] { 7 });
            Check("写 C205 只给 1 个 short 被拒（需要 2 个）",
                !wBad.IsSuccess && wBadHolder.LastRequest == null, wBad.ErrorMsg ?? "");

            // 端到端：给 2 个 short 能发出去
            var wOkHolder = new CaptureCommunication();
            var wOkClient = new CommunicationPlcClient(wOkHolder, new InovanceModbusTcpClientProtocol());
            wOkClient.WriteWordArray(PlcAddress.Word(MemoryArea.CN, 205, null, 1), new short[] { 3, 5 });
            Check("写 C205 给 2 个 short 能发出报文", wOkHolder.LastRequest != null, "未发出报文");

            // 解析：返回 4 字节时要拿到 2 个 short，不能只按请求点数截断
            byte[] resp = { 0, 0, 0, 0, 0, 7, 1, 0x03, 4, 0x00, 0x05, 0x00, 0x03 };
            var parsed = h3u.ParseReadWordResponse(resp, 1);
            Check("解析 C205 返回 2 个寄存器（不被截断）",
                parsed.IsSuccess && parsed.Data != null && parsed.Data.Length == 2,
                parsed.ErrorMsg ?? (parsed.Data == null ? "null" : parsed.Data.Length.ToString()));
            Check("解析出的 32 位值 = 0x0005_0003",
                parsed.IsSuccess && parsed.Data[0] == 5 && parsed.Data[1] == 3, "");

            // D 区不受影响
            byte[] dRead = h3u.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 4));
            Check("D100 读 4 点仍是 4 个寄存器", dRead[3] == 0x00 && dRead[4] == 0x04, BitConverter.ToString(dRead));
        }

        /// <summary>
        /// Modbus 单帧数量上限（H3U 手册 9.4.2）：读线圈 2000、读寄存器 125、写线圈 1968、写寄存器 123。
        /// </summary>
        private static void TestInovanceQuantityLimits()
        {
            var h3u = new InovanceModbusTcpClientProtocol();

            Check("读寄存器上限 125", InovanceModbusLimits.MaxReadRegisters == 125, "");
            Check("写寄存器上限 123", InovanceModbusLimits.MaxWriteRegisters == 123, "");
            Check("读线圈上限 2000", InovanceModbusLimits.MaxReadCoils == 2000, "");
            Check("写线圈上限 1968", InovanceModbusLimits.MaxWriteCoils == 1968, "");

            // 读寄存器边界
            Check("读 125 个寄存器放行",
                !Throws(() => h3u.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 125))), "");
            Check("读 126 个寄存器被拒",
                Throws(() => h3u.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 126))), "");

            // 读线圈边界
            Check("读 2000 个线圈放行",
                !Throws(() => h3u.BuildReadData(PlcAddress.Bit(MemoryArea.M, 0, null, 2000))), "");
            Check("读 2001 个线圈被拒",
                Throws(() => h3u.BuildReadData(PlcAddress.Bit(MemoryArea.M, 0, null, 2001))), "");

            // 写寄存器边界（写上限 123，比读少 2）
            Check("写 123 个寄存器放行",
                !Throws(() => h3u.BuildWriteData(PlcAddress.Word(MemoryArea.D, 0, null, 123), new byte[246])), "");
            Check("写 124 个寄存器被拒",
                Throws(() => h3u.BuildWriteData(PlcAddress.Word(MemoryArea.D, 0, null, 124), new byte[248])), "");

            // 端到端：超限时不发报文，错误信息能看懂
            var holder = new CaptureCommunication();
            var client = new CommunicationPlcClient(holder, new InovanceModbusTcpClientProtocol());
            var res = client.ReadWordArray(PlcAddress.Word(MemoryArea.D, 0, null, 200));
            Check("超限时不发报文", !res.IsSuccess && holder.LastRequest == null, "");
            Check("错误信息含上限与请求数",
                res.ErrorMsg != null && res.ErrorMsg.Contains("125") && res.ErrorMsg.Contains("200"),
                res.ErrorMsg ?? "");
        }

        /// <summary>执行 action，抛出 ArgumentOutOfRangeException 时返回 true。</summary>
        private static bool Throws(Action action)
        {
            try
            {
                action();
                return false;
            }
            catch (ArgumentOutOfRangeException)
            {
                return true;
            }
        }

        /// <summary>
        /// 服务端端到端：客户端组包 → 服务端解析 → 服务端响应 → 客户端解析。
        /// 顺带验证「帧长由协议决定」这条（三菱 6 种 + 汇川 2 种各自的帧长都要等于实际请求长度）。
        /// </summary>
        private static void TestServerEndToEnd()
        {
            // ---- 三菱 6 种 ----
            TestMelsecServerRoundTrip("3E Binary",
                new MelsecMc3EBinaryServerProtocol(), new MelsecMc3EBinaryClientProtocol());
            TestMelsecServerRoundTrip("3E ASCII",
                new MelsecMc3EAsciiServerProtocol(), new MelsecMc3EAsciiClientProtocol());
            TestMelsecServerRoundTrip("4E Binary",
                new MelsecMc4EBinaryServerProtocol(), new MelsecMc4EBinaryClientProtocol());
            TestMelsecServerRoundTrip("4E ASCII",
                new MelsecMc4EAsciiServerProtocol(), new MelsecMc4EAsciiClientProtocol());
            TestMelsecServerRoundTrip("1E Binary",
                new MelsecMc1EBinaryServerProtocol(), new MelsecMc1EBinaryClientProtocol());
            TestMelsecServerRoundTrip("1E ASCII",
                new MelsecMc1EAsciiServerProtocol(), new MelsecMc1EAsciiClientProtocol());

            // ---- 汇川 2 种 ----
            TestInovanceServerRoundTrip("Modbus TCP",
                new InovanceModbusTcpServerProtocol(), new InovanceModbusTcpClientProtocol());
            TestInovanceServerRoundTrip("Modbus RTU",
                new InovanceModbusRtuServerProtocol(), new InovanceModbusRtuClientProtocol());
            TestModbusExceptionResponse();
            TestServerDeviceCoverage();
            TestOmronFins();
            TestOmronServerRoundTrip();
            TestClientsDoNotThrowNotImplemented();
            TestOmronHandshakeAbstraction();
        }

        /// <summary>
        /// 客户端 8 个读写方法不得抛 NotImplementedException。
        /// 曾经 OmronPlcClient 是独立实现、8 个方法全是空壳，界面一读就报"未实现该方法或操作"。
        /// </summary>
        private static void TestClientsDoNotThrowNotImplemented()
        {
            CheckClientMethodsImplemented("欧姆龙 FINS",
                () => new OmronPlcClient(new CaptureCommunication(), new OmronFinsTcpClientProtocol()));
            CheckClientMethodsImplemented("西门子 S7",
                () => new CommunicationPlcClient(new CaptureCommunication(), new SiemensS71200ClientProtocol()));
            CheckClientMethodsImplemented("汇川 Modbus TCP",
                () => new CommunicationPlcClient(new CaptureCommunication(), new InovanceModbusTcpClientProtocol()));
            CheckClientMethodsImplemented("三菱 3E Binary",
                () => new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol()));
        }

        /// <summary>
        /// FINS 握手能力通过接口暴露：客户端只认 <see cref="IOmronFinsClientProtocol"/>，
        /// 不再 as 具体协议类，因此换 FINS 变体不需要改 OmronPlcClient。
        /// </summary>
        private static void TestOmronHandshakeAbstraction()
        {
            Check("OmronFinsTcpClientProtocol 实现 IOmronFinsClientProtocol",
                new OmronFinsTcpClientProtocol() is IOmronFinsClientProtocol, "");

            var fins = new OmronFinsTcpClientProtocol();
            IOmronFinsClientProtocol handshake = fins as IOmronFinsClientProtocol;
            Check("握手前 IsHandshaked = false", handshake != null && !handshake.IsHandshaked, "");
            Check("握手请求为 20 字节", handshake != null && handshake.BuildHandshakeFrame().Length == 20,
                handshake == null ? "<null>" : handshake.BuildHandshakeFrame().Length.ToString());

            // 非 FINS 协议不应该被当成握手实现（否则会误发 20 字节握手帧）
            Check("三菱 3E 二进制不实现 FINS 握手接口",
                !(new MelsecMc3EBinaryClientProtocol() is IOmronFinsClientProtocol), "");
            Check("汇川 Modbus TCP 不实现 FINS 握手接口",
                !(new InovanceModbusTcpClientProtocol() is IOmronFinsClientProtocol), "");

            // 传错协议时构造函数应当立刻拒绝，而不是等到 Connect 才表现为「连上了但读不到」
            Exception wrongProtocol = null;
            try
            {
                new OmronPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            }
            catch (ArgumentException ex)
            {
                wrongProtocol = ex;
            }
            Check("OmronPlcClient 传入非 FINS 协议 → 构造即抛 ArgumentException",
                wrongProtocol != null, wrongProtocol == null ? "<未抛异常>" : wrongProtocol.Message);
        }

        private static void CheckClientMethodsImplemented(string name, Func<IPlcClient> factory)
        {
            string error = null;
            try
            {
                IPlcClient client = factory();
                client.ReadBit(PlcAddress.Bit(MemoryArea.D, 0));
                client.ReadBitArray(PlcAddress.Bit(MemoryArea.D, 0, null, 2));
                client.WriteBit(PlcAddress.Bit(MemoryArea.D, 0), true);
                client.WriteBitArray(PlcAddress.Bit(MemoryArea.D, 0, null, 2), new[] { true, false });
                client.ReadWord(PlcAddress.Word(MemoryArea.D, 0));
                client.ReadWordArray(PlcAddress.Word(MemoryArea.D, 0, null, 2));
                client.WriteWord(PlcAddress.Word(MemoryArea.D, 0), 1);
                client.WriteWordArray(PlcAddress.Word(MemoryArea.D, 0, null, 2), new short[] { 1, 2 });
            }
            catch (NotImplementedException)
            {
                error = "抛出 NotImplementedException";
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
            }

            Check($"{name} 客户端 8 个读写均已实现（不抛未实现异常）", error == null, error ?? "");
        }

        /// <summary>
        /// 欧姆龙服务端端到端：握手 → 读写 → 错误码。
        /// </summary>
        private static void TestOmronServerRoundTrip()
        {
            var comm = new LoopbackServerCommunication();
            var server = new OmronFinsServer(comm, new OmronFinsTcpServerProtocol());
            server.OpenServer();
            var client = new OmronFinsTcpClientProtocol();

            // ---- 握手 ----
            comm.Feed(client.BuildHandshakeFrame());
            Check("FINS 服务端握手响应 24 字节",
                comm.LastResponse != null && comm.LastResponse.Length == 24,
                comm.LastResponse == null ? "无响应" : comm.LastResponse.Length.ToString());

            byte sa1, da1;
            string hsError;
            bool hsOk = client.TryParseHandshakeResponse(comm.LastResponse, out sa1, out da1, out hsError);
            Check("FINS 握手往返：PLC 节点 = 1", hsOk && da1 == 1, hsError ?? "");

            // ---- 读字 ----
            server.WriteWordArray(PlcAddress.Word(MemoryArea.D, 10, null, 2), new short[] { 111, 222 });
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.D, 10, null, 2))));
            Result<short[]> words = client.ParseReadWordResponse(comm.LastResponse, 2);
            Check("FINS 服务端读 D10/D11 = 111/222",
                words.IsSuccess && words.Data[0] == 111 && words.Data[1] == 222, words.ErrorMsg ?? "");

            // ---- 写字并读回 ----
            comm.Feed(client.BuildCompletePack(
                client.BuildWriteData(PlcAddress.Word(MemoryArea.D, 20, null, 1),
                    client.GetWriteWordData(new short[] { 1234 }))));
            Result<bool> writeResult = client.ParseWriteResponse(comm.LastResponse);
            Check("FINS 服务端写 D20 成功", writeResult.IsSuccess, writeResult.ErrorMsg ?? "");

            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.D, 20, null, 1))));
            Result<short[]> wrote = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("FINS 写后读回 D20 = 1234", wrote.IsSuccess && wrote.Data[0] == 1234, wrote.ErrorMsg ?? "");

            // ---- 位（CIO 100.05） ----
            server.WriteBitArray(PlcAddress.Bit(MemoryArea.CIO, 100 * 16 + 5, null, 1), new[] { true });
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Bit(MemoryArea.CIO, 100 * 16 + 5, null, 1))));
            Result<bool[]> bits = client.ParseReadBitResponse(comm.LastResponse, 1);
            Check("FINS 读 CIO 100.05 = ON", bits.IsSuccess && bits.Data[0], bits.ErrorMsg ?? "");

            foreach (var area in OmronFinsDeviceCatalog.All.Where(item => item.SupportsBit))
            {
                var address = PlcAddress.Bit(area.Area, 15, area.Area == MemoryArea.EM ? (int?)0x16 : null, 3);
                var values = new[] { true, false, true };
                comm.Feed(client.BuildCompletePack(client.BuildWriteData(address, client.GetWriteBitData(values))));
                var write = client.ParseWriteResponse(comm.LastResponse);
                Check("FINS 按位写入每点一字节 " + area.Area,
                    write.IsSuccess && server.ReadBitArray(address).Data.SequenceEqual(values), write.ErrorMsg ?? "");
            }

            var target = PlcAddress.Word(MemoryArea.D, 20);
            byte[] command = client.BuildWriteData(target, client.GetWriteWordData(new short[] { 5678 }));
            foreach (byte[] invalid in new[] { command.Take(command.Length - 1).ToArray(), command.Concat(new byte[] { 0 }).ToArray() })
            {
                comm.Feed(client.BuildCompletePack(invalid));
                var rejected = client.ParseWriteResponse(comm.LastResponse);
                Check("FINS 写载荷长度不符时不改变原值：" + (invalid.Length - 8) + " 字节",
                    rejected.EndCode == 0x1104 && server.ReadWord(target).Data == 1234, rejected.ErrorMsg ?? "");
            }

            // ---- EM 按 bank 隔离 ----
            server.WriteWord(PlcAddress.Word(MemoryArea.EM, 5, 3, 1), 777);
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.EM, 5, 3, 1))));
            Result<short[]> em = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("FINS 读 E3_00005 = 777", em.IsSuccess && em.Data[0] == 777, em.ErrorMsg ?? "");

            // ---- CNT 的 0x8000 偏移不能与 TIM 串味 ----
            server.WriteWord(PlcAddress.Word(MemoryArea.CN, 10, null, 1), 999);
            server.WriteWord(PlcAddress.Word(MemoryArea.TN, 10, null, 1), 55);
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.CN, 10, null, 1))));
            Result<short[]> cnt = client.ParseReadWordResponse(comm.LastResponse, 1);
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.TN, 10, null, 1))));
            Result<short[]> tim = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("FINS 读写 C0010 = 999", cnt.IsSuccess && cnt.Data[0] == 999, cnt.ErrorMsg ?? "");
            Check("FINS 读写 T0010 = 55（未与 CNT 串味）", tim.IsSuccess && tim.Data[0] == 55, tim.ErrorMsg ?? "");

            // ---- 地址越界 → 结束码 0x1103 ----
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.W, 600, null, 1))));
            Result<short[]> overflow = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("FINS 地址越界 → 结束码 0x1103",
                !overflow.IsSuccess && overflow.EndCode == 0x1103,
                $"{overflow.EndCode:X4}/{overflow.ErrorMsg}");

            // ---- 不认识的区码 → 结束码 0x1101 ----
            byte[] badArea = client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 1)));
            badArea[28] = 0xFE;   // 16 外层 + 10 帧头 + 2 指令码 = 区码位置
            comm.Feed(badArea);
            Result<short[]> badAreaResult = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("FINS 未知区码 → 结束码 0x1101",
                !badAreaResult.IsSuccess && badAreaResult.EndCode == 0x1101,
                $"{badAreaResult.EndCode:X4}/{badAreaResult.ErrorMsg}");
        }

        /// <summary>
        /// 欧姆龙 FINS：区码表、地址换算、组包与解析。
        /// 官方示例（W342 手册）：读 D00010 起 10 字 = 01 01 82 00 0A 00 00 0A。
        /// </summary>
        private static void TestOmronFins()
        {
            var fins = new OmronFinsTcpClientProtocol();

            // ---- 区码表 ----
            CheckOmronArea(MemoryArea.D, 0x02, 0x82, 32767, "DM");
            CheckOmronArea(MemoryArea.CIO, 0x30, 0xB0, 6143, "CIO");
            CheckOmronArea(MemoryArea.W, 0x31, 0xB1, 511, "WR");
            CheckOmronArea(MemoryArea.HR, 0x32, 0xB2, 511, "HR");
            CheckOmronArea(MemoryArea.AR, 0x33, 0xB3, 959, "AR");
            Check("TIM 完成标志区码 09 / 编号上限 4095",
                OmronFinsDeviceCatalog.Get(MemoryArea.TC).BitCode == 0x09
                && OmronFinsDeviceCatalog.Get(MemoryArea.TC).MaxBitIndex == 4095, "");
            Check("TIM 当前值区码 89 / 编号上限 4095",
                OmronFinsDeviceCatalog.Get(MemoryArea.TN).WordCode == 0x89
                && OmronFinsDeviceCatalog.Get(MemoryArea.TN).MaxWordIndex == 4095, "");
            Check("CNT 与 TIM 共用区码（靠地址偏移区分）",
                OmronFinsDeviceCatalog.Get(MemoryArea.CN).WordCode == 0x89
                && OmronFinsDeviceCatalog.GetAddressOffset(MemoryArea.CN) == 0x8000
                && OmronFinsDeviceCatalog.GetAddressOffset(MemoryArea.TN) == 0, "");

            // ---- EM 按 bank 算区码 ----
            Check("EM bank 0 字码 A0 / 位码 20",
                OmronFinsDeviceCatalog.GetEmWordCode(0) == 0xA0
                && OmronFinsDeviceCatalog.GetEmBitCode(0) == 0x20, "");
            Check("EM bank 0x16 字码 66 / 位码 E6",
                OmronFinsDeviceCatalog.GetEmWordCode(0x16) == 0x66
                && OmronFinsDeviceCatalog.GetEmBitCode(0x16) == 0xE6, "");

            // ---- 组包：官方示例 读 D00010 起 10 字 ----
            byte[] readCmd = fins.BuildReadData(PlcAddress.Word(MemoryArea.D, 10, null, 10));
            Check("读 D00010×10 命令 = 01 01 82 00 0A 00 00 0A",
                BitConverter.ToString(readCmd) == "01-01-82-00-0A-00-00-0A", BitConverter.ToString(readCmd));

            // 完整帧：16 字节外层 + 10 字节帧头 + 8 字节命令
            byte[] frame = fins.BuildCompletePack(readCmd);
            Check("完整帧 = 34 字节", frame.Length == 34, frame.Length.ToString());
            Check("外层定界符 FINS + 长度 00 00 00 1A",
                frame[0] == 'F' && frame[1] == 'I' && frame[2] == 'N' && frame[3] == 'S'
                && frame[4] == 0 && frame[5] == 0 && frame[6] == 0 && frame[7] == 0x1A,
                BitConverter.ToString(frame, 0, 8));
            Check("外层命令字 = 00 00 00 02",
                frame[8] == 0 && frame[9] == 0 && frame[10] == 0 && frame[11] == 2, "");
            Check("FINS 帧头 ICF=80 GCT=02",
                frame[16] == 0x80 && frame[18] == 0x02, BitConverter.ToString(frame, 16, 10));

            // ---- 位地址：D100.05 → 字 100(0x0064) + 位 5 ----
            byte[] bitCmd = fins.BuildReadData(PlcAddress.Bit(MemoryArea.D, 100 * 16 + 5, null, 1));
            Check("读 D100.05 = 01 01 02 00 64 05 00 01",
                BitConverter.ToString(bitCmd) == "01-01-02-00-64-05-00-01", BitConverter.ToString(bitCmd));

            // ---- 计数器偏移 ----
            byte[] timCmd = fins.BuildReadData(PlcAddress.Word(MemoryArea.TN, 10, null, 1));
            Check("读 T0010 当前值 = 01 01 89 00 0A 00 00 01",
                BitConverter.ToString(timCmd) == "01-01-89-00-0A-00-00-01", BitConverter.ToString(timCmd));
            byte[] cntCmd = fins.BuildReadData(PlcAddress.Word(MemoryArea.CN, 10, null, 1));
            Check("读 C0010 当前值含 0x8000 偏移 = 01 01 89 80 0A 00 00 01",
                BitConverter.ToString(cntCmd) == "01-01-89-80-0A-00-00-01", BitConverter.ToString(cntCmd));

            // ---- EM bank ----
            byte[] emCmd = fins.BuildReadData(PlcAddress.Word(MemoryArea.EM, 10, 3, 1));
            Check("读 E3_00010 = 01 01 A3 00 0A 00 00 01",
                BitConverter.ToString(emCmd) == "01-01-A3-00-0A-00-00-01", BitConverter.ToString(emCmd));

            // ---- 写命令：01 02 + 区码 + 地址 + 数量 + 数据 ----
            byte[] writeData = fins.GetWriteWordData(new short[] { 0x1234 });
            byte[] writeCmd = fins.BuildWriteData(PlcAddress.Word(MemoryArea.D, 100, null, 1), writeData);
            Check("写 D100=0x1234 = 01 02 82 00 64 00 00 01 34 12",
                BitConverter.ToString(writeCmd) == "01-02-82-00-64-00-00-01-34-12", BitConverter.ToString(writeCmd));

            byte[] bitWriteData = fins.GetWriteBitData(new[] { true });
            byte[] bitWriteCmd = fins.BuildWriteData(PlcAddress.Bit(MemoryArea.D, 100 * 16 + 5), bitWriteData);
            Check("写 D100.05=ON = 01 02 02 00 64 05 00 01 01",
                BitConverter.ToString(bitWriteCmd) == "01-02-02-00-64-05-00-01-01", BitConverter.ToString(bitWriteCmd));

            // ---- 解析：正常响应 ----
            byte[] okResp = BuildFinsResponse(new byte[] { 0x00, 0x00 }, new byte[] { 0x34, 0x12, 0x78, 0x56 });
            Result<short[]> words = fins.ParseReadWordResponse(okResp, 2);
            Check("解析 2 个字 = 0x1234 / 0x5678",
                words.IsSuccess && words.Data[0] == 0x1234 && words.Data[1] == 0x5678, words.ErrorMsg ?? "");

            byte[] bitResp = BuildFinsResponse(new byte[] { 0x00, 0x00 }, new byte[] { 0x01, 0x00, 0x01 });
            Result<bool[]> bits = fins.ParseReadBitResponse(bitResp, 3);
            Check("解析 3 个位 = ON/OFF/ON",
                bits.IsSuccess && bits.Data[0] && !bits.Data[1] && bits.Data[2], bits.ErrorMsg ?? "");

            // ---- 解析：内层结束码非 0 必须算失败（HslCommunication 在这里是静默的）----
            byte[] endCodeResp = BuildFinsResponse(new byte[] { 0x11, 0x01 }, new byte[0]);
            Result<short[]> endCodeFail = fins.ParseReadWordResponse(endCodeResp, 1);
            Check("内层结束码 0x1101 → 失败且标记 DeviceEndCode",
                !endCodeFail.IsSuccess && endCodeFail.Kind == ErrorKind.DeviceEndCode
                && endCodeFail.EndCode == 0x1101,
                $"{endCodeFail.Kind}/{endCodeFail.ErrorMsg}");

            // ---- 解析：外层错误码非 0 ----
            byte[] outerErrResp = BuildFinsResponse(new byte[] { 0x00, 0x00 }, new byte[0]);
            outerErrResp[12] = 0; outerErrResp[13] = 0; outerErrResp[14] = 0; outerErrResp[15] = 20;
            Result<short[]> outerFail = fins.ParseReadWordResponse(outerErrResp, 1);
            Check("外层错误码 20 → 失败并提示超连接上限",
                !outerFail.IsSuccess && outerFail.ErrorMsg != null && outerFail.ErrorMsg.Contains("超过连接上限"),
                outerFail.ErrorMsg ?? "");

            // ---- 帧长推断 ----
            Check("响应帧长 = 34（外层长度字段 0x1A）",
                fins.GetResponseFrameLength(null, okResp, okResp.Length) == 34,
                fins.GetResponseFrameLength(null, okResp, okResp.Length).ToString());
            Check("头部不足 8 字节时返回 0（继续收头）",
                fins.GetResponseFrameLength(null, new byte[5], 5) == 0, "");

            // ---- 握手 ----
            byte[] hsFrame = fins.BuildHandshakeFrame();
            Check("握手帧 20 字节，长度字段 0x0C、命令字 0",
                hsFrame.Length == 20 && hsFrame[7] == 0x0C
                && hsFrame[8] == 0 && hsFrame[11] == 0,
                BitConverter.ToString(hsFrame));

            byte[] hsResp = new byte[24];
            Encoding.ASCII.GetBytes("FINS").CopyTo(hsResp, 0);
            hsResp[7] = 0x10;
            hsResp[19] = 20;   // 本机节点
            hsResp[23] = 10;   // PLC 节点
            var hsProtocol = new OmronFinsTcpClientProtocol();
            byte sa1, da1;
            string hsError;
            bool hsOk = hsProtocol.TryParseHandshakeResponse(hsResp, out sa1, out da1, out hsError);
            Check("握手解析 SA1=20 / DA1=10",
                hsOk && sa1 == 20 && da1 == 10 && hsProtocol.IsHandshaked, hsError ?? "");

            hsResp[15] = 22;
            bool hsFail = new OmronFinsTcpClientProtocol()
                .TryParseHandshakeResponse(hsResp, out sa1, out da1, out hsError);
            Check("握手错误码 22 → 失败且提示受保护节点",
                !hsFail && hsError != null && hsError.Contains("受保护"), hsError ?? "");
        }

        /// <summary>按 FINS/TCP 结构拼一个响应：外层16 + 帧头10 + 指令码2 + 结束码2 + 数据。</summary>
        private static byte[] BuildFinsResponse(byte[] endCode, byte[] payload)
        {
            int total = 16 + 10 + 2 + 2 + payload.Length;
            byte[] resp = new byte[total];
            Encoding.ASCII.GetBytes("FINS").CopyTo(resp, 0);
            int length = total - 8;
            resp[4] = (byte)(length >> 24);
            resp[5] = (byte)(length >> 16);
            resp[6] = (byte)(length >> 8);
            resp[7] = (byte)length;
            resp[11] = 0x02;              // 命令字 = 0x00000002
            // [12..15] 外层错误码 = 0
            resp[16] = 0x80;              // ICF
            resp[18] = 0x02;              // GCT
            resp[20] = 10;                // DA1 回显
            resp[23] = 20;                // SA1 回显
            resp[26] = 0x01;              // 指令代码 01 01
            resp[27] = 0x01;
            resp[28] = endCode[0];
            resp[29] = endCode[1];
            Array.Copy(payload, 0, resp, 30, payload.Length);
            return resp;
        }

        private static void CheckOmronArea(MemoryArea area, byte bitCode, byte wordCode, int maxWord, string name)
        {
            OmronFinsDeviceSpec spec = OmronFinsDeviceCatalog.Get(area);
            Check($"欧姆龙 {name} 位码/字码/上限",
                spec.BitCode == bitCode && spec.WordCode == wordCode
                && spec.MaxWordIndex == maxWord
                && spec.MaxBitIndex == maxWord * 16 + 15,
                $"bit=0x{spec.BitCode:X2} word=0x{spec.WordCode:X2} maxWord={spec.MaxWordIndex} maxBit={spec.MaxBitIndex}");
        }

        /// <summary>
        /// 服务端软元件覆盖面：不再只认 D/M/X/Y，而是跟着软元件表走。
        /// </summary>
        private static void TestServerDeviceCoverage()
        {
            var comm = new LoopbackServerCommunication();
            var server = new MelsecPlcServer(comm, new MelsecMc3EBinaryServerProtocol());
            server.OpenServer();
            var client = new MelsecMc3EBinaryClientProtocol();

            // SM 特殊继电器（位，原来不支持）
            comm.Feed(client.BuildCompletePack(
                client.BuildWriteData(PlcAddress.Bit(MemoryArea.SM, 100), new byte[] { 0x10 })));
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Bit(MemoryArea.SM, 100, null, 1))));
            Result<bool[]> sm = client.ParseReadBitResponse(comm.LastResponse, 1);
            Check("3E 服务端支持 SM 位读写", sm.IsSuccess && sm.Data[0], sm.ErrorMsg ?? "");

            // ZR 连号文件寄存器（字，原来不支持）
            comm.Feed(client.BuildCompletePack(
                client.BuildWriteData(PlcAddress.Word(MemoryArea.ZR, 0x100, null, 1),
                    client.GetWriteWordData(new short[] { 1234 }))));
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Word(MemoryArea.ZR, 0x100, null, 1))));
            Result<short[]> zr = client.ParseReadWordResponse(comm.LastResponse, 1);
            Check("3E 服务端支持 ZR 字读写", zr.IsSuccess && zr.Data[0] == 1234,
                (zr.ErrorMsg ?? "") + " | got=" + (zr.IsSuccess && zr.Data != null && zr.Data.Length > 0 ? zr.Data[0].ToString() : "n/a"));

            // 位表与字表按区域隔离：M 区写位不影响 D 区
            comm.Feed(client.BuildCompletePack(
                client.BuildWriteData(PlcAddress.Bit(MemoryArea.M, 0), new byte[] { 0x10 })));
            comm.Feed(client.BuildCompletePack(
                client.BuildReadData(PlcAddress.Bit(MemoryArea.Y, 0, null, 1))));
            Result<bool[]> y = client.ParseReadBitResponse(comm.LastResponse, 1);
            Check("3E 服务端不同位区域互不影响（M 写 1 不影响 Y0）", y.IsSuccess && !y.Data[0],
                y.ErrorMsg ?? "");

            // 1E 的 TC（本轮新增的软元件）在服务端也能用
            var comm1E = new LoopbackServerCommunication();
            var server1E = new MelsecPlcServer(comm1E, new MelsecMc1EBinaryServerProtocol());
            server1E.OpenServer();
            var client1E = new MelsecMc1EBinaryClientProtocol();

            comm1E.Feed(client1E.BuildCompletePack(
                client1E.BuildWriteData(PlcAddress.Bit(MemoryArea.TC, 5), new byte[] { 0x10 })));
            comm1E.Feed(client1E.BuildCompletePack(
                client1E.BuildReadData(PlcAddress.Bit(MemoryArea.TC, 5, null, 1))));
            Result<bool[]> tc = client1E.ParseReadBitResponse(comm1E.LastResponse, 1);
            Check("1E 服务端支持 TC 位读写（新增软元件）", tc.IsSuccess && tc.Data[0], tc.ErrorMsg ?? "");
        }

        /// <summary>三菱服务端往返：预置数据 → 客户端读 → 比对。</summary>
        private static void TestMelsecServerRoundTrip(string name, IServerProtocol serverProtocol, IPlcClientProtocol clientProtocol)
        {
            var comm = new LoopbackServerCommunication();
            var server = new MelsecPlcServer(comm, serverProtocol);
            server.OpenServer();

            server.WriteWordArray(PlcAddress.Word(MemoryArea.D, 0, null, 2), new short[] { 111, 222 });
            server.WriteBitArray(PlcAddress.Bit(MemoryArea.M, 10, null, 3), new bool[] { true, false, true });

            byte[] readReq = clientProtocol.BuildCompletePack(
                clientProtocol.BuildReadData(PlcAddress.Word(MemoryArea.D, 0, null, 2)));
            int frameLen = comm.FrameLengthResolver == null ? -2 : comm.FrameLengthResolver(readReq, readReq.Length);
            Check($"{name} 服务端帧长判定 = 请求长度", frameLen == readReq.Length, $"{frameLen} vs {readReq.Length}");

            comm.Feed(readReq);
            Result<short[]> words = clientProtocol.ParseReadWordResponse(comm.LastResponse, 2);
            Check($"{name} 读字往返", words.IsSuccess && words.Data[0] == 111 && words.Data[1] == 222,
                words.ErrorMsg ?? "");

            byte[] bitReq = clientProtocol.BuildCompletePack(
                clientProtocol.BuildReadData(PlcAddress.Bit(MemoryArea.M, 10, null, 3)));
            comm.Feed(bitReq);
            Result<bool[]> bits = clientProtocol.ParseReadBitResponse(comm.LastResponse, 3);
            Check($"{name} 读位往返", bits.IsSuccess && bits.Data[0] && !bits.Data[1] && bits.Data[2],
                (bits.ErrorMsg ?? "") + " | resp=" + (comm.LastResponse == null ? "null" : Encoding.ASCII.GetString(comm.LastResponse)));
        }

        /// <summary>汇川服务端往返：客户端写 → 服务端存 → 客户端读回。</summary>
        private static void TestInovanceServerRoundTrip(string name, IModbusServerProtocol serverProtocol, IPlcClientProtocol clientProtocol)
        {
            var comm = new LoopbackServerCommunication();
            var server = new InovancePlcServer(comm, serverProtocol);
            server.OpenServer();

            byte[] writeReq = clientProtocol.BuildCompletePack(
                clientProtocol.BuildWriteData(PlcAddress.Word(MemoryArea.D, 100, null, 1), new byte[] { 0x00, 0x07 }));
            int frameLen = comm.FrameLengthResolver == null ? -2 : comm.FrameLengthResolver(writeReq, writeReq.Length);
            Check($"{name} 服务端帧长判定 = 请求长度", frameLen == writeReq.Length, $"{frameLen} vs {writeReq.Length}");

            comm.Feed(writeReq);
            Check($"{name} 写响应非空", comm.LastResponse != null, "");

            byte[] readReq = clientProtocol.BuildCompletePack(
                clientProtocol.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 1)));
            comm.Feed(readReq);
            Result<short[]> words = clientProtocol.ParseReadWordResponse(comm.LastResponse, 1);
            Check($"{name} 读写往返 D100 = 7", words.IsSuccess && words.Data[0] == 7, words.ErrorMsg ?? "");

            // 位：写 M10 = true，再读回
            byte[] bitWrite = clientProtocol.BuildCompletePack(
                clientProtocol.BuildWriteData(PlcAddress.Bit(MemoryArea.M, 10, null, 1), new byte[] { 0x01 }));
            comm.Feed(bitWrite);
            byte[] bitRead = clientProtocol.BuildCompletePack(
                clientProtocol.BuildReadData(PlcAddress.Bit(MemoryArea.M, 10, null, 1)));
            comm.Feed(bitRead);
            Result<bool[]> bits = clientProtocol.ParseReadBitResponse(comm.LastResponse, 1);
            Check($"{name} 位读写往返 M10 = true", bits.IsSuccess && bits.Data[0], bits.ErrorMsg ?? "");
        }

        /// <summary>不认识的 Modbus 功能码要回「非法功能」异常码 0x01。</summary>
        private static void TestModbusExceptionResponse()
        {
            var comm = new LoopbackServerCommunication();
            var server = new InovancePlcServer(comm, new InovanceModbusTcpServerProtocol());
            server.OpenServer();

            // MBAP + 功能码 0x07（本项目不支持）
            byte[] bad = { 0, 1, 0, 0, 0, 6, 1, 0x07, 0x00, 0x00, 0x00, 0x01 };
            comm.Feed(bad);

            Check("Modbus 非法功能码 → 异常响应 0x87/0x01",
                comm.LastResponse != null && comm.LastResponse.Length >= 9
                && comm.LastResponse[7] == 0x87 && comm.LastResponse[8] == 0x01,
                comm.LastResponse == null ? "无响应" : BitConverter.ToString(comm.LastResponse));
        }

        /// <summary>
        /// 回环服务端通讯：不做真实网络收发，Feed 进来的字节直接投递给服务端，
        /// SendToClient 的响应留在 LastResponse 供客户端解析。
        /// </summary>
        private sealed class LoopbackServerCommunication : IServerCommunication
        {
            public ServerFrameLengthResolver FrameLengthResolver { get; set; }
            public bool IsRunning { get; private set; }
            public int ClientCount { get { return IsRunning ? 1 : 0; } }
            public byte[] LastResponse { get; private set; }

            public event Action<byte[], IClientSession> DataReceived;

            public void Start() { IsRunning = true; }
            public void Stop() { IsRunning = false; }

            public void SendToClient(byte[] data, IClientSession client) { LastResponse = data; }

            public void Feed(byte[] request)
            {
                LastResponse = null;
                if (DataReceived != null)
                {
                    DataReceived(request, null);
                }
            }
        }

        /// <summary>
        /// 32 位数据的四种排列方式（ABCD / BADC / CDAB / DCBA），以及汇川、欧姆龙的 32 位读写。
        /// </summary>
        private static void TestDataFormat()
        {
            // 1. 布局：值 0x12345678 在四种格式下两个寄存器里各是什么
            CheckDataFormatLayout(DataFormat.ABCD, 0x1234, 0x5678);
            CheckDataFormatLayout(DataFormat.BADC, 0x3412, 0x7856);
            CheckDataFormatLayout(DataFormat.CDAB, 0x5678, 0x1234);
            CheckDataFormatLayout(DataFormat.DCBA, 0x7856, 0x3412);

            // 2. 浮点与负数在每种格式下都能往返
            DataFormat[] all = { DataFormat.ABCD, DataFormat.BADC, DataFormat.CDAB, DataFormat.DCBA };
            foreach (DataFormat format in all)
            {
                short[] f = DataFormatConverter.FromFloat(3.14159f, format);
                float fBack = DataFormatConverter.ToFloat(f, 0, format);
                Check($"{format} 浮点往返", Math.Abs(fBack - 3.14159f) < 0.000001f, fBack.ToString());

                short[] neg = DataFormatConverter.FromInt32(-123456, format);
                int negBack = DataFormatConverter.ToInt32(neg, 0, format);
                Check($"{format} 负数往返", negBack == -123456, negBack.ToString());
            }

            // 3. 默认格式：汇川与欧姆龙都是低字在前（CDAB）；三菱不参与配置
            Check("汇川 TCP 默认 CDAB", new InovanceModbusTcpClientProtocol().DataFormat == DataFormat.CDAB, "");
            Check("汇川 RTU 默认 CDAB", new InovanceModbusRtuClientProtocol().DataFormat == DataFormat.CDAB, "");
            Check("欧姆龙 FINS 默认 CDAB", new OmronFinsTcpClientProtocol().DataFormat == DataFormat.CDAB, "");
            Check("三菱 3E 不提供 DataFormat 配置",
                !(new MelsecMc3EBinaryClientProtocol() is IDataFormatConfigurable), "");

            // Builder 也能一路带到客户端
            IPlcClient built = new PlcClientBuilder()
                .UseTcp("127.0.0.1", 502)
                .UseInovanceModbusTcp(DataFormat.BADC)
                .Build();
            Check("Builder 可指定 BADC",
                ((IDataFormatConfigurable)built.Protocol).DataFormat == DataFormat.BADC,
                ((IDataFormatConfigurable)built.Protocol).DataFormat.ToString());

            // 4. 汇川 32 位计数器 C205：写 32 位 → 读回 2 个寄存器 → 按 CDAB 解码
            var comm = new LoopbackServerCommunication();
            var server = new InovancePlcServer(comm, new InovanceModbusTcpServerProtocol());
            server.OpenServer();

            var h3u = new InovanceModbusTcpClientProtocol();
            const int value = 0x12345678;
            short[] words = h3u.FromInt32(value);
            comm.Feed(h3u.BuildCompletePack(h3u.BuildWriteData(
                PlcAddress.Word(MemoryArea.CN, 205, null, 1), h3u.GetWriteWordData(words))));

            comm.Feed(h3u.BuildCompletePack(
                h3u.BuildReadData(PlcAddress.Word(MemoryArea.CN, 205, null, 1))));
            Result<short[]> read = h3u.ParseReadWordResponse(comm.LastResponse, 1);
            Check("汇川 C205 读回 2 个寄存器",
                read.IsSuccess && read.Data != null && read.Data.Length == 2, read.ErrorMsg ?? "");
            Check("汇川 C205 32 位往返 = 0x12345678",
                read.IsSuccess && h3u.ToInt32(read.Data, 0) == value,
                read.IsSuccess ? h3u.ToInt32(read.Data, 0).ToString("X8") : read.ErrorMsg);

            // 5. 欧姆龙 D100 起的浮点：写两个连续字，再按 CDAB 读回
            var oComm = new LoopbackServerCommunication();
            var oServer = new OmronFinsServer(oComm, new OmronFinsTcpServerProtocol());
            oServer.OpenServer();
            var fins = new OmronFinsTcpClientProtocol();

            oComm.Feed(fins.BuildHandshakeFrame());
            byte sa1, da1;
            string hsError;
            fins.TryParseHandshakeResponse(oComm.LastResponse, out sa1, out da1, out hsError);

            short[] finsWords = fins.FromFloat(123.456f);
            oComm.Feed(fins.BuildCompletePack(fins.BuildWriteData(
                PlcAddress.Word(MemoryArea.D, 100, null, 2), fins.GetWriteWordData(finsWords))));
            oComm.Feed(fins.BuildCompletePack(
                fins.BuildReadData(PlcAddress.Word(MemoryArea.D, 100, null, 2))));
            Result<short[]> finsBack = fins.ParseReadWordResponse(oComm.LastResponse, 2);
            Check("FINS D100 浮点按 CDAB 往返",
                finsBack.IsSuccess && Math.Abs(fins.ToFloat(finsBack.Data, 0) - 123.456f) < 0.001f,
                finsBack.ErrorMsg ?? "");
        }

        /// <summary>
        /// 校验某种格式下 0x12345678 的两个寄存器内容，并确认能原值解码回来。
        /// </summary>
        private static void CheckDataFormatLayout(DataFormat format, ushort first, ushort second)
        {
            short[] words = DataFormatConverter.FromInt32(0x12345678, format);
            bool layoutOk = words.Length == 2
                && (ushort)words[0] == first
                && (ushort)words[1] == second;
            Check($"{format} 布局 = {first:X4} {second:X4}", layoutOk,
                string.Format("{0:X4} {1:X4}", (ushort)words[0], (ushort)words[1]));

            int back = DataFormatConverter.ToInt32(words, 0, format);
            Check($"{format} 解码回 0x12345678", back == 0x12345678, back.ToString("X8"));
        }

        /// <summary>
        /// 服务端 Builder：9 种协议都能构建。三菱六种共用同一个 <see cref="MelsecPlcServer"/>，
        /// 不再按协议派生子类（原先的 MelsecMc3EPlcServer 只是个别名，已删除）。
        /// </summary>
        private static void TestServerBuilder()
        {
            Check("Builder 3E Binary → MelsecPlcServer", BuildServer(b => b.UseMelsecMc3EBinary()) is MelsecPlcServer, "");
            Check("Builder 3E ASCII → MelsecPlcServer", BuildServer(b => b.UseMelsecMc3EAscii()) is MelsecPlcServer, "");
            Check("Builder 4E Binary → MelsecPlcServer", BuildServer(b => b.UseMelsecMc4EBinary()) is MelsecPlcServer, "");
            Check("Builder 4E ASCII → MelsecPlcServer", BuildServer(b => b.UseMelsecMc4EAscii()) is MelsecPlcServer, "");
            Check("Builder 1E Binary → MelsecPlcServer", BuildServer(b => b.UseMelsecMc1EBinary()) is MelsecPlcServer, "");
            Check("Builder 1E ASCII → MelsecPlcServer", BuildServer(b => b.UseMelsecMc1EAscii()) is MelsecPlcServer, "");
            Check("Builder 汇川 Modbus TCP → InovancePlcServer", BuildServer(b => b.UseInovanceModbusTcp()) is InovancePlcServer, "");
            Check("Builder 汇川 Modbus RTU → InovancePlcServer", BuildServer(b => b.UseInovanceModbusRtu()) is InovancePlcServer, "");
            Check("Builder 欧姆龙 FINS → OmronFinsServer", BuildServer(b => b.UseOmronFinsTcp()) is OmronFinsServer, "");

            // 后选的协议必须覆盖先前选的：旧实现里 Modbus / Omron 的工厂没被清掉，
            // Build() 又按 omron → modbus → melsec 的固定优先级取，先选的会赢，最后一次选择被静默忽略
            Check("服务端先 Modbus 后 Melsec → 仍是 Melsec",
                BuildServer(b => b.UseInovanceModbusTcp().UseMelsecMc3EBinary()) is MelsecPlcServer, "");
            Check("服务端先 Omron 后 Melsec → 仍是 Melsec",
                BuildServer(b => b.UseOmronFinsTcp().UseMelsecMc3EBinary()) is MelsecPlcServer, "");
            // 机型可以从 Builder 指定（旧实现只能在拿到实例后改属性）
            var easyServer = new PlcServerBuilder().UseTcp("127.0.0.1", 1)
                .UseInovanceModbusTcp(InovanceCpuModel.Easy).Build();
            Check("Builder 可指定汇川 Easy 机型（区域少一半）",
                easyServer.GetSupportedAreas().Count == 7, easyServer.GetSupportedAreas().Count.ToString());

            Check("服务端先 Modbus 后 Omron → 仍是 Omron",
                BuildServer(b => b.UseInovanceModbusTcp().UseOmronFinsTcp()) is OmronFinsServer, "");

            // 公共骨架（启停、日志、收帧兜底）只有一份：三家都从 PlcServerBase 派生
            Check("三家服务端共用 PlcServerBase",
                BuildServer(b => b.UseMelsecMc3EBinary()) is PlcServerBase
                && BuildServer(b => b.UseInovanceModbusTcp()) is PlcServerBase
                && BuildServer(b => b.UseOmronFinsTcp()) is PlcServerBase, "");
        }

        /// <summary>
        /// 用 TCP 通讯（构造时不绑定端口，Build 也不会监听）建一个服务端实例，只用于校验类型。
        /// </summary>
        private static IPlcServer BuildServer(Action<PlcServerBuilder> use)
        {
            var builder = new PlcServerBuilder().UseTcp("127.0.0.1", 6000);
            use(builder);
            return builder.Build();
        }

        /// <summary>
        /// UseProtocol：界面从「逐个 case 挑 UseXxx + BuildXxx」退化成一次调用，
        /// 这里对每个枚举值走一遍，确认分派与客户端类型都对，且缺服务端实现的协议明确拒绝。
        /// </summary>
        private static void TestBuilderUseProtocol()
        {
            ProtocolType[] all = (ProtocolType[])Enum.GetValues(typeof(ProtocolType));

            List<string> wrongClient = new List<string>();
            foreach (ProtocolType protocol in all)
            {
                try
                {
                    IPlcClient client = new PlcClientBuilder()
                        .UseTcp("127.0.0.1", 1)
                        .UseProtocol(protocol)
                        .Build();

                    // 需要建链握手的厂商各用专门的客户端：FINS 一次握手、S7 两次握手，其余共用通用客户端
                    bool isOmronClient = client is OmronPlcClient;
                    bool isS7Client = client is PlcTest.Client.PlcClient.Siemens.S7PlcClient;
                    if (isOmronClient != (protocol == ProtocolType.OmronFinsTcp)
                        || isS7Client != (protocol == ProtocolType.SiemensS71200))
                    {
                        wrongClient.Add(protocol + "(" + client.GetType().Name + ")");
                    }
                }
                catch (Exception ex)
                {
                    wrongClient.Add(protocol + "(" + ex.GetType().Name + ")");
                }
            }
            Check("客户端 UseProtocol 覆盖全部 10 种且客户端类型正确",
                all.Length == 10 && wrongClient.Count == 0, string.Join(",", wrongClient));

            // 十种协议现在都有服务端实现（西门子最后补齐），不再有「只做客户端」的例外，
            // 所以这里统一要求构建成功——哪天某个协议被下架，会立刻红。
            List<string> wrongServer = new List<string>();
            foreach (ProtocolType protocol in all)
            {
                try
                {
                    IPlcServer server = new PlcServerBuilder()
                        .UseTcp("127.0.0.1", 1)
                        .UseProtocol(protocol)
                        .Build();

                    if (server == null)
                    {
                        wrongServer.Add(protocol + "(null)");
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    wrongServer.Add(protocol + "(缺服务端实现)");
                }
                catch (Exception ex)
                {
                    wrongServer.Add(protocol + "(" + ex.GetType().Name + ")");
                }
            }
            Check("服务端 UseProtocol 覆盖 10 种（含西门子）",
                wrongServer.Count == 0, string.Join(",", wrongServer));

            bool noProtocol = false;
            try
            {
                new PlcClientBuilder().UseTcp("127.0.0.1", 1).Build();
            }
            catch (InvalidOperationException)
            {
                noProtocol = true;
            }
            Check("客户端 Build() 未选协议时抛 InvalidOperationException", noProtocol, "");

            bool noCommunication = false;
            try
            {
                new PlcClientBuilder().UseProtocol(ProtocolType.MelsecMc3EBinary).Build();
            }
            catch (InvalidOperationException)
            {
                noCommunication = true;
            }
            Check("客户端 Build() 未配通讯方式时抛 InvalidOperationException", noCommunication, "");
        }

        /// <summary>
        /// 服务端「ClearAll」必须只把值清零、保留地址：
        /// 三菱/欧姆龙原实现调的是 ClearRegisters（连地址一起删），界面表格会整片消失。
        /// </summary>
        private static void TestServerResetAll()
        {
            // ---- 三菱 ----
            var melsec = new MelsecPlcServer(new LoopbackServerCommunication(), new MelsecMc3EBinaryServerProtocol());
            melsec.WriteWord(PlcAddress.Word(MemoryArea.D, 100), 111);
            melsec.WriteWord(PlcAddress.Word(MemoryArea.D, 101), 222);
            melsec.WriteBit(PlcAddress.Bit(MemoryArea.M, 10), true);

            int melsecCount = melsec.GetRegisterCount(MemoryArea.D);
            melsec.ResetAllRegisterValues(MemoryArea.D);

            Check("三菱 ClearAll 后 D 区地址数量不变",
                melsec.GetRegisterCount(MemoryArea.D) == melsecCount && melsecCount == 2,
                $"{melsec.GetRegisterCount(MemoryArea.D)} vs {melsecCount}");
            Check("三菱 ClearAll 后地址仍存在", melsec.ContainsRegister(MemoryArea.D, 100), "");
            Check("三菱 ClearAll 后 D100/D101 都变 0",
                melsec.ReadWord(PlcAddress.Word(MemoryArea.D, 100)).Data == 0
                && melsec.ReadWord(PlcAddress.Word(MemoryArea.D, 101)).Data == 0,
                $"{melsec.ReadWord(PlcAddress.Word(MemoryArea.D, 100)).Data}/{melsec.ReadWord(PlcAddress.Word(MemoryArea.D, 101)).Data}");
            Check("三菱 ClearAll 不影响其它区域",
                melsec.ReadBit(PlcAddress.Bit(MemoryArea.M, 10)).Data, "M10 被一起清了");

            // ClearLength（区间清零）同样不能动地址集合
            melsec.ResetRegisterValues(MemoryArea.D, 0, 10);
            Check("三菱 ClearLength 不新增地址",
                melsec.GetRegisterCount(MemoryArea.D) == melsecCount,
                melsec.GetRegisterCount(MemoryArea.D).ToString());

            // ---- 欧姆龙 ----
            var omron = new OmronFinsServer(new LoopbackServerCommunication(), new OmronFinsTcpServerProtocol());
            omron.WriteWord(PlcAddress.Word(MemoryArea.D, 10), 5);
            omron.WriteWord(PlcAddress.Word(MemoryArea.EM, 5, 3, 1), 777);

            int omronCount = omron.GetRegisterCount(MemoryArea.D);
            omron.ResetAllRegisterValues(MemoryArea.D);

            Check("欧姆龙 ClearAll 后 D 区地址数量不变",
                omron.GetRegisterCount(MemoryArea.D) == omronCount && omronCount == 1,
                $"{omron.GetRegisterCount(MemoryArea.D)} vs {omronCount}");
            Check("欧姆龙 ClearAll 后 D10 = 0",
                omron.ReadWord(PlcAddress.Word(MemoryArea.D, 10)).Data == 0,
                omron.ReadWord(PlcAddress.Word(MemoryArea.D, 10)).Data.ToString());
            Check("欧姆龙 ClearAll 不影响 EM 存储体",
                omron.ReadWord(PlcAddress.Word(MemoryArea.EM, 5, 3, 1)).Data == 777, "");

            // ---- 汇川：CN 有两段，32 位段（C200–C255 @0xF700）不能漏 ----
            var inovance = new InovancePlcServer(new LoopbackServerCommunication(), new InovanceModbusTcpServerProtocol());
            inovance.WriteWord(PlcAddress.Word(MemoryArea.CN, 100, null, 1), 111);
            Check("汇川 ClearAll 前写满两个 32 位点", inovance.WriteWordArray(
                PlcAddress.Word(MemoryArea.CN, 205, null, 2), new short[] { 3, 5, 7, 9 }).IsSuccess, "");
            inovance.WriteWord(PlcAddress.Word(MemoryArea.D, 10, null, 1), 7);

            inovance.ResetAllRegisterValues(MemoryArea.CN);

            Check("汇川 ClearAll 清掉 16 位段 C100",
                inovance.ReadWord(PlcAddress.Word(MemoryArea.CN, 100, null, 1)).Data == 0, "");
            Result<short[]> cn32 = inovance.ReadWordArray(PlcAddress.Word(MemoryArea.CN, 205, null, 2));
            Check("汇川 ClearAll 清掉 32 位段 C205/C206",
                cn32.IsSuccess && cn32.Data.SequenceEqual(new short[4]),
                cn32.IsSuccess ? cn32.Data[0] + "/" + cn32.Data[1] : cn32.ErrorMsg);
            Check("汇川 ClearAll 不影响 D 区",
                inovance.ReadWord(PlcAddress.Word(MemoryArea.D, 10, null, 1)).Data == 7, "");
        }

        /// <summary>
        /// 服务端也声明自己支持的软元件区域，界面据此列行（与客户端 GetSupportedAreas 对称）。
        /// </summary>
        private static void TestServerSupportedAreas()
        {
            var melsec3E = new MelsecPlcServer(new LoopbackServerCommunication(), new MelsecMc3EBinaryServerProtocol());
            Check("三菱 3E 服务端声明 28 个区域", melsec3E.GetSupportedAreas().Count == 28,
                melsec3E.GetSupportedAreas().Count.ToString());

            var melsec1E = new MelsecPlcServer(new LoopbackServerCommunication(), new MelsecMc1EAsciiServerProtocol());
            Check("三菱 1E 服务端声明 12 个区域", melsec1E.GetSupportedAreas().Count == 12,
                melsec1E.GetSupportedAreas().Count.ToString());

            var inovance = new InovancePlcServer(new LoopbackServerCommunication(), new InovanceModbusTcpServerProtocol());
            Check("汇川 H3U 服务端声明 12 个区域", inovance.GetSupportedAreas().Count == 12,
                inovance.GetSupportedAreas().Count.ToString());

            var inovanceEasy = new InovancePlcServer(new LoopbackServerCommunication(),
                new InovanceModbusTcpServerProtocol(), InovanceCpuModel.Easy);
            Check("汇川 Easy 服务端声明 7 个区域", inovanceEasy.GetSupportedAreas().Count == 7,
                inovanceEasy.GetSupportedAreas().Count.ToString());

            var omron = new OmronFinsServer(new LoopbackServerCommunication(), new OmronFinsTcpServerProtocol());
            Check("欧姆龙服务端区域数与 catalog 一致",
                omron.GetSupportedAreas().Count == OmronFinsDeviceCatalog.All.Count(),
                omron.GetSupportedAreas().Count.ToString());
        }

        /// <summary>
        /// 串口服务端：开放失败要把状态复原，且"挂接收委托"必须与"摘"成对——
        /// Stop→Start 后收不到数据就是漏了重挂（原实现只在构造函数里挂一次）。
        /// </summary>
        private static void TestSerialServerStartStop()
        {
            // 用一个不存在的串口名：SerialPort 构造不校验，Open 才失败，正好走 catch 分支
            var comm = new SerialServerCommunication("COM_PLC_TEST_NOT_EXIST");

            Check("串口服务端初始未运行", !comm.IsRunning && comm.ClientCount == 0,
                $"{comm.IsRunning}/{comm.ClientCount}");
            Check("构造后没有挂接收委托", GetSerialDataReceivedHandlerCount(comm) == 0,
                GetSerialDataReceivedHandlerCount(comm).ToString());

            bool threw = false;
            string message = null;
            try
            {
                comm.Start();
            }
            catch (InvalidOperationException ex)
            {
                threw = true;
                message = ex.Message;
            }

            Check("打开不存在的串口抛 InvalidOperationException",
                threw && message != null && message.Contains("串口打开失败"), message ?? "未抛异常");
            Check("打开失败后状态复原（未运行）", !comm.IsRunning, comm.IsRunning.ToString());
            Check("打开失败后没留下接收委托", GetSerialDataReceivedHandlerCount(comm) == 0,
                GetSerialDataReceivedHandlerCount(comm).ToString());

            // 再 Start 一次仍应报错，而不是因为标志位错了就"静默成功"
            threw = false;
            try
            {
                comm.Start();
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }
            Check("重复 Start 仍报错（不会静默假成功）", threw, "");

            // Stop 未运行时应当是空操作，不抛异常、不改变状态
            bool stopThrew = false;
            try
            {
                comm.Stop();
            }
            catch
            {
                stopThrew = true;
            }
            Check("未运行时 Stop 是空操作", !stopThrew && !comm.IsRunning, "");
        }

        /// <summary>
        /// 反射数一下 SerialPort.DataReceived 上挂了几个处理器。
        /// 返回 -1 表示该事件是自定义访问器、拿不到委托链（此时跳过依赖它的断言）。
        /// </summary>
        private static int GetSerialDataReceivedHandlerCount(SerialServerCommunication comm)
        {
            try
            {
                var portField = typeof(SerialServerCommunication)
                    .GetField("_serialPort", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (portField == null) return -1;

                object port = portField.GetValue(comm);
                if (port == null) return -1;

                var eventField = port.GetType()
                    .GetField("DataReceived", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (eventField == null) return -1;

                var handler = eventField.GetValue(port) as Delegate;
                return handler == null ? 0 : handler.GetInvocationList().Length;
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// 连接设置对话框：串口能力全部关闭后，通信方式里不该再出现「串口」，
        /// 否则选中它会得到一个空协议列表。两个模式各建一次，顺带核对协议条目数。
        /// </summary>
        private static void TestConnectSettingsForm()
        {
            Exception error = null;
            string[] clientKinds = null;
            string[] serverKinds = null;
            int clientProtocols = 0;
            int serverProtocols = 0;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var kindField = typeof(PlcTest.View.Forms.ConnectSettingsForm)
                        .GetField("_cmbCommunicationKind", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    var protocolField = typeof(PlcTest.View.Forms.ConnectSettingsForm)
                        .GetField("_cmbProtocol", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                    using (var client = new PlcTest.View.Forms.ConnectSettingsForm(false))
                    {
                        client.CreateControl();
                        var kinds = (System.Windows.Forms.ComboBox)kindField.GetValue(client);
                        var protocols = (System.Windows.Forms.ComboBox)protocolField.GetValue(client);
                        clientKinds = kinds.Items.Cast<object>().Select(o => o.ToString()).ToArray();
                        clientProtocols = protocols.Items.Count;
                    }

                    using (var server = new PlcTest.View.Forms.ConnectSettingsForm(true))
                    {
                        server.CreateControl();
                        var kinds = (System.Windows.Forms.ComboBox)kindField.GetValue(server);
                        var protocols = (System.Windows.Forms.ComboBox)protocolField.GetValue(server);
                        serverKinds = kinds.Items.Cast<object>().Select(o => o.ToString()).ToArray();
                        serverProtocols = protocols.Items.Count;
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join(15000);

            Check("连接设置对话框可在 STA 线程构建", error == null,
                error == null ? "" : (error.InnerException ?? error).Message);
            Check("通信方式只剩 TCP（串口标志全关）",
                clientKinds != null && clientKinds.Length == 1 && clientKinds[0] == "TCP",
                clientKinds == null ? "<null>" : string.Join(",", clientKinds));
            Check("服务端对话框同样只有 TCP",
                serverKinds != null && serverKinds.Length == 1 && serverKinds[0] == "TCP",
                serverKinds == null ? "<null>" : string.Join(",", serverKinds));
            Check("客户端对话框列出 10 种协议（含西门子）", clientProtocols == 10, clientProtocols.ToString());
            Check("服务端对话框列出 10 种协议", serverProtocols == 10, serverProtocols.ToString());
        }

        /// <summary>
        /// 「软元件视图」的数据来源：描述与位/字能力必须和各厂商 catalog 一致。
        /// </summary>
        private static void TestDeviceAreaInfoProvider()
        {
            // ---- 三菱 3E / 4E ----
            var melsec3E = DeviceAreaInfoProvider.GetAreas(ProtocolType.MelsecMc3EBinary);
            Check("3E 软元件表 28 项", melsec3E.Count == 28, melsec3E.Count.ToString());

            DeviceAreaInfo d3E = DeviceAreaInfoProvider.Get(ProtocolType.MelsecMc3EBinary, MemoryArea.D);
            Check("3E D = 数据寄存器，只支持字",
                d3E != null && d3E.Name == "数据寄存器" && !d3E.SupportsBit && d3E.SupportsWord,
                d3E == null ? "<null>" : d3E.Name);

            DeviceAreaInfo m3E = DeviceAreaInfoProvider.Get(ProtocolType.MelsecMc3EBinary, MemoryArea.M);
            Check("3E M = 内部继电器，位字均可",
                m3E != null && m3E.Name == "内部继电器" && m3E.SupportsBit && m3E.SupportsWord,
                m3E == null ? "<null>" : m3E.Name);

            DeviceAreaInfo ts3E = DeviceAreaInfoProvider.Get(ProtocolType.MelsecMc3EBinary, MemoryArea.TS);
            Check("3E TS = 定时器触点，只支持位",
                ts3E != null && ts3E.SupportsBit && !ts3E.SupportsWord,
                ts3E == null ? "<null>" : ts3E.Name);

            // ---- 三菱 1E ----
            var melsec1E = DeviceAreaInfoProvider.GetAreas(ProtocolType.MelsecMc1EBinary);
            Check("1E 软元件表 12 项", melsec1E.Count == 12, melsec1E.Count.ToString());
            DeviceAreaInfo m1E = DeviceAreaInfoProvider.Get(ProtocolType.MelsecMc1EAscii, MemoryArea.M);
            Check("1E M = 辅助继电器（与 3E 的叫法不同）",
                m1E != null && m1E.Name == "辅助继电器", m1E == null ? "<null>" : m1E.Name);

            // ---- 汇川（以 H3U 为基准）----
            var inovance = DeviceAreaInfoProvider.GetAreas(ProtocolType.InovanceModbusTcp);
            Check("汇川 H3U 软元件表 12 项", inovance.Count == 12, inovance.Count.ToString());
            DeviceAreaInfo cn = DeviceAreaInfoProvider.Get(ProtocolType.InovanceModbusTcp, MemoryArea.CN);
            Check("汇川 CN = 计数器当前值，只支持字",
                cn != null && cn.Name == "计数器当前值" && !cn.SupportsBit && cn.SupportsWord,
                cn == null ? "<null>" : cn.Name);
            Check("汇川 B 区按 Easy 型号仍能取名",
                DeviceAreaInfoProvider.GetName(ProtocolType.InovanceModbusTcp, MemoryArea.B) != "B",
                DeviceAreaInfoProvider.GetName(ProtocolType.InovanceModbusTcp, MemoryArea.B));

            // ---- 欧姆龙 ----
            var omron = DeviceAreaInfoProvider.GetAreas(ProtocolType.OmronFinsTcp);
            Check("欧姆龙区域数与 catalog 一致",
                omron.Count == OmronFinsDeviceCatalog.All.Count(), omron.Count.ToString());
            DeviceAreaInfo dm = DeviceAreaInfoProvider.Get(ProtocolType.OmronFinsTcp, MemoryArea.D);
            Check("欧姆龙 D = DM 数据存储区，位字均可",
                dm != null && dm.Name == "DM 数据存储区" && dm.SupportsBit && dm.SupportsWord,
                dm == null ? "<null>" : dm.Name);

            // ---- 西门子（没有 catalog，逐项登记）----
            var siemens = DeviceAreaInfoProvider.GetAreas(ProtocolType.SiemensS71200);
            Check("西门子为 X/Y/M/DB 四项", siemens.Count == 4, siemens.Count.ToString());
            Check("西门子 X/Y/M 位字均可",
                siemens.Where(x => x.Area != MemoryArea.DB).All(x => x.SupportsBit && x.SupportsWord), "");

            DeviceAreaInfo siemensDb = siemens.FirstOrDefault(x => x.Area == MemoryArea.DB);
            Check("西门子 DB 只支持按字（位偏移还没做）",
                siemensDb != null && !siemensDb.SupportsBit && siemensDb.SupportsWord,
                siemensDb == null ? "<null>" : siemensDb.Name + "/bit=" + siemensDb.SupportsBit);
        }

        /// <summary>
        /// 能力快照：新窗体的「区域列表 / 位字开关 / 写入口过滤」都只认这一份数据，
        /// 所以这里要锁住它与客户端、服务端、catalog 三者口径一致。
        /// </summary>
        private static void TestProtocolCapability()
        {
            var melsec3E = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            ProtocolCapability cap = ProtocolCapability.FromClient(melsec3E, ProtocolType.MelsecMc3EBinary);

            Check("能力快照：区域数与客户端一致", cap.Areas.Count == melsec3E.GetSupportedAreas().Count,
                cap.Areas.Count + " vs " + melsec3E.GetSupportedAreas().Count);
            Check("能力快照：默认区为 D", cap.DefaultArea == MemoryArea.D, cap.DefaultArea.ToString());
            Check("能力快照：M 位字皆可", cap.GetAccess(MemoryArea.M) == AreaAccess.Both,
                cap.GetAccess(MemoryArea.M).ToString());
            Check("能力快照：D 只能按字", cap.GetAccess(MemoryArea.D) == AreaAccess.Word,
                cap.GetAccess(MemoryArea.D).ToString());
            Check("能力快照：DX 只能按位", cap.GetAccess(MemoryArea.DX) == AreaAccess.Bit,
                cap.GetAccess(MemoryArea.DX).ToString());
            Check("能力快照：M 的描述取自 catalog",
                cap.Find(MemoryArea.M) != null && cap.Find(MemoryArea.M).Name == "内部继电器",
                cap.Find(MemoryArea.M) == null ? "<null>" : cap.Find(MemoryArea.M).Name);

            // 不支持的区域必须"查不到"，不能悄悄回退成某种默认能力
            Check("能力快照：3E 不含 CIO", !cap.Supports(MemoryArea.CIO) && cap.Find(MemoryArea.CIO) == null, "");
            Check("能力快照：不支持的区域能力为 None",
                cap.GetAccess(MemoryArea.CIO) == AreaAccess.None, cap.GetAccess(MemoryArea.CIO).ToString());

            // 写位下拉框要"只列能按位的"，写数下拉框要"只列能按字的"
            Check("能力快照：按位过滤不含 D",
                cap.Filter(AreaAccess.Bit).All(i => i.Area != MemoryArea.D), "");
            Check("能力快照：按字过滤含 SD",
                cap.Filter(AreaAccess.Word).Any(i => i.Area == MemoryArea.SD), "");
            Check("能力快照：按字过滤不含 TS",
                cap.Filter(AreaAccess.Word).All(i => i.Area != MemoryArea.TS), "");

            // 同一份代码换协议，能力必须跟着变，不能残留三菱的规则
            var h3u = new CommunicationPlcClient(new CaptureCommunication(), new InovanceModbusTcpClientProtocol());
            ProtocolCapability h3uCap = ProtocolCapability.FromClient(h3u, ProtocolType.InovanceModbusTcp);
            Check("能力快照：汇川 M 只支持位", h3uCap.GetAccess(MemoryArea.M) == AreaAccess.Bit,
                h3uCap.GetAccess(MemoryArea.M).ToString());
            Check("能力快照：汇川不含 DX", !h3uCap.Supports(MemoryArea.DX), "");

            // 服务端接口没有 GetAreaAccess，能力只能来自 catalog——这里锁住它与客户端看到的一致
            var server = new MelsecPlcServer(new LoopbackServerCommunication(), new MelsecMc3EBinaryServerProtocol());
            ProtocolCapability serverCap = ProtocolCapability.FromServer(server, ProtocolType.MelsecMc3EBinary);
            Check("服务端能力快照：区域数 28", serverCap.Areas.Count == 28, serverCap.Areas.Count.ToString());
            Check("服务端能力快照：M 位字皆可", serverCap.GetAccess(MemoryArea.M) == AreaAccess.Both,
                serverCap.GetAccess(MemoryArea.M).ToString());
            Check("服务端能力快照：默认区为 D", serverCap.DefaultArea == MemoryArea.D, serverCap.DefaultArea.ToString());

            Check("空快照：为空且默认区回退 D",
                ProtocolCapability.Empty.IsEmpty && ProtocolCapability.Empty.DefaultArea == MemoryArea.D, "");
        }

        /// <summary>
        /// 地址文本解析：新窗体的地址主输入框只认这一个入口。
        /// 重点覆盖「最长前缀」（SM/S/ZR/Z/DX/D 互相不误吃）与「拒绝而不是猜」（位偏移、DB 区、按位读 D）。
        /// </summary>
        private static void TestAddressTextParser()
        {
            var client = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            ProtocolCapability cap = ProtocolCapability.FromClient(client, ProtocolType.MelsecMc3EBinary);

            Result<PlcAddress> bit = AddressTextParser.Parse("M100", cap, AddressValueKind.Bit);
            Check("地址解析：M100 按位",
                bit.IsSuccess && bit.Data.Area == MemoryArea.M && bit.Data.Address == 100 && bit.Data.IsBit,
                DescribeAddress(bit));

            Result<PlcAddress> word = AddressTextParser.Parse("d200", cap, AddressValueKind.Word);
            Check("地址解析：小写 d200 按字",
                word.IsSuccess && word.Data.Area == MemoryArea.D && word.Data.Address == 200 && !word.Data.IsBit,
                DescribeAddress(word));

            Check("地址解析：M 区既可按位也可按字",
                AddressTextParser.Parse("M100", cap, AddressValueKind.Word).IsSuccess, "");
            Check("地址解析：忽略首尾与中间空格",
                AddressTextParser.Parse(" m 100 ", cap, AddressValueKind.Bit).IsSuccess, "");

            // 最长前缀：这三组是旧式「按字符串 Contains 猜区域」最容易踩的坑
            Result<PlcAddress> sm = AddressTextParser.Parse("SM100", cap, AddressValueKind.Bit);
            Check("地址解析：SM 不被拆成 S",
                sm.IsSuccess && sm.Data.Area == MemoryArea.SM, DescribeAddress(sm));
            Result<PlcAddress> zr = AddressTextParser.Parse("ZR100", cap, AddressValueKind.Word);
            Check("地址解析：ZR 不被拆成 Z",
                zr.IsSuccess && zr.Data.Area == MemoryArea.ZR, DescribeAddress(zr));
            Result<PlcAddress> dx = AddressTextParser.Parse("DX100", cap, AddressValueKind.Bit);
            Check("地址解析：DX 不被拆成 D",
                dx.IsSuccess && dx.Data.Area == MemoryArea.DX, DescribeAddress(dx));

            // 能力不匹配要明确拒绝，不能按字读位区/按位读字区
            Result<PlcAddress> dAsBit = AddressTextParser.Parse("D100", cap, AddressValueKind.Bit);
            Check("地址解析：D 区按位被拒且说明原因",
                !dAsBit.IsSuccess && dAsBit.Kind == ErrorKind.Validation && dAsBit.ErrorMsg.Contains("只能按字"),
                dAsBit.ErrorMsg);
            Result<PlcAddress> dxAsWord = AddressTextParser.Parse("DX100", cap, AddressValueKind.Word);
            Check("地址解析：DX 区按字被拒", !dxAsWord.IsSuccess, dxAsWord.ErrorMsg);

            Result<PlcAddress> cio = AddressTextParser.Parse("CIO100", cap, AddressValueKind.Bit);
            Check("地址解析：协议不支持的区要点出协议名与区域",
                !cio.IsSuccess && cio.ErrorMsg.Contains("三菱 MC 3E Binary") && cio.ErrorMsg.Contains("CIO"),
                cio.ErrorMsg);

            // 换协议后同一个写法必须给出「本协议不支持」，而不是照抄三菱结论
            var melsec1E = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc1EBinaryClientProtocol());
            ProtocolCapability cap1E = ProtocolCapability.FromClient(melsec1E, ProtocolType.MelsecMc1EBinary);
            Result<PlcAddress> zrOn1E = AddressTextParser.Parse("ZR100", cap1E, AddressValueKind.Word);
            Check("地址解析：1E 上 ZR 提示本协议不支持",
                !zrOn1E.IsSuccess && zrOn1E.ErrorMsg.Contains("三菱 MC 1E Binary") && zrOn1E.ErrorMsg.Contains("ZR"),
                zrOn1E.ErrorMsg);

            Result<PlcAddress> h3uBit = AddressTextParser.Parse("M100", ProtocolCapability.FromClient(
                new CommunicationPlcClient(new CaptureCommunication(), new InovanceModbusTcpClientProtocol()),
                ProtocolType.InovanceModbusTcp), AddressValueKind.Bit);
            Check("地址解析：汇川 M100 按位成功", h3uBit.IsSuccess, DescribeAddress(h3uBit));
            Result<PlcAddress> h3uWord = AddressTextParser.Parse("M100", ProtocolCapability.FromClient(
                new CommunicationPlcClient(new CaptureCommunication(), new InovanceModbusTcpClientProtocol()),
                ProtocolType.InovanceModbusTcp), AddressValueKind.Word);
            Check("地址解析：汇川 M 区按字被拒", !h3uWord.IsSuccess && h3uWord.ErrorMsg.Contains("只能按位"),
                h3uWord.ErrorMsg);

            // 输入不完整 / 不合法：每一类都要有一句能照着改的提示
            Result<PlcAddress> empty = AddressTextParser.Parse("   ", cap, AddressValueKind.Bit);
            Check("地址解析：空输入给出示例",
                !empty.IsSuccess && empty.ErrorMsg.Contains("M0"), empty.ErrorMsg);
            Check("地址解析：只有区域名被拒",
                !AddressTextParser.Parse("M", cap, AddressValueKind.Bit).IsSuccess, "");
            Result<PlcAddress> offset = AddressTextParser.Parse("M0.3", cap, AddressValueKind.Bit);
            Check("地址解析：位偏移明确拒绝",
                !offset.IsSuccess && offset.ErrorMsg.Contains("位偏移"), offset.ErrorMsg);
            Result<PlcAddress> dbOnMelsec = AddressTextParser.Parse("DB1.DBW0", cap, AddressValueKind.Word);
            Check("地址解析：三菱上 DB 地址提示本协议不支持",
                !dbOnMelsec.IsSuccess && dbOnMelsec.ErrorMsg.Contains("不支持"), dbOnMelsec.ErrorMsg);
            Result<PlcAddress> overflow = AddressTextParser.Parse("M99999999999", cap, AddressValueKind.Bit);
            Check("地址解析：数值溢出被拒",
                !overflow.IsSuccess && overflow.ErrorMsg.Contains("超出范围"), overflow.ErrorMsg);
            Check("地址解析：乱输被拒",
                !AddressTextParser.Parse("ABC", cap, AddressValueKind.Bit).IsSuccess, "");

            // ---- S7 DB 区：唯一的「区域 + 两个数字」写法 ----
            ProtocolCapability s7cap = ProtocolCapability.FromClient(
                new CommunicationPlcClient(new CaptureCommunication(), new SiemensS71200ClientProtocol()),
                ProtocolType.SiemensS71200);

            Result<PlcAddress> db = AddressTextParser.Parse("DB1.DBW0", s7cap, AddressValueKind.Word);
            Check("地址解析：DB1.DBW0 → 块号 1、字节偏移 0",
                db.IsSuccess && db.Data.Area == MemoryArea.DB
                && db.Data.DbNumber == 1 && db.Data.Address == 0 && !db.Data.IsBit,
                DescribeAddress(db));

            Result<PlcAddress> dbLower = AddressTextParser.Parse(" db12 . dbw100 ", s7cap, AddressValueKind.Word);
            Check("地址解析：小写与空白也认（DB12.DBW100）",
                dbLower.IsSuccess && dbLower.Data.DbNumber == 12 && dbLower.Data.Address == 100,
                DescribeAddress(dbLower));

            Check("地址解析：DB 区不接受按位（位偏移还没做）",
                !AddressTextParser.Parse("DB1.DBW0", s7cap, AddressValueKind.Bit).IsSuccess, "");
            Check("地址解析：DB1.DBX0.3 说明位偏移未支持",
                (AddressTextParser.Parse("DB1.DBX0.3", s7cap, AddressValueKind.Word).ErrorMsg ?? "")
                    .Contains("位偏移"), "");
            Check("地址解析：DB1.DBB0 说明字节读写未支持",
                (AddressTextParser.Parse("DB1.DBB0", s7cap, AddressValueKind.Word).ErrorMsg ?? "")
                    .Contains("字节"), "");
            Check("地址解析：DB100 缺宽度标记被拒（否则会读成 DB0）",
                !AddressTextParser.Parse("DB100", s7cap, AddressValueKind.Word).IsSuccess, "");
            Check("地址解析：DB0 块号非法被拒",
                !AddressTextParser.Parse("DB0.DBW0", s7cap, AddressValueKind.Word).IsSuccess, "");
            Check("地址格式化：DB 区还原成 DB1.DBW0",
                db.IsSuccess && AddressTextParser.Format(db.Data) == "DB1.DBW0",
                db.IsSuccess ? AddressTextParser.Format(db.Data) : "<解析失败>");
            Check("地址解析：DB 区地址能原样回填再解析",
                db.IsSuccess
                && AddressTextParser.Parse(AddressTextParser.Format(db.Data), s7cap, AddressValueKind.Word).IsSuccess, "");

            // 反向格式化：不能带 PlcAddress.ToString 的 "W" 后缀，否则回填后再解析会失败
            Check("地址格式化：位地址 M100",
                AddressTextParser.Format(PlcAddress.Bit(MemoryArea.M, 100)) == "M100",
                AddressTextParser.Format(PlcAddress.Bit(MemoryArea.M, 100)));
            Check("地址格式化：字地址不带 W 后缀",
                AddressTextParser.Format(PlcAddress.Word(MemoryArea.D, 100)) == "D100",
                AddressTextParser.Format(PlcAddress.Word(MemoryArea.D, 100)));

            Result<PlcAddress> roundTrip = AddressTextParser.Parse(
                AddressTextParser.Format(word.Data), cap, AddressValueKind.Word);
            Check("地址解析：格式化后可原样回读",
                roundTrip.IsSuccess && roundTrip.Data.Area == MemoryArea.D && roundTrip.Data.Address == 200,
                DescribeAddress(roundTrip));
        }

        /// <summary>
        /// 地址输入栏的同步规则：文本为主、下拉与偏移跟随；位/字不匹配时自动切换而不是报错。
        /// </summary>
        private static void TestAddressInputPanel()
        {
            Exception error = null;
            bool fromText = false;
            bool autoSwitch = false;
            bool rejected = false;
            bool lengthApplied = false;
            bool offsetSynced = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var client = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
                    using (var panel = new PlcTest.View.Controls.AddressInputPanel())
                    {
                        panel.Capability = ProtocolCapability.FromClient(client, ProtocolType.MelsecMc3EBinary);
                        panel.Kind = AddressValueKind.Bit;

                        panel.AddressText = "M100";
                        fromText = panel.IsValid
                            && panel.Address.Area == MemoryArea.M
                            && panel.Address.Address == 100
                            && panel.Address.IsBit;

                        // 位方式下敲了只支持字的 D 区：应自动切成按字，而不是停在错误上
                        panel.AddressText = "D100";
                        autoSwitch = panel.IsValid
                            && panel.Kind == AddressValueKind.Word
                            && !panel.Address.IsBit;

                        panel.AddressText = "CIO100";
                        rejected = !panel.IsValid && (panel.ErrorMessage ?? "").Contains("不支持");

                        panel.AddressText = "D10";
                        panel.Length = 4;
                        lengthApplied = panel.IsValid && panel.Address.Length == 4;

                        panel.AddressText = "D250";
                        offsetSynced = panel.IsValid && panel.Address.Address == 250;

                        detail = "最后状态 " + panel.AddressText + " / " + panel.ErrorMessage;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("地址输入栏：文本解析并同步区域与偏移", error == null && fromText,
                error != null ? error.Message : detail);
            Check("地址输入栏：位/字不匹配时自动切换", autoSwitch, error != null ? error.Message : "");
            Check("地址输入栏：协议不支持的区域被拒", rejected, error != null ? error.Message : "");
            Check("地址输入栏：长度同步进地址", lengthApplied, error != null ? error.Message : "");
            Check("地址输入栏：改文本后偏移跟随", offsetSynced, error != null ? error.Message : "");
        }

        /// <summary>
        /// S7 DB 区的界面交互：选中 DB 后地址栏要给出合法写法（DB1.DBW0），
        /// 而且改偏移时块号不能被重置——DbNumber 不在任何输入框里，最容易在这里丢。
        /// </summary>
        private static void TestSiemensDbAddressPanel()
        {
            Exception error = null;
            string afterPick = null;
            bool pickValid = false;
            int pickDb = -1;
            string afterOffset = null;
            bool offsetKeepsDb = false;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var client = new CommunicationPlcClient(new CaptureCommunication(), new SiemensS71200ClientProtocol());
                    using (var panel = new PlcTest.View.Controls.AddressInputPanel())
                    {
                        panel.Capability = ProtocolCapability.FromClient(client, ProtocolType.SiemensS71200);
                        panel.Kind = AddressValueKind.Word;

                        // 先给一个正常地址，把偏移框填上（它初始为空，选区域时会判「偏移必须是非负整数」）
                        panel.AddressText = "X0";

                        var combo = (System.Windows.Forms.ComboBox)typeof(PlcTest.View.Controls.AddressInputPanel)
                            .GetField("_cmbArea", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(panel);
                        combo.SelectedIndex = combo.Items.IndexOf("DB");

                        afterPick = panel.AddressText;
                        pickValid = panel.IsValid;
                        pickDb = panel.IsValid ? (panel.Address.DbNumber ?? -1) : -1;

                        // 把块号改成 7，再改偏移框：块号必须留着，不能被重置成 1
                        panel.AddressText = "DB7.DBW0";
                        var offsetBox = (System.Windows.Forms.TextBox)typeof(PlcTest.View.Controls.AddressInputPanel)
                            .GetField("_tbOffset", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(panel);
                        offsetBox.Text = "10";

                        afterOffset = panel.AddressText;
                        offsetKeepsDb = panel.IsValid
                            && panel.Address.DbNumber == 7
                            && panel.Address.Address == 10;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("DB 区界面：选中后给出 DB1.DBW0 且能解析",
                error == null && pickValid && afterPick == "DB1.DBW0" && pickDb == 1,
                error != null ? error.Message : (afterPick ?? "<null>") + "/db=" + pickDb);
            Check("DB 区界面：改偏移时保留已有块号（不重置成 1）",
                error == null && offsetKeepsDb,
                error != null ? error.Message : afterOffset);
        }

        /// <summary>
        /// 监视列表：多行混排位/字、按行读取、无效行在状态列标红。
        /// </summary>
        /// <summary>
        /// 详情页：按条目分块、值按行优先铺开、末行不满留空、定位后选中跟随。
        /// </summary>
        private static void TestMonitorDetailView()
        {
            Exception error = null;
            bool surface = false;
            bool regions = false;
            bool wordLayout = false;
            bool bitLayout = false;
            bool values = false;
            bool tailBlank = false;
            bool focus = false;
            bool rebuild = false;
            bool layoutHeight = false;
            bool layoutWidth = false;
            bool cleared = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var block = new PlcTest.View.Controls.MonitorRegionBlock())
                    using (var view = new PlcTest.View.Controls.MonitorDetailView())
                    {
                        block.CreateControl();
                        view.CreateControl();

                        surface = view.Controls["_bar"] != null
                            && view.Controls["_flow"] != null
                            && block.Controls["_bar"] != null
                            && block.Controls["_matrix"] != null;

                        var items = new List<PlcTest.View.Support.MonitorItem>
                        {
                            new PlcTest.View.Support.MonitorItem(
                                "D100", PlcTest.View.Support.AddressValueKind.Word, 50),
                            new PlcTest.View.Support.MonitorItem(
                                "M0", PlcTest.View.Support.AddressValueKind.Bit, 20),
                        };

                        view.Rebuild(items);
                        regions = view.RegionCount == 2
                            && view.GetRegion(0).Item.AddressText == "D100"
                            && view.GetRegion(1).Item.IsBit;

                        var wordBlock = view.GetRegion(0);
                        wordLayout = wordBlock.RowCount == 5 && wordBlock.ColumnCount == 12;

                        var bitBlock = view.GetRegion(1);
                        bitLayout = bitBlock.RowCount == 2 && bitBlock.ColumnCount == 16;

                        // 50 个字依次是 10、20 … 500
                        var words = Enumerable.Range(1, 50)
                            .Select(i => (short)(i * 10)).ToArray();
                        view.Apply(0, PlcTest.View.Support.MonitorReadResult.OfWords(words));
                        values = wordBlock.GetCellText(0) == "10"
                            && wordBlock.GetCellText(49) == "500";

                        // 5 行 × 12 列 = 60 格，后 10 格没有数据，应留空而不是填 0
                        tailBlank = wordBlock.GetCellText(50) == string.Empty
                            && wordBlock.GetCellText(59) == string.Empty;

                        view.FocusRegion(1);
                        focus = view.SelectedIndex == 1;

                        // 高度要放得下 1 行表头 + 5 行数据，每行 24
                        layoutHeight = wordBlock.Height >= 26 + 6 * 24;

                        // 容器有真实尺寸时，块宽必须跟着容器走。
                        // 早退路径（条目没变）曾经直接 return，不重算宽度，
                        // 结果块被留在 200 的下限上，12 列每列十几像素、数字全被裁。
                        view.Size = new System.Drawing.Size(1000, 500);
                        view.PerformLayout();
                        view.Rebuild(items);
                        layoutWidth = view.GetRegion(0).Width > 700;

                        // 清空后格子必须真的空，而不是留着上一轮的读数
                        view.ClearValues();
                        cleared = wordBlock.GetCellText(0) == string.Empty
                            && wordBlock.GetCellText(49) == string.Empty;

                        // 条目变了再 Rebuild 一次：重建路径曾经边遍历边 Dispose，
                        // 会抛「集合已修改」。这条用例专门盯它。
                        var changed = new List<PlcTest.View.Support.MonitorItem>
                        {
                            new PlcTest.View.Support.MonitorItem(
                                "D300", PlcTest.View.Support.AddressValueKind.Word, 24),
                        };
                        view.Rebuild(changed);
                        rebuild = view.RegionCount == 1
                            && view.GetRegion(0).Item.AddressText == "D300"
                            && view.GetRegion(0).RowCount == 2;

                        detail = DescribeControlTree(view);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("详情页：两个控件无参构造可实例化且不抛",
                error == null, error != null ? error.Message : "");
            Check("详情页：顶层为选项条 + 区块容器", surface, detail);
            Check("详情页：两个条目生成两块且地址、位/字正确", regions, detail);
            Check("详情页：50 个字排成 5 行 × 12 列", wordLayout, detail);
            Check("详情页：20 个位排成 2 行 × 16 列", bitLayout, detail);
            Check("详情页：首末格子取到正确值", values, detail);
            Check("详情页：末行不满的格子留空", tailBlank, detail);
            Check("详情页：定位后选中序号跟随", focus, detail);
            Check("详情页：条目变化后二次重建不抛且内容更新", rebuild, detail);
            Check("详情页：块高度容得下表头 + 5 行数据", layoutHeight, detail);
            Check("详情页：容器有尺寸时块宽跟随容器", layoutWidth, detail);
            Check("详情页：清空后格子为空", cleared, detail);
        }

        /// <summary>
        /// 监视表按钮可用性：没有行时刷新/删除/开始一律置灰，加行后恢复；
        /// 停止自动刷新要抛事件，宿主据此清掉详情页的旧读数。
        /// </summary>
        private static void TestMonitorButtons()
        {
            Exception error = null;
            bool empty = false;
            bool afterAdd = false;
            bool stopEvent = false;
            bool locked = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var grid = new PlcTest.View.Controls.MonitorGrid())
                    {
                        grid.CreateControl();
                        var bar = grid.Controls["_bar"];
                        var remove = bar == null ? null : bar.Controls["_btnRemove"] as System.Windows.Forms.Button;
                        var refresh = bar == null ? null : bar.Controls["_btnRefresh"] as System.Windows.Forms.Button;
                        var pause = bar == null ? null : bar.Controls["_btnPause"] as System.Windows.Forms.Button;
                        var add = bar == null ? null : bar.Controls["_btnAdd"] as System.Windows.Forms.Button;

                        empty = remove != null && !remove.Enabled
                            && refresh != null && !refresh.Enabled
                            && pause != null && !pause.Enabled;

                        bool? last = null;
                        grid.AutoRefreshChanged += running => last = running;

                        grid.AddRow("D0", PlcTest.View.Support.AddressValueKind.Word, 1);
                        afterAdd = remove != null && remove.Enabled
                            && refresh != null && refresh.Enabled
                            && pause != null && pause.Enabled;

                        grid.ToggleAutoRefresh();
                        bool started = grid.IsAutoRefresh;

                        // 防呆：刷新期间表格只读、加删按钮置灰，避免边刷边改导致
                        // 表格行与详情页区块错位
                        locked = grid.IsGridReadOnly
                            && add != null && !add.Enabled
                            && remove != null && !remove.Enabled;

                        grid.ToggleAutoRefresh();
                        stopEvent = started && !grid.IsAutoRefresh && last == false
                            && !grid.IsGridReadOnly;

                        detail = DescribeControlTree(grid);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("监视表：无行时刷新/删除/开始置灰", error == null && empty,
                error != null ? error.Message : detail);
            Check("监视表：加行后按钮恢复可用", afterAdd, detail);
            Check("监视表：停止自动刷新会抛事件", stopEvent, detail);
            Check("监视表：开始刷新后表格只读且加/删置灰", locked, detail);
        }

        private static void TestMonitorGrid()
        {
            Exception error = null;
            bool bitsOk = false;
            bool wordsOk = false;
            bool invalidOk = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var client = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
                    using (var grid = new PlcTest.View.Controls.MonitorGrid())
                    {
                        grid.Capability = ProtocolCapability.FromClient(client, ProtocolType.MelsecMc3EBinary);
                        grid.Reader = address =>
                        {
                            if (address.IsBit)
                            {
                                return PlcTest.View.Support.MonitorReadResult.OfBits(
                                    Enumerable.Repeat(true, address.Length).ToArray());
                            }
                            return PlcTest.View.Support.MonitorReadResult.OfWords(
                                Enumerable.Range(1, address.Length).Select(i => (short)(i * 10)).ToArray());
                        };

                        grid.AddRow("M0", AddressValueKind.Bit, 3);
                        grid.AddRow("D10", AddressValueKind.Word, 2);
                        grid.AddRow("CIO5", AddressValueKind.Bit, 1);
                        grid.PollOnce();

                        bitsOk = grid.RowCount == 3
                            && grid.GetCellText(0, PlcTest.View.Controls.MonitorGrid.ValueColumn) == "111"
                            && grid.GetCellText(0, PlcTest.View.Controls.MonitorGrid.StatusColumn) == "OK";

                        wordsOk = grid.GetCellText(1, PlcTest.View.Controls.MonitorGrid.ValueColumn) == "10, 20";

                        string badStatus = grid.GetCellText(2, PlcTest.View.Controls.MonitorGrid.StatusColumn);
                        invalidOk = badStatus != null && badStatus.Contains("不支持");

                        detail = "值=" + grid.GetCellText(0, PlcTest.View.Controls.MonitorGrid.ValueColumn)
                            + " 状态=" + badStatus;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("监视列表：位行显示 0/1", error == null && bitsOk, error != null ? error.Message : detail);
            Check("监视列表：字行显示十进制", error == null && wordsOk, error != null ? error.Message : detail);
            Check("监视列表：不支持的区域在状态列报错", error == null && invalidOk,
                error != null ? error.Message : detail);
        }

        /// <summary>
        /// 工作台窗体：能构建、软元件列表与能力一致、选中软元件会回填地址。
        /// </summary>
        private static void TestWorkspaceForm()
        {
            Exception error = null;
            string title = null;
            int areaCount = 0;
            string firstAddress = null;
            string afterPick = null;
            bool wordKind = false;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var client = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
                    var capability = ProtocolCapability.FromClient(client, ProtocolType.MelsecMc3EBinary);
                    using (var form = new PlcTest.View.Forms.PlcWorkspaceForm(
                        client, ProtocolType.MelsecMc3EBinary, "192.168.1.10:5000"))
                    {
                        form.CreateControl();
                        title = form.Text;

                        var list = (System.Windows.Forms.ListBox)typeof(PlcTest.View.Forms.PlcWorkspaceForm)
                            .GetField("_lstAreas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        areaCount = list.Items.Count;

                        var panel = (PlcTest.View.Controls.AddressInputPanel)typeof(PlcTest.View.Forms.PlcWorkspaceForm)
                            .GetField("_addressPanel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        firstAddress = panel.AddressText;

                        // 选中 D 区：地址应回填成 D0，且方式自动变成按字
                        int dIndex = -1;
                        for (int i = 0; i < capability.Areas.Count; i++)
                        {
                            if (capability.Areas[i].Area == MemoryArea.D) { dIndex = i; break; }
                        }
                        list.SelectedIndex = dIndex;
                        afterPick = panel.AddressText;
                        wordKind = panel.Kind == AddressValueKind.Word;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("工作台：标题带协议与连接参数",
                error == null && title != null && title.Contains("三菱 MC 3E Binary") && title.Contains("192.168.1.10:5000"),
                error != null ? error.Message : title);
            Check("工作台：软元件列表与能力快照一致", error == null && areaCount == 28, areaCount.ToString());
            Check("工作台：默认回填首个软元件", error == null && firstAddress == "SM0", firstAddress);
            Check("工作台：选中 D 区回填 D0 且按字",
                error == null && afterPick == "D0" && wordKind,
                (afterPick ?? "<null>") + " / " + wordKind);
        }

        /// <summary>
        /// 服务端工作台：初始化区间后地址进入模拟表，清零只置 0（地址保留），随机填充能改值。
        /// 这条链路把「界面按钮 → IRegisterTable / IPlcServer」走一遍，避免只在窗体里对着接口空转。
        /// </summary>
        private static void TestServerWorkspaceForm()
        {
            Exception error = null;
            string title = null;
            int areaCount = 0;
            int registerCount = -1;
            short afterWrite = -1;
            short afterReset = -1;
            bool randomChanged = false;
            int easyAreaCount = -1;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var comm = new LoopbackServerCommunication();
                    var server = new MelsecPlcServer(comm, new MelsecMc3EBinaryServerProtocol());
                    server.OpenServer();

                    using (var form = new PlcTest.View.Forms.PlcServerWorkspaceForm(
                        server, ProtocolType.MelsecMc3EBinary, "127.0.0.1:5000"))
                    {
                        // 必须真正 Show 出来：Button.PerformClick 在控件不可见时不会触发 Click
                        form.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                        form.Location = new System.Drawing.Point(-3000, -3000);
                        form.ShowInTaskbar = false;
                        form.Show();
                        title = form.Text;

                        var list = (System.Windows.Forms.ListBox)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_lstAreas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        areaCount = list.Items.Count;

                        var panel = (PlcTest.View.Controls.AddressInputPanel)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_addressPanel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        panel.SetAddress("D100");
                        panel.Length = 10;

                        System.Reflection.FieldInfo initField = typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_btnInit", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        ((System.Windows.Forms.Button)initField.GetValue(form)).PerformClick();
                        registerCount = server.GetRegisterCount(MemoryArea.D);

                        // 写一个值，再用「全部清零」验证只置 0、地址还在
                        server.WriteWord(PlcAddress.Word(MemoryArea.D, 100), 123);
                        afterWrite = server.ReadWord(PlcAddress.Word(MemoryArea.D, 100)).Data;

                        var resetAll = (System.Windows.Forms.Button)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_btnResetAll", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        resetAll.PerformClick();
                        afterReset = server.ReadWord(PlcAddress.Word(MemoryArea.D, 100)).Data;

                        var random = (System.Windows.Forms.Button)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_btnRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        random.PerformClick();
                        for (int i = 100; i < 110; i++)
                        {
                            if (server.ReadWord(PlcAddress.Word(MemoryArea.D, i)).Data != 0)
                            {
                                randomChanged = true;
                                break;
                            }
                        }

                        detail = "寄存器=" + registerCount + " 写后=" + afterWrite + " 清零后=" + afterReset;
                    }

                    server.CloseServer();

                    // 汇川 Easy 机型：软元件少一半，列表必须跟着少（不是把 32 个枚举全列出来）
                    var easyServer = new PlcServerBuilder().UseTcp("127.0.0.1", 15998)
                        .UseInovanceModbusTcp(InovanceCpuModel.Easy).Build();
                    using (var easyForm = new PlcTest.View.Forms.PlcServerWorkspaceForm(
                        easyServer, ProtocolType.InovanceModbusTcp, "127.0.0.1:15998"))
                    {
                        easyForm.CreateControl();
                        var easyList = (System.Windows.Forms.ListBox)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_lstAreas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(easyForm);
                        easyAreaCount = easyList.Items.Count;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("服务端工作台：标题带协议与监听地址",
                error == null && title != null && title.Contains("三菱 MC 3E Binary") && title.Contains("127.0.0.1:5000"),
                error != null ? error.Message : title);
            Check("服务端工作台：软元件列表与能力快照一致", error == null && areaCount == 28, areaCount.ToString());
            Check("服务端工作台：初始化区间注册了 10 个地址", error == null && registerCount == 10,
                error != null ? error.Message : detail);
            Check("服务端工作台：写入后能读回", error == null && afterWrite == 123,
                error != null ? error.Message : detail);
            Check("服务端工作台：全部清零只置 0、地址保留",
                error == null && afterReset == 0 && registerCount == 10, detail);
            Check("服务端工作台：随机填充改变了值", error == null && randomChanged, detail);
            Check("服务端工作台：汇川 Easy 只列 7 个软元件",
                error == null && easyAreaCount == 7, easyAreaCount.ToString());
        }

        private static int CaptureServerWorkspace()
        {
            Exception error = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    var comm = new LoopbackServerCommunication();
                    var server = new MelsecPlcServer(comm, new MelsecMc3EBinaryServerProtocol());
                    server.OpenServer();

                    using (var form = new PlcTest.View.Forms.PlcServerWorkspaceForm(
                        server, ProtocolType.MelsecMc3EBinary, "127.0.0.1:5000"))
                    {
                        form.Show();

                        var panel = (PlcTest.View.Controls.AddressInputPanel)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_addressPanel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        panel.SetAddress("D100");
                        panel.Length = 16;

                        var init = (System.Windows.Forms.Button)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_btnInit", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        init.PerformClick();

                        var random = (System.Windows.Forms.Button)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_btnRandom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        random.PerformClick();

                        var monitor = (PlcTest.View.Controls.MonitorGrid)typeof(PlcTest.View.Forms.PlcServerWorkspaceForm)
                            .GetField("_monitor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        monitor.AddRow("D100", AddressValueKind.Word, 8);

                        monitor.PollOnce();

                        System.Windows.Forms.Application.DoEvents();
                        using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "server-workspace-preview.png"),
                                System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }

                    server.CloseServer();
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            Console.WriteLine(error == null ? "preview saved" : error.ToString());
            return error == null ? 0 : 1;
        }

        /// <summary>
        /// 选项登记表：哪些协议有可配项、默认值、范围校验、描述文本。
        /// </summary>
        private static void TestProtocolOptionCatalog()
        {
            IReadOnlyList<ProtocolOption> inovance = ProtocolOptionCatalog.ForClient(ProtocolType.InovanceModbusTcp);
            Check("选项登记：汇川客户端 2 项", inovance.Count == 2, inovance.Count.ToString());
            Check("选项登记：汇川键为 CpuModel / DataFormat",
                inovance.Any(o => o.Key == "CpuModel") && inovance.Any(o => o.Key == "DataFormat"), "");
            Check("选项登记：汇川默认 H3U + CDAB",
                Equals(inovance.First(o => o.Key == "CpuModel").DefaultValue, InovanceCpuModel.H3U)
                && Equals(inovance.First(o => o.Key == "DataFormat").DefaultValue, DataFormat.CDAB), "");

            Check("选项登记：三菱 3E 有网络号与站号",
                ProtocolOptionCatalog.ForClient(ProtocolType.MelsecMc3EBinary).Count == 2, "");
            Check("选项登记：三菱 1E 无选项（帧里没有这两个字段）",
                ProtocolOptionCatalog.ForClient(ProtocolType.MelsecMc1EBinary).Count == 0, "");
            Check("选项登记：西门子有机架/槽号/PDU 三项",
                ProtocolOptionCatalog.ForClient(ProtocolType.SiemensS71200).Count == 3, "");
            Check("选项登记：欧姆龙 3 项（字节序 + 网络号 + 单元号）",
                ProtocolOptionCatalog.ForClient(ProtocolType.OmronFinsTcp).Count == 3, "");
            Check("选项登记：汇川服务端只有机型",
                ProtocolOptionCatalog.ForServer(ProtocolType.InovanceModbusTcp).Count == 1, "");
            Check("选项登记：三菱服务端没有选项",
                ProtocolOptionCatalog.ForServer(ProtocolType.MelsecMc3EBinary).Count == 0, "");

            ProtocolOption rack = ProtocolOptionCatalog.ForClient(ProtocolType.SiemensS71200)
                .First(o => o.Key == "Rack");
            string error;
            Check("选项校验：机架号 8 越界被拒",
                !rack.TryAccept(8, out error) && error.Contains("超出范围"), error);
            Check("选项校验：机架号 3 通过", rack.TryAccept(3, out error), error);

            ProtocolOption cpu = inovance.First(o => o.Key == "CpuModel");
            Check("选项校验：机型只认枚举实例",
                cpu.TryAccept(InovanceCpuModel.Easy, out error)
                && !cpu.TryAccept("H3U", out error), error);

            ProtocolOptions values = new ProtocolOptions()
                .Set("CpuModel", InovanceCpuModel.Easy)
                .Set("DataFormat", DataFormat.BADC);
            Check("选项描述：按登记表拼成中文",
                values.Describe(inovance) == "机型=Easy · 字节序=BADC", values.Describe(inovance));

            Check("选项默认值：按登记表生成",
                ProtocolOptionCatalog.CreateDefaults(inovance).GetValue("DataFormat", DataFormat.ABCD) == DataFormat.CDAB, "");
        }

        /// <summary>
        /// 选项真正到达协议：机型影响软元件表、字节序影响解码配置、机架槽号进 COTP 帧。
        /// 这几条是 P4 的核心——只验证「值存进了字典」等于没验证。
        /// </summary>
        private static void TestProtocolOptionsApply()
        {
            ProtocolOptions easy = new ProtocolOptions()
                .Set("CpuModel", InovanceCpuModel.Easy)
                .Set("DataFormat", DataFormat.BADC);

            IPlcClient client = new PlcClientBuilder()
                .UseTcp("127.0.0.1", 502)
                .UseProtocol(ProtocolType.InovanceModbusTcp)
                .UseOptions(easy)
                .Build();

            Check("选项生效：汇川 Easy 只声明 7 个软元件",
                client.GetSupportedAreas().Count == 7,
                string.Join(",", client.GetSupportedAreas().Select(a => a.ToString())));

            var communication = client as CommunicationPlcClient;
            Check("选项生效：字节序写进协议",
                communication != null
                && ((IDataFormatConfigurable)communication.Protocol).DataFormat == DataFormat.BADC, "");

            // 先选项后协议，结果必须一样（Build 里统一应用，顺序无关）
            IPlcClient reversed = new PlcClientBuilder()
                .UseTcp("127.0.0.1", 502)
                .UseOptions(easy)
                .UseProtocol(ProtocolType.InovanceModbusTcp)
                .Build();
            Check("选项生效：与 UseProtocol 顺序无关",
                reversed.GetSupportedAreas().Count == 7, reversed.GetSupportedAreas().Count.ToString());

            // 西门子：机架/槽号进 COTP 目标 TSAP
            var s7 = new SiemensS71200ClientProtocol();
            s7.ApplyOptions(new ProtocolOptions().Set("Slot", 2));
            Check("选项生效：槽号 2 写进 COTP", s7.BuildCotpConnectRequest()[18] == 0x02,
                "0x" + s7.BuildCotpConnectRequest()[18].ToString("X2"));

            s7.ApplyOptions(new ProtocolOptions().Set("Rack", 1).Set("Slot", 0));
            Check("选项生效：机架 1 占高 3 位",
                s7.BuildCotpConnectRequest()[18] == 0x20,
                "0x" + s7.BuildCotpConnectRequest()[18].ToString("X2"));

            s7.ApplyOptions(new ProtocolOptions().Set("Rack", 99).Set("Slot", 99));
            Check("选项生效：越界值被夹到协议范围", s7.Rack == 7 && s7.Slot == 31,
                s7.Rack + "/" + s7.Slot);

            // 欧姆龙：目标网络号 / 单元号
            var omron = new OmronFinsTcpClientProtocol();
            omron.ApplyOptions(new ProtocolOptions().Set("TargetNetwork", 1).Set("TargetUnit", 2));
            Check("选项生效：FINS 网络号与单元号", omron.Dna == 1 && omron.Da2 == 2,
                omron.Dna + "/" + omron.Da2);

            // 服务端：机型同样生效
            IPlcServer server = new PlcServerBuilder()
                .UseTcp("127.0.0.1", 502)
                .UseProtocol(ProtocolType.InovanceModbusTcp)
                .UseOptions(new ProtocolOptions().Set("CpuModel", InovanceCpuModel.Easy))
                .Build();
            Check("选项生效：服务端机型影响软元件表",
                server.GetSupportedAreas().Count == 7, server.GetSupportedAreas().Count.ToString());
        }

        /// <summary>
        /// 设置对话框：切换协议时选项区跟着重建，选值后 Options 能取到；无选项的协议整块隐藏。
        /// </summary>
        private static void TestConnectSettingsFormOptions()
        {
            Exception error = null;
            int inovanceDefaultAreas = -1;
            bool defaultCpu = false;
            bool changedCpu = false;
            bool melsecEmpty = false;
            bool heightGrew = false;
            string heightDetail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var dialog = new PlcTest.View.Forms.ConnectSettingsForm(false))
                    {
                        dialog.CreateControl();

                        var protocolField = typeof(PlcTest.View.Forms.ConnectSettingsForm)
                            .GetField("_cmbProtocol", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        var protocolCombo = (System.Windows.Forms.ComboBox)protocolField.GetValue(dialog);

                        int inovanceIndex = IndexOfComboText(protocolCombo, "汇川 Modbus TCP");
                        protocolCombo.SelectedIndex = inovanceIndex;

                        defaultCpu = Equals(dialog.Options.GetValue("CpuModel", InovanceCpuModel.Easy),
                            InovanceCpuModel.H3U);
                        inovanceDefaultAreas = dialog.Options.Count;
                        heightGrew = dialog.ClientSize.Height > 200;
                        heightDetail = dialog.ClientSize.Height.ToString();

                        // 把机型下拉切到 Easy，Options 应立刻反映
                        var editorsField = typeof(PlcTest.View.Forms.ConnectSettingsForm)
                            .GetField("_editors", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        var editors = (System.Collections.IList)editorsField.GetValue(dialog);
                        object first = editors[0];
                        var editorProperty = first.GetType().GetProperty("Editor");
                        var cpuCombo = (System.Windows.Forms.ComboBox)editorProperty.GetValue(first, null);
                        cpuCombo.SelectedIndex = 1;

                        changedCpu = Equals(dialog.Options.GetValue("CpuModel", InovanceCpuModel.H3U),
                            InovanceCpuModel.Easy);

                        // 切到三菱 1E：帧里没有网络号/站号，没有可配项，选项区应隐藏并让对话框缩回
                        protocolCombo.SelectedIndex = IndexOfComboText(protocolCombo, "三菱 MC 1E Binary");
                        melsecEmpty = dialog.Options.Count == 0 && dialog.ClientSize.Height < 200;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("连接对话框：汇川默认 2 个选项", error == null && inovanceDefaultAreas == 2,
                error != null ? error.Message : inovanceDefaultAreas.ToString());
            Check("连接对话框：默认机型为 H3U", defaultCpu, "");
            Check("连接对话框：选项区撑高对话框", heightGrew, heightDetail);
            Check("连接对话框：切换机型后取值跟着变", changedCpu, "");
            Check("连接对话框：三菱 1E 无选项且高度回落", melsecEmpty, "");
        }

        /// <summary>按显示文本找下拉项，找不到返回 -1。</summary>
        private static int IndexOfComboText(System.Windows.Forms.ComboBox combo, string text)
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (Convert.ToString(combo.Items[i]).IndexOf(text, StringComparison.Ordinal) >= 0)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// 选项真的写进了帧：三菱网络号/站号落在帧头指定字节，S7 申请的 PDU 长度落在 Setup 参数尾部。
        /// 这类断言比"属性被赋值了"更有价值——拼包时读错了字段，只有逐字节核对才发现。
        /// </summary>
        private static void TestProtocolOptionFrames()
        {
            ProtocolOptions net = new ProtocolOptions()
                .Set("NetworkNumber", 1)
                .Set("StationNumber", 2);

            byte[] body = new byte[] { 0x01, 0x04, 0x00, 0x00, 0x00, 0x0A };

            var m3e = new MelsecMc3EBinaryClientProtocol();
            m3e.ApplyOptions(net);
            byte[] f3e = m3e.BuildCompletePack(body);
            Check("选项进帧：3E 二进制网络号[2]/站号[6]",
                f3e[2] == 1 && f3e[6] == 2, f3e[2] + "/" + f3e[6]);

            var m4e = new MelsecMc4EBinaryClientProtocol();
            m4e.ApplyOptions(net);
            byte[] f4e = m4e.BuildCompletePack(body);
            Check("选项进帧：4E 二进制网络号[6]/站号[10]",
                f4e[6] == 1 && f4e[10] == 2, f4e[6] + "/" + f4e[10]);

            var m3ea = new MelsecMc3EAsciiClientProtocol();
            m3ea.ApplyOptions(net);
            byte[] f3ea = m3ea.BuildCompletePack(new byte[] { 0x30, 0x31, 0x30, 0x34, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0x30, 0x41 });
            Check("选项进帧：3E ASCII 网络号与站号为两位十六进制",
                f3ea[4] == 0x30 && f3ea[5] == 0x31 && f3ea[12] == 0x30 && f3ea[13] == 0x32,
                Encoding.ASCII.GetString(f3ea, 4, 2) + "/" + Encoding.ASCII.GetString(f3ea, 12, 2));

            var clamp = new MelsecMc3EBinaryClientProtocol();
            clamp.ApplyOptions(new ProtocolOptions().Set("NetworkNumber", 300));
            Check("选项进帧：网络号越界被夹到 255", clamp.NetworkNumber == 255, clamp.NetworkNumber.ToString());

            // S7：默认 960，改成 480 后 Setup 参数尾两个字节应变为 0x01E0
            var s7 = new SiemensS71200ClientProtocol();
            byte[] setupDefault = s7.BuildSetupCommunicationRequest();
            Check("选项进帧：S7 默认申请 PDU 960",
                setupDefault[23] == 0x03 && setupDefault[24] == 0xC0,
                setupDefault[23].ToString("X2") + setupDefault[24].ToString("X2"));

            s7.ApplyOptions(new ProtocolOptions().Set("PduLength", 480));
            byte[] setup480 = s7.BuildSetupCommunicationRequest();
            Check("选项进帧：S7 申请 PDU 480",
                setup480[23] == 0x01 && setup480[24] == 0xE0,
                setup480[23].ToString("X2") + setup480[24].ToString("X2"));

            // 工作台状态条要显示当前生效的选项（这里顺带验证 STA 下能构建）
            Exception error = null;
            string status = null;
            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    IPlcClient client = new PlcClientBuilder()
                        .UseTcp("127.0.0.1", 502)
                        .UseProtocol(ProtocolType.InovanceModbusTcp)
                        .UseOptions(new ProtocolOptions().Set("CpuModel", InovanceCpuModel.Easy))
                        .Build();

                    using (var form = new PlcTest.View.Forms.PlcWorkspaceForm(
                        client, ProtocolType.InovanceModbusTcp, "127.0.0.1:502",
                        new ProtocolOptions().Set("CpuModel", InovanceCpuModel.Easy)))
                    {
                        var lab = (System.Windows.Forms.Label)typeof(PlcTest.View.Forms.PlcWorkspaceForm)
                            .GetField("_labStatus", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                            .GetValue(form);
                        status = lab.Text;
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("选项显示：工作台状态条带出生效的机型",
                error == null && status != null && status.Contains("机型=Easy"),
                error != null ? error.Message : status);
        }

        /// <summary>
        /// 设计器可见性代理测试：Designer 打开时的动作就是「用无参构造实例化 + 遍历控件树」，
        /// 这里照做一遍，并核对控件树的结构与个数。转设计器后如果谁把控件又挪回代码里、
        /// 或漏了 Controls.Add，这条会立刻红。
        /// </summary>
        private static void TestFrameLogViewDesignerSurface()
        {
            Exception error = null;
            bool topLevel = false;
            bool toolbar = false;
            bool logBox = false;
            bool defaults = false;
            string tree = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var view = new PlcTest.View.Controls.FrameLogView())
                    {
                        view.CreateControl();

                        var bar = view.Controls["_bar"];
                        var box = view.Controls["_box"] as System.Windows.Forms.RichTextBox;

                        topLevel = view.Controls.Count == 2;
                        toolbar = bar != null && bar.Controls.Count == 4;
                        logBox = box != null
                            && box.ReadOnly
                            && box.Dock == System.Windows.Forms.DockStyle.Fill
                            && box.WordWrap == false;
                        defaults = view.MaxLines == 500;

                        tree = DescribeControlTree(view);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("设计器可见：FrameLogView 顶层为工具栏 + 日志框",
                error == null && topLevel, error != null ? error.Message : tree);
            Check("设计器可见：工具栏挂 4 个控件", error == null && toolbar, tree);
            Check("设计器可见：日志框只读、填满、不换行", error == null && logBox, tree);
            Check("设计器可见：运行期默认值仍生效（MaxLines=500）", error == null && defaults, "");
        }

        /// <summary>
        /// 递归拼出控件树（类型名[Name]），用于失败时一眼看出少了谁。
        /// </summary>
        private static string DescribeControlTree(System.Windows.Forms.Control root)
        {
            var builder = new System.Text.StringBuilder();
            AppendTree(builder, root, 0);
            return builder.ToString();
        }

        private static void AppendTree(System.Text.StringBuilder builder, System.Windows.Forms.Control control, int depth)
        {
            builder.Append(new string(' ', depth * 2))
                .Append(control.GetType().Name)
                .Append('[').Append(control.Name).Append(']');

            if (depth < 3)
            {
                builder.AppendLine();
                foreach (System.Windows.Forms.Control child in control.Controls)
                {
                    AppendTree(builder, child, depth + 1);
                }
            }
            else
            {
                builder.Append(" …");
            }
        }

        /// <summary>
        /// 监视网格的设计器可见性：工具栏 6 个控件、表格 5 列（含「方式」下拉的两项）、
        /// 状态列自适应填满。列定义搬进 Designer 后，这里保证运行时结构与设计器看到的一致。
        /// </summary>
        private static void TestMonitorGridDesignerSurface()
        {
            Exception error = null;
            bool topLevel = false;
            bool toolbar = false;
            bool columns = false;
            bool period = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var grid = new PlcTest.View.Controls.MonitorGrid())
                    {
                        grid.CreateControl();

                        var bar = grid.Controls["_bar"];
                        var view = grid.Controls["_grid"] as System.Windows.Forms.DataGridView;

                        topLevel = grid.Controls.Count == 2;
                        toolbar = bar != null && bar.Controls.Count == 6;

                        var kind = view == null ? null : view.Columns[1] as System.Windows.Forms.DataGridViewComboBoxColumn;
                        columns = view != null
                            && view.Columns.Count == 5
                            && view.Columns[0].HeaderText == "地址"
                            && view.Columns[1].HeaderText == "方式"
                            && view.Columns[2].HeaderText == "长度"
                            && view.Columns[3].HeaderText == "值"
                            && view.Columns[4].HeaderText == "状态"
                            && view.Columns[3].ReadOnly
                            && view.Columns[4].AutoSizeMode == System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill
                            && kind != null && kind.Items.Count == 2;

                        period = !grid.IsAutoRefresh && grid.Period == 500;

                        detail = DescribeControlTree(grid);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("设计器可见：MonitorGrid 顶层为工具栏 + 表格",
                error == null && topLevel, error != null ? error.Message : detail);
            Check("设计器可见：监视工具栏 6 个控件", error == null && toolbar, detail);
            Check("设计器可见：表格 5 列且「方式」下拉含位/字",
                error == null && columns, detail);
            Check("设计器可见：周期默认 500 且未自动刷新", error == null && period, detail);
        }

        /// <summary>
        /// 地址输入栏的设计器可见性：五组「标签 + 控件」加一行提示 = 11 个控件都在流式布局里，
        /// 且顺序与设计器一致（地址→区域→偏移→长度→方式→提示）。
        /// </summary>
        private static void TestAddressInputDesignerSurface()
        {
            Exception error = null;
            bool topLevel = false;
            bool order = false;
            bool hint = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var panel = new PlcTest.View.Controls.AddressInputPanel())
                    {
                        panel.CreateControl();
                        var flow = panel.Controls["_flow"];

                        topLevel = panel.Controls.Count == 1 && flow != null && flow.Controls.Count == 11;
                        order = flow != null
                            && flow.Controls[0].Name == "_labAddress"
                            && flow.Controls[1].Name == "_tbAddress"
                            && flow.Controls[2].Name == "_labArea"
                            && flow.Controls[3].Name == "_cmbArea"
                            && flow.Controls[4].Name == "_labOffset"
                            && flow.Controls[5].Name == "_tbOffset"
                            && flow.Controls[6].Name == "_labLength"
                            && flow.Controls[7].Name == "_tbLength"
                            && flow.Controls[8].Name == "_labKind"
                            && flow.Controls[9].Name == "_cmbKind"
                            && flow.Controls[10].Name == "_labHint";
                        hint = flow != null && flow.Controls[10] is System.Windows.Forms.Label;

                        detail = DescribeControlTree(panel);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("设计器可见：AddressInputPanel 只有一个流式容器且挂 11 个控件",
                error == null && topLevel, error != null ? error.Message : detail);
            Check("设计器可见：字段顺序为 地址/区域/偏移/长度/方式/提示",
                error == null && order, detail);
            Check("设计器可见：提示行是 Label", error == null && hint, detail);
        }

        /// <summary>
        /// 工作台窗体的设计器可见性：**用无参构造**实例化（设计器就是这么做的），
        /// 遍历控件树核对骨架，并确认没有客户端时也不会抛——这正是设计器打开时的动作。
        /// </summary>
        private static void TestWorkspaceFormDesignerSurface()
        {
            Exception error = null;
            bool root = false;
            bool middle = false;
            bool tabs = false;
            bool singlePage = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var form = new PlcTest.View.Forms.PlcWorkspaceForm())
                    {
                        form.CreateControl();

                        var rootPanel = form.Controls["_root"] as System.Windows.Forms.TableLayoutPanel;
                        var split = rootPanel == null ? null : rootPanel.Controls["_middle"] as System.Windows.Forms.SplitContainer;
                        var tabControl = split == null ? null : split.Panel2.Controls["_tabs"] as System.Windows.Forms.TabControl;

                        root = form.Controls.Count == 1
                            && rootPanel != null
                            && rootPanel.RowCount == 3
                            && rootPanel.Controls.Count == 3;
                        middle = split != null
                            && split.Panel1.Controls["_leftHost"] != null
                            && split.Panel1.Controls["_leftHost"].Controls["_lstAreas"] != null;
                        tabs = tabControl != null
                            && tabControl.TabPages.Count == 3
                            && tabControl.TabPages[0].Text == "监视"
                            && tabControl.TabPages[1].Text == "详情"
                            && tabControl.TabPages[2].Text == "单次读写";
                        singlePage = tabControl != null
                            && tabControl.TabPages[2].Controls["_singleLayout"] != null
                            && tabControl.TabPages[2].Controls["_singleLayout"].Controls.Count == 4;

                        detail = DescribeControlTree(form);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("设计器可见：工作台无参构造可实例化且不抛（无客户端）",
                error == null, error != null ? error.Message : "");
            Check("设计器可见：根布局为 3 行（状态/中部/报文）", root, detail);
            Check("设计器可见：左侧列表挂在分栏 Panel1", middle, detail);
            Check("设计器可见：三个页签为「监视 / 详情 / 单次读写」", tabs, detail);
            Check("设计器可见：单次读写页 4 行布局", singlePage, detail);
        }

        /// <summary>
        /// 服务端工作台的设计器可见性：无参构造可实例化、根布局 4 行（多一条地址栏）、
        /// 寄存器工具条 6 个控件、单次读写页 3 行。
        /// </summary>
        private static void TestServerWorkspaceDesignerSurface()
        {
            Exception error = null;
            bool root = false;
            bool registerBar = false;
            bool tabs = false;
            bool singlePage = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var form = new PlcTest.View.Forms.PlcServerWorkspaceForm())
                    {
                        form.CreateControl();

                        var rootPanel = form.Controls["_root"] as System.Windows.Forms.TableLayoutPanel;
                        var split = rootPanel == null ? null : rootPanel.Controls["_middle"] as System.Windows.Forms.SplitContainer;
                        var tabControl = split == null ? null : split.Panel2.Controls["_tabs"] as System.Windows.Forms.TabControl;

                        root = rootPanel != null && rootPanel.RowCount == 4 && rootPanel.Controls.Count == 4;
                        registerBar = tabControl != null
                            && tabControl.TabPages[0].Controls["_registerLayout"] != null
                            && tabControl.TabPages[0].Controls["_registerLayout"].Controls["_registerBar"] != null
                            && tabControl.TabPages[0].Controls["_registerLayout"].Controls["_registerBar"].Controls.Count == 6;
                        tabs = tabControl != null
                            && tabControl.TabPages.Count == 3
                            && tabControl.TabPages[0].Text == "模拟寄存器"
                            && tabControl.TabPages[1].Text == "详情"
                            && tabControl.TabPages[2].Text == "单次读写";
                        singlePage = tabControl != null
                            && tabControl.TabPages[2].Controls["_singleLayout"] != null
                            && tabControl.TabPages[2].Controls["_singleLayout"].Controls.Count == 3;

                        detail = DescribeControlTree(form);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("设计器可见：服务端工作台无参构造可实例化且不抛",
                error == null, error != null ? error.Message : "");
            Check("设计器可见：根布局 4 行（状态/地址/中部/报文）", root, detail);
            Check("设计器可见：寄存器工具条 6 个控件", registerBar, detail);
            Check("设计器可见：三个页签为「模拟寄存器 / 详情 / 单次读写」", tabs, detail);
            Check("设计器可见：服务端单次读写页 3 行", singlePage, detail);
        }

        /// <summary>
        /// 窗体外框：一律固定尺寸，不给拖动、不给最大化/最小化。
        /// 断言写的是「不可调整」这个语义（Sizable / SizableToolWindow 之外都算），
        /// 所以 MainForm 用 Fixed3D、工作台用 FixedSingle 都能通过，以后换边框样式不会被误判。
        /// </summary>
        private static void TestFixedWindowChrome()
        {
            Exception error = null;
            bool mainFixed = false;
            bool clientFixed = false;
            bool serverFixed = false;
            bool dialogFixed = false;
            string detail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    using (var form = new PlcTest.View.Forms.MainForm())
                    {
                        mainFixed = IsFixedChrome(form);
                        detail = DescribeChrome("主窗体", form);
                    }
                    using (var form = new PlcTest.View.Forms.PlcWorkspaceForm())
                    {
                        clientFixed = IsFixedChrome(form);
                        detail += " | " + DescribeChrome("客户端工作台", form);
                    }
                    using (var form = new PlcTest.View.Forms.PlcServerWorkspaceForm())
                    {
                        serverFixed = IsFixedChrome(form);
                        detail += " | " + DescribeChrome("服务端工作台", form);
                    }
                    using (var form = new PlcTest.View.Forms.ConnectSettingsForm(false))
                    {
                        dialogFixed = IsFixedChrome(form);
                        detail += " | " + DescribeChrome("连接对话框", form);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("窗体外框：主窗体固定尺寸且无最大化/最小化", error == null && mainFixed, detail);
            Check("窗体外框：客户端工作台固定尺寸且无最大化/最小化", error == null && clientFixed, detail);
            Check("窗体外框：服务端工作台固定尺寸且无最大化/最小化", error == null && serverFixed, detail);
            Check("窗体外框：连接对话框固定尺寸且无最大化/最小化", error == null && dialogFixed, detail);
        }

        /// <summary>
        /// 边框是否「不可调整」且两个按钮都禁用。按语义判断而不是比对具体枚举值：
        /// Sizable / SizableToolWindow 之外都不可拖动，这样换 FixedSingle 还是 Fixed3D 都不影响结论。
        /// </summary>
        private static bool IsFixedChrome(System.Windows.Forms.Form form)
        {
            System.Windows.Forms.FormBorderStyle style = form.FormBorderStyle;
            bool resizable = style == System.Windows.Forms.FormBorderStyle.Sizable
                || style == System.Windows.Forms.FormBorderStyle.SizableToolWindow;

            return !resizable && !form.MaximizeBox && !form.MinimizeBox;
        }

        /// <summary>失败时打印实际的外框属性，不用再回去翻 Designer。</summary>
        private static string DescribeChrome(string name, System.Windows.Forms.Form form)
        {
            return name + "[" + form.FormBorderStyle
                + " max=" + form.MaximizeBox
                + " min=" + form.MinimizeBox + "]";
        }

        private static string DescribeAddress(Result<PlcAddress> result)
        {
            return result.IsSuccess
                ? AddressTextParser.Format(result.Data)
                : "<" + result.Kind + "> " + result.ErrorMsg;
        }

        /// <summary>
        /// 结构化帧：旧字符串事件必须继续逐字一致（外部调用方与既有断言都依赖它），
        /// 新字段（方向、原始字节）才给报文视图用。
        /// </summary>
        private static void TestCommFrameText()
        {
            byte[] frame = new byte[] { 0x01, 0xFF, 0x0A };

            Check("帧文本：发送与重构前逐字一致",
                CommFrame.Send(frame).ToLogText() == "发送报文: 01-FF-0A",
                CommFrame.Send(frame).ToLogText());
            Check("帧文本：接收与重构前逐字一致",
                CommFrame.Receive(frame).ToLogText() == "接收报文: 01-FF-0A",
                CommFrame.Receive(frame).ToLogText());
            Check("帧文本：自定义说明保留原前缀写法",
                CommFrame.Receive(frame, "报文头不属于本协议，已丢弃").ToLogText()
                    == "报文头不属于本协议，已丢弃: 01-FF-0A",
                CommFrame.Receive(frame, "报文头不属于本协议，已丢弃").ToLogText());
            Check("帧文本：提示类原样输出",
                CommFrame.Note("服务端已启动").ToLogText() == "服务端已启动",
                CommFrame.Note("服务端已启动").ToLogText());

            CommFrame send = CommFrame.Send(frame);
            Check("帧对象：方向与字节", send.Direction == CommFrameDirection.Send
                && send.HasData && send.IsTraffic && send.Data.Length == 3, send.Direction.ToString());
            Check("帧对象：空格分隔的十六进制", send.HexSpaced == "01 FF 0A", send.HexSpaced);
            Check("帧对象：纯提示没有报文",
                !CommFrame.Note("x").HasData && !CommFrame.Note("x").IsTraffic, "");
            Check("帧对象：空报文不炸",
                CommFrame.Receive(null).ToLogText() == "接收报文",
                CommFrame.Receive(null).ToLogText());
        }

        /// <summary>
        /// 报文视图：方向着色靠 TX/RX 标记体现，行数裁剪、暂停补发、清空都在控件内部完成。
        /// </summary>
        private static void TestFrameLogView()
        {
            Exception error = null;
            bool appended = false;
            bool paused = false;
            bool flushed = false;
            bool trimmed = false;
            bool cleared = false;
            string sample = null;
            string trimDetail = null;

            var thread = new System.Threading.Thread(() =>
            {
                try
                {
                    // 必须挂到已显示的窗体上：RichTextBox 的着色与行裁剪都依赖窗口句柄，
                    // 光调 CreateControl() 拿不到子控件句柄（真实界面里它一直在窗体上，不会有这个问题）
                    using (var host = new System.Windows.Forms.Form())
                    using (var log = new PlcTest.View.Controls.FrameLogView())
                    {
                        host.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                        host.Location = new System.Drawing.Point(-3000, -3000);
                        host.ShowInTaskbar = false;
                        host.Controls.Add(log);
                        host.Show();
                        log.MaxLines = 5;

                        log.Append(CommFrame.Send(new byte[] { 0x50, 0x00, 0xFF }));
                        log.Append(CommFrame.Receive(new byte[] { 0xD0, 0x00, 0x00 }));
                        log.Append("服务端已启动");

                        sample = log.LogText;
                        appended = sample.Contains("TX")
                            && sample.Contains("50 00 FF")
                            && sample.Contains("RX")
                            && sample.Contains("服务端已启动")
                            // 视图自己不再拼「发送报文:」这种旧前缀，否则等于两套格式并存
                            && !sample.Contains("发送报文");

                        // 暂停：新日志不落到界面，恢复后按顺序补上
                        var toggle = typeof(PlcTest.View.Controls.FrameLogView).GetMethod(
                            "TogglePause", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        toggle.Invoke(log, null);
                        log.Append(CommFrame.Send(new byte[] { 0xAA, 0xBB }));
                        paused = log.IsPaused && !log.LogText.Contains("AA BB");

                        toggle.Invoke(log, null);
                        flushed = !log.IsPaused && log.LogText.Contains("AA BB");

                        // 行数上限：MaxLines=5，塞 12 行后只留最后 5 行
                        // 注意 RichTextBox.Text 的行分隔符是 \n（不是 \r\n），断言里统一规整再切
                        log.ClearLog();
                        for (int i = 0; i < 12; i++)
                        {
                            log.Append(CommFrame.Receive(new byte[] { (byte)i }));
                        }
                        string normalized = log.LogText.Replace("\r\n", "\n").Replace('\r', '\n');
                        string[] lines = normalized.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);

                        int rxCount = 0;
                        for (int i = 0, at = 0; (at = normalized.IndexOf("RX  ", at, StringComparison.Ordinal)) >= 0; i++)
                        {
                            rxCount++;
                            at += 4;
                        }

                        trimmed = lines.Length == 5
                            && rxCount == 5
                            && lines[0].EndsWith("07", StringComparison.Ordinal);
                        trimDetail = lines.Length + "行/" + rxCount + "RX/首行[" + (lines.Length > 0 ? lines[0] : "-") + "]";

                        log.ClearLog();
                        cleared = log.LogText.Length == 0;
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();

            Check("报文视图：构建并写入收发帧", error == null && appended,
                error != null ? error.Message : (sample ?? "<空>").Replace("\r\n", " | "));
            Check("报文视图：暂停时不写入界面", paused, "");
            Check("报文视图：恢复后补发暂停期间的日志", flushed, "");
            Check("报文视图：超过 MaxLines 从头部裁剪", trimmed,
                error != null ? error.Message : trimDetail);
            Check("报文视图：清空生效", cleared, "");
        }

        /// <summary>
        /// ProtocolType 枚举的完整性：新增协议时最容易漏的四处（元信息、软元件表、Builder、数值唯一）。
        /// 这些断言不依赖具体协议，加一个标签就必须在四处都补齐，漏一处这里就会红。
        /// </summary>
        private static void TestProtocolTypeCompleteness()
        {
            ProtocolType[] all = (ProtocolType[])Enum.GetValues(typeof(ProtocolType));

            // 1) 数值连续且唯一：显式赋值后如果复制粘贴漏改，会出现重复值
            int[] values = all.Select(p => (int)p).ToArray();
            Check("ProtocolType 共 10 个标签", all.Length == 10, all.Length.ToString());
            Check("ProtocolType 数值连续 0..N-1",
                values.SequenceEqual(Enumerable.Range(0, all.Length)),
                string.Join(",", values));

            // 2) 每个标签都有 ProtocolInfo，否则 GetProtocols 会直接跳过它（下拉框里永远看不到）
            List<string> missingInfo = all.Where(p => p.GetProtocolInfo() == null).Select(p => p.ToString()).ToList();
            Check("每个标签都标注了 ProtocolInfo", missingInfo.Count == 0, string.Join(",", missingInfo));

            // 3) 每个标签都能在软元件表里登记（漏登记时 GetAreas 会抛 NotSupportedException）
            List<string> missingAreas = new List<string>();
            foreach (ProtocolType protocol in all)
            {
                try
                {
                    if (DeviceAreaInfoProvider.GetAreas(protocol).Count == 0)
                    {
                        missingAreas.Add(protocol + "(空表)");
                    }
                }
                catch (NotSupportedException)
                {
                    missingAreas.Add(protocol.ToString());
                }
            }
            Check("每个标签都登记了软元件表", missingAreas.Count == 0, string.Join(",", missingAreas));

            // 4) 下拉框可选列表：逐项列出而不是只数个数——只数个数时，
            //    「漏了一个、多了一个」会互相抵消（本轮就差点因为西门子被关掉而误判通过）
            string clientTcp = JoinProtocolNames(ProtocolTypeExtensions.GetProtocols(CommunicationType.Tcp, false));
            string serverTcp = JoinProtocolNames(ProtocolTypeExtensions.GetProtocols(CommunicationType.Tcp, true));
            var clientSerial = ProtocolTypeExtensions.GetProtocols(CommunicationType.Serial, false).ToList();
            var serverSerial = ProtocolTypeExtensions.GetProtocols(CommunicationType.Serial, true).ToList();

            const string expectedClient =
                "三菱 MC 3E Binary,三菱 MC 3E ASCII,三菱 MC 4E Binary,三菱 MC 4E ASCII,"
                + "三菱 MC 1E Binary,三菱 MC 1E ASCII,汇川 Modbus TCP,汇川 Modbus RTU,"
                + "西门子 S7-1200,欧姆龙 FINS TCP";
            const string expectedServer =
                "三菱 MC 3E Binary,三菱 MC 3E ASCII,三菱 MC 4E Binary,三菱 MC 4E ASCII,"
                + "三菱 MC 1E Binary,三菱 MC 1E ASCII,汇川 Modbus TCP,汇川 Modbus RTU,"
                + "西门子 S7-1200,欧姆龙 FINS TCP";
            Check("客户端 TCP 可选列表与预期一致（10 种）", clientTcp == expectedClient, clientTcp);
            Check("服务端 TCP 可选列表与预期一致（10 种）", serverTcp == expectedServer, serverTcp);
            Check("串口当前不提供任何协议（客户端）", clientSerial.Count == 0, clientSerial.Count.ToString());
            Check("串口当前不提供任何协议（服务端）", serverSerial.Count == 0, serverSerial.Count.ToString());

            // 5) 同一配置可以反复构建，但握手、事务号等运行时状态不能跨客户端共享。
            var builder = new PlcClientBuilder().UseTcp("127.0.0.1", 1).UseInovanceModbusTcp();
            var first = builder.Build();
            var second = builder.SetOption("CpuModel", InovanceCpuModel.Easy).Build();
            Check("重复 Build 不复用协议状态，修改机型不影响已建客户端",
                first.Protocol != second.Protocol && !first.GetSupportedAreas().Contains(MemoryArea.B)
                && second.GetSupportedAreas().Contains(MemoryArea.B), "");
            Check("未登记的传输不能回退到 TCP 或串口",
                !ProtocolTypeExtensions.GetProtocols((CommunicationType)99, false).Any()
                && !ProtocolTypeExtensions.GetProtocols((CommunicationType)99, true).Any(), "");

            foreach (var protocol in all)
            {
                var clientSchema = ProtocolOptionCatalog.ForClient(protocol);
                var serverSchema = ProtocolOptionCatalog.ForServer(protocol);
                var client = new PlcClientBuilder().UseTcp("127.0.0.1", 1).UseProtocol(protocol)
                    .UseOptions(ProtocolOptionCatalog.CreateDefaults(clientSchema)).Build();
                var server = new PlcServerBuilder().UseTcp("127.0.0.1", 1).UseProtocol(protocol)
                    .UseOptions(ProtocolOptionCatalog.CreateDefaults(serverSchema)).Build();
                var areas = DeviceAreaInfoProvider.GetAreas(protocol);
                var expected = new HashSet<MemoryArea>(areas.Select(a => a.Area));
                Check(protocol + " 默认配置两端区域、位字能力与目录一致",
                    expected.SetEquals(client.GetSupportedAreas()) && expected.SetEquals(server.GetSupportedAreas())
                    && areas.All(a => client.GetAreaAccess(a.Area) ==
                        ((a.SupportsBit ? AreaAccess.Bit : 0) | (a.SupportsWord ? AreaAccess.Word : 0)))
                    && (clientSchema.Count == 0 || client.Protocol is IProtocolOptionHost),
                    "目录=" + string.Join(",", expected) + " 客户端=" + string.Join(",", client.GetSupportedAreas())
                    + " 服务端=" + string.Join(",", server.GetSupportedAreas()));
            }

            // 6) 西门子：两端都已上架。
            Check("西门子两端都可用（服务端模拟 I/Q/M）",
                clientTcp.Contains("西门子 S7-1200") && serverTcp.Contains("西门子 S7-1200"),
                "client=" + clientTcp + " | server=" + serverTcp);
            Check("欧姆龙服务端已实现（元信息不能落后于代码）",
                serverTcp.Contains("欧姆龙 FINS TCP"), serverTcp);
            Check("1E 服务端已开放到 TCP", serverTcp.Contains("三菱 MC 1E Binary"), serverTcp);
        }

        /// <summary>把协议列表拼成显示名串，便于整表比对。</summary>
        private static string JoinProtocolNames(IEnumerable<ProtocolType> protocols)
        {
            return string.Join(",", protocols.Select(p => p.GetDisplayName()));
        }

        /// <summary>
        /// 帧组装器：TCP 与串口现在共用同一份「凑齐一帧」的逻辑。
        /// 用一个按分片喂数据的假传输层验证，不碰真 socket / 真串口。
        /// </summary>
        private static void TestResponseFrameAssembler()
        {
            ResponseFrameLengthResolver fixedLength = (request, buffer, available) => 8;

            var split = new FakeFrameTransport(new byte[] { 1, 2, 3 }, new byte[] { 4, 5, 6, 7, 8 });
            byte[] assembled = ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, fixedLength, split);
            Check("帧长 8 分两片到达 → 组装成完整一帧",
                assembled.Length == 8 && assembled.SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }),
                BitConverter.ToString(assembled));

            var excess = new FakeFrameTransport(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
            byte[] trimmed = ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, fixedLength, excess);
            Check("多收 2 字节 → 按帧长截断", trimmed.Length == 8, trimmed.Length.ToString());

            ResponseFrameLengthResolver unknown = (request, buffer, available) => -1;
            var idle = new FakeFrameTransport(new byte[] { 1, 2, 3, 4, 5 });
            byte[] byIdle = ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, unknown, idle);
            Check("解析器判不出长度 → 空闲判据收下已有数据", byIdle.Length == 5, byIdle.Length.ToString());

            ResponseFrameLengthResolver throwing = (request, buffer, available) => throw new IndexOutOfRangeException("头部不足");
            var throwingTransport = new FakeFrameTransport(new byte[] { 1, 2, 3, 4, 5 });
            bool rejected = false;
            try { ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, throwing, throwingTransport); }
            catch (System.IO.InvalidDataException) { rejected = true; }
            Check("解析器异常不能被误认为完整帧", rejected, "");

            ResponseFrameLengthResolver oversize = (request, buffer, available) => 99999;
            var tooBig = new FakeFrameTransport(new byte[] { 1, 2, 3, 4, 5 });
            rejected = false;
            try { ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, oversize, tooBig); }
            catch (System.IO.InvalidDataException) { rejected = true; }
            Check("超限帧不可作为短帧交给业务层", rejected, "");

            string emptyMessage = null;
            try
            {
                ResponseFrameAssembler.ReadFrame(new byte[] { 0x01 }, fixedLength, new FakeFrameTransport());
            }
            catch (Exception ex)
            {
                emptyMessage = ex.Message;
            }
            Check("首段读不到数据 → 抛出传输层给的提示",
                emptyMessage == "测试：无返回数据", emptyMessage ?? "<未抛异常>");

            Check("TCP 通讯实现帧组装契约",
                new TcpClientCommunication("127.0.0.1", 1) is IFrameTransport, "");
            Check("串口通讯实现帧组装契约",
                new SerialPortClientCommunication("COM_PLC_TEST_NOT_EXIST", 9600,
                    System.IO.Ports.Parity.None, 8, System.IO.Ports.StopBits.One) is IFrameTransport, "");
        }

        /// <summary>
        /// 假的传输层：按构造时给的顺序分片吐数据，用来模拟「一帧分多次到达」。
        /// </summary>
        private sealed class FakeFrameTransport : IFrameTransport
        {
            private readonly Queue<byte[]> _chunks = new Queue<byte[]>();
            private byte[] _current;
            private int _currentOffset;

            public FakeFrameTransport(params byte[][] chunks)
            {
                foreach (byte[] chunk in chunks)
                {
                    _chunks.Enqueue(chunk);
                }
            }

            public string EmptyResponseMessage
            {
                get { return "测试：无返回数据"; }
            }

            public bool HasPendingData
            {
                get { return _current != null || _chunks.Count > 0; }
            }

            public int Read(byte[] buffer, int offset, int count, bool firstRead)
            {
                if (_current == null)
                {
                    if (_chunks.Count == 0)
                    {
                        return 0;
                    }

                    _current = _chunks.Dequeue();
                    _currentOffset = 0;
                }

                int length = Math.Min(count, _current.Length - _currentOffset);
                if (length <= 0)
                {
                    _current = null;
                    return 0;
                }

                Array.Copy(_current, _currentOffset, buffer, offset, length);
                _currentOffset += length;
                if (_currentOffset >= _current.Length)
                {
                    _current = null;
                }

                return length;
            }
        }

        private static void TestAddressNormalization()
        {
            // 读位时即使调用方把地址建成"字地址"，也必须按位拼包
            byte[] asWord = CaptureRequest(c => c.ReadBit(PlcAddress.Word(MemoryArea.M, 10)));
            byte[] asBit = CaptureRequest(c => c.ReadBit(PlcAddress.Bit(MemoryArea.M, 10)));
            Check("ReadBit(Word(M,10)) 与 ReadBit(Bit(M,10)) 报文一致",
                asWord != null && asBit != null && asWord.SequenceEqual(asBit),
                asWord == null ? "未发出报文" : "");

            // D 区不支持位访问，应在发报文之前就被拦住
            var holder = new CaptureCommunication();
            var client = new CommunicationPlcClient(holder, new MelsecMc3EBinaryClientProtocol());
            var result = client.ReadBit(PlcAddress.Bit(MemoryArea.D, 0));
            Check("ReadBit(D) 被门禁拒绝且未发报文",
                !result.IsSuccess && holder.LastRequest == null, result.ErrorMsg ?? "");

            // SD 区字读取应放行（修复前会被"软元件类型错误"拦住）
            byte[] sdRequest = CaptureRequest(c => c.ReadWord(PlcAddress.Word(MemoryArea.SD, 0)));
            Check("ReadWord(SD) 已放行", sdRequest != null, "未发出报文");

            // 既能按位又能按字的区域（M）按字读：子命令必须是 0x0000（字单位），按位读才是 0x0001
            byte[] mWord = CaptureRequest(c => c.ReadWord(PlcAddress.Word(MemoryArea.M, 100, null, 1)));
            Check("3E 读 M100 按字 → 子命令 0x0000（字单位）",
                mWord != null && mWord.Length > 14 && mWord[13] == 0x00 && mWord[14] == 0x00,
                mWord == null ? "未发出报文" : BitConverter.ToString(mWord));

            byte[] mBit = CaptureRequest(c => c.ReadBit(PlcAddress.Bit(MemoryArea.M, 100)));
            Check("3E 读 M100 按位 → 子命令 0x0001（位单位）",
                mBit != null && mBit.Length > 14 && mBit[13] == 0x01,
                mBit == null ? "未发出报文" : BitConverter.ToString(mBit));

            // 1E：功能码首字节 0x01=字单位、0x00=位单位，位软元件同样支持按字读
            byte[] m1EWord = CaptureRequest1E(c => c.ReadWord(PlcAddress.Word(MemoryArea.M, 100, null, 1)));
            Check("1E 读 M100 按字 → 功能码 0x01",
                m1EWord != null && m1EWord[0] == 0x01,
                m1EWord == null ? "未发出报文" : BitConverter.ToString(m1EWord));
        }

        private static void TestErrorModel()
        {
            // 设备拒绝时没有成功数据区，不能因为缺少它而丢掉结束码。
            var error = ResponseWithEndCode(5).Take(11).ToArray();
            error[7] = 2;
            Check("MC 错误响应无需附带读数据", new MelsecMc3EBinaryClientProtocol().ParseReadWordResponse(error, 2).EndCode == 5
                && new MelsecMc1EBinaryClientProtocol().ParseReadBitResponse(new byte[] { 0x80, 5 }, 2).EndCode == 5
                && new MelsecMc1EAsciiClientProtocol().ParseReadWordResponse(System.Text.Encoding.ASCII.GetBytes("8105"), 2).EndCode == 5, "");
            Check("MC 位数据截断不得补零成功", !new MelsecMc3EBinaryClientProtocol().ParseReadBitResponse(ResponseWithEndCode(0), 10).IsSuccess, "");
            var bad = new InovanceModbusTcpClientProtocol().ParseWriteResponse(new byte[9]);
            Check("直接调用协议解析器也标明 Protocol", bad.Kind == ErrorKind.Protocol, bad.ErrorMsg);
            // 1. 设备回了非零结束码
            var holder = new CaptureCommunication { ResponseOverride = ResponseWithEndCode(1) };
            var client = new CommunicationPlcClient(holder, new MelsecMc3EBinaryClientProtocol());
            var deviceResult = client.ReadWord(PlcAddress.Word(MemoryArea.D, 0));
            Check("设备结束码 → Kind=DeviceEndCode 且带 EndCode",
                !deviceResult.IsSuccess && deviceResult.Kind == ErrorKind.DeviceEndCode && deviceResult.EndCode == 1,
                $"{deviceResult.Kind}/{deviceResult.EndCode}");

            // 2. 通讯层抛异常
            var transportClient = new CommunicationPlcClient(new ThrowingCommunication(), new MelsecMc3EBinaryClientProtocol());
            var transportResult = transportClient.ReadWord(PlcAddress.Word(MemoryArea.D, 0));
            Check("通讯异常 → Kind=Transport",
                !transportResult.IsSuccess && transportResult.Kind == ErrorKind.Transport,
                transportResult.Kind.ToString());

            // 3. 入参校验失败
            var validationClient = new CommunicationPlcClient(new CaptureCommunication(), new MelsecMc3EBinaryClientProtocol());
            var validationResult = validationClient.ReadBit(PlcAddress.Bit(MemoryArea.D, 0));
            Check("门禁拒绝 → Kind=Validation",
                !validationResult.IsSuccess && validationResult.Kind == ErrorKind.Validation,
                validationResult.Kind.ToString());
        }

        #endregion

        #region 辅助

        /// <summary>发起一次操作并返回它实际发出的报文</summary>
        private static byte[] CaptureRequest(Action<IPlcClient> action)
        {
            var holder = new CaptureCommunication();
            IPlcClient client = new CommunicationPlcClient(holder, new MelsecMc3EBinaryClientProtocol());
            action(client);
            return holder.LastRequest;
        }

        /// <summary>
        /// 用 1E Binary 协议执行一次操作，返回发出的请求报文
        /// </summary>
        private static byte[] CaptureRequest1E(Action<IPlcClient> action)
        {
            var holder = new CaptureCommunication();
            IPlcClient client = new CommunicationPlcClient(holder, new MelsecMc1EBinaryClientProtocol());
            action(client);
            return holder.LastRequest;
        }

        private static byte[] Concat(byte[] a, byte[] b)
        {
            if (a == null) return b;
            if (b == null) return a;
            byte[] result = new byte[a.Length + b.Length];
            Array.Copy(a, 0, result, 0, a.Length);
            Array.Copy(b, 0, result, a.Length, b.Length);
            return result;
        }

        /// <summary>构造一帧 3E 二进制响应，结束码为指定值</summary>
        private static byte[] ResponseWithEndCode(ushort endCode)
        {
            byte[] response = new byte[13];
            response[0] = 0xD0;
            response[1] = 0x00;
            response[7] = 4;    // 结束码(2) + 数据(2)
            response[8] = 0;
            response[9] = (byte)(endCode & 0xFF);
            response[10] = (byte)(endCode >> 8);
            return response;
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok)
            {
                Console.WriteLine("[PASS] " + name);
                return;
            }
            _failed++;
            Console.WriteLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : "    " + detail));
        }

        /// <summary>假的通讯实现：记录请求，返回一帧语法正确的 3E 二进制全零响应</summary>
        /// <summary>
        /// 把客户端请求直接喂给本进程内的服务端，用于端到端链路（握手/读写/分段）。
        /// 不做帧定界——服务端是同步处理的，喂一帧立刻就有完整响应。
        /// </summary>
        private sealed class ServerBackedClientCommunication : IClientCommunication
        {
            private readonly LoopbackServerCommunication _server;

            public ServerBackedClientCommunication(LoopbackServerCommunication server)
            {
                _server = server;
            }

            /// <summary>发出的帧数，用于断言分段是否真的一帧一帧发</summary>
            public int FrameCount { get; private set; }

            /// <summary>最近一次响应</summary>
            public byte[] LastResponse { get; private set; }

            public bool IsConnected { get { return true; } }
            public void ConnectServer() { }
            public void DisconnectServer() { }

            public byte[] SendAndReceiveData(byte[] data, ResponseFrameLengthResolver responseLengthResolver)
            {
                FrameCount++;
                _server.Feed(data);
                LastResponse = _server.LastResponse;
                return LastResponse;
            }
        }

        private sealed class CaptureCommunication : IClientCommunication
        {
            public byte[] LastRequest { get; private set; }
            public byte[] ResponseOverride { get; set; }
            public bool IsConnected => true;
            public void ConnectServer() { }
            public void DisconnectServer() { }

            public byte[] SendAndReceiveData(byte[] data, ResponseFrameLengthResolver responseLengthResolver)
            {
                LastRequest = data;
                if (ResponseOverride != null)
                {
                    return ResponseOverride;
                }
                // 9 字节头 + 2 字节结束码 + 64 字节数据；长度字段 = 2 + 64
                byte[] response = new byte[11 + 64];
                response[0] = 0xD0;
                response[1] = 0x00;
                response[7] = 66;
                response[8] = 0;
                return response;
            }
        }

        /// <summary>模拟通讯失败的实现</summary>
        private sealed class ThrowingCommunication : IClientCommunication
        {
            public bool IsConnected => true;
            public void ConnectServer() { }
            public void DisconnectServer() { }
            public byte[] SendAndReceiveData(byte[] data, ResponseFrameLengthResolver responseLengthResolver)
            {
                throw new TimeoutException("读取PLC响应超时");
            }
        }

        #endregion
    }
}
