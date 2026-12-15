using PlcTest.Client.ClientInterface;
using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.ServerInterface;
using System;
using System.Globalization;

namespace PlcTest.Services
{
    /// <summary>手动读写和监视共用同一套地址、点数和输入规则，不依赖窗体或消息循环。</summary>
    internal sealed class WorkspaceService
    {
        private readonly Func<bool> _ready;
        private readonly Func<PlcAddress, Result<bool[]>> _readBits;
        private readonly Func<PlcAddress, Result<short[]>> _readWords;
        private readonly Func<PlcAddress, bool[], Result<bool>> _writeBits;
        private readonly Func<PlcAddress, short[], Result<bool>> _writeWords;
        private readonly AddressLayout _layout;

        internal bool IsReady => _ready();
        internal bool IsLocal { get; }

        internal WorkspaceService(IPlcClient client)
        {
            _ready = () => client.IsConnected;
            _readBits = client.ReadBitArray;
            _readWords = client.ReadWordArray;
            _writeBits = client.WriteBitArray;
            _writeWords = client.WriteWordArray;
            _layout = AddressLayout.For(client.Protocol);
        }

        internal WorkspaceService(IPlcServer server)
        {
            IsLocal = true;
            _ready = () => server.ServerIsOpen;
            _readBits = server.ReadBitArray;
            _readWords = server.ReadWordArray;
            _writeBits = server.WriteBitArray;
            _writeWords = server.WriteWordArray;
            _layout = AddressLayout.For(server);
        }

        internal Result<WorkspaceValues> Read(PlcAddress address)
        {
            if (!IsReady) return Result<WorkspaceValues>.Fail(IsLocal ? "服务未启动" : "未连接", ErrorKind.Transport);
            string error = _layout.Validate(address);
            if (error != null) return Result<WorkspaceValues>.Fail(error, ErrorKind.Validation);
            if (address.IsBit)
            {
                var bits = _readBits(address);
                return bits.IsSuccess ? Result<WorkspaceValues>.Success(new WorkspaceValues(bits.Data))
                    : bits.CopyFailure<WorkspaceValues>();
            }
            var words = _readWords(address);
            return words.IsSuccess ? Result<WorkspaceValues>.Success(new WorkspaceValues(words.Data))
                : words.CopyFailure<WorkspaceValues>();
        }

        /// <summary>写入点数由输入值决定，不修改地址面板中供下一次读取使用的 Length。</summary>
        internal Result<int> Write(PlcAddress start, string text)
        {
            if (start == null) return NotSent("地址不能为空");
            if (!IsReady) return NotSent(IsLocal ? "服务未启动" : "未连接", ErrorKind.Transport);
            var input = WorkspaceValues.Parse(start.IsBit, text);
            if (!input.IsSuccess) return NotSent(input.ErrorMsg);
            var values = input.Data;
            PlcAddress address;
            try { address = _layout.ForWrite(start, values.Bits?.Length ?? values.Words.Length); }
            catch (ArgumentException ex) { return NotSent(ex.Message); }

            var result = address.IsBit ? _writeBits(address, values.Bits) : _writeWords(address, values.Words);
            if (!result.IsSuccess) return result.CopyFailure<int>();
            return new Result<int>
            {
                IsSuccess = true, Data = address.Length, CompletedPoints = address.Length, Outcome = result.Outcome
            };
        }

        private static Result<int> NotSent(string error, ErrorKind kind = ErrorKind.Validation)
            => new Result<int> { Kind = kind, ErrorMsg = error, Outcome = WriteOutcome.NotSent };
    }

    internal sealed class WorkspaceValues
    {
        internal bool[] Bits { get; }
        internal short[] Words { get; }
        internal WorkspaceValues(bool[] bits) { Bits = bits; }
        internal WorkspaceValues(short[] words) { Words = words; }

        internal static Result<WorkspaceValues> Parse(bool isBit, string text)
        {
            var parts = (text ?? string.Empty).Split(new[] { ' ', ',', '\t', ';', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return Result<WorkspaceValues>.Fail(isBit ? "请输入写入值，例如 1 或 1,0,1" : "请输入写入值，例如 100 或 100,200",
                    ErrorKind.Validation);
            if (isBit)
            {
                var bits = new bool[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i] == "1" || parts[i] == "0") bits[i] = parts[i] == "1";
                    else if (!bool.TryParse(parts[i], out bits[i]))
                        return Result<WorkspaceValues>.Fail($"第 {i + 1} 个值不是 0/1：{parts[i]}", ErrorKind.Validation);
                }
                return Result<WorkspaceValues>.Success(new WorkspaceValues(bits));
            }

            var words = new short[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i];
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    if (short.TryParse(token.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out words[i]))
                        continue;
                }
                else if (int.TryParse(token, out int value) && value >= short.MinValue && value <= ushort.MaxValue)
                {
                    words[i] = unchecked((short)value);
                    continue;
                }
                return Result<WorkspaceValues>.Fail($"第 {i + 1} 个值超出 16 位范围：{token}", ErrorKind.Validation);
            }
            return Result<WorkspaceValues>.Success(new WorkspaceValues(words));
        }
    }
}
