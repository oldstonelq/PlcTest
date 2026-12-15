using PlcTest.Models;
using System;
using System.Globalization;
using System.Text;

namespace PlcTest.Client.ClientProtocolManagement.Melsec
{
    /// <summary>先识别结束码，再按成功响应校验数据。异常响应不一定带数据区。</summary>
    internal sealed class McResponse
    {
        internal static readonly McResponse Binary1E = new McResponse(2, false, null);
        internal static readonly McResponse Binary3E = new McResponse(11, false, 0xD0);
        internal static readonly McResponse Binary4E = new McResponse(15, false, 0xD4);
        internal static readonly McResponse Ascii1E = new McResponse(4, true, null);
        internal static readonly McResponse Ascii3E = new McResponse(22, true, 0xD0);
        internal static readonly McResponse Ascii4E = new McResponse(22, true, 0xD4);

        private readonly int _offset;
        private readonly bool _ascii;
        private readonly byte? _header;

        private McResponse(int offset, bool ascii, byte? header)
        {
            _offset = offset;
            _ascii = ascii;
            _header = header;
        }

        internal Result<bool> ParseWrite(byte[] data)
        {
            if (data == null || data.Length < _offset) return Result<bool>.ProtocolFail("响应头长度不足");
            ushort code;
            if (_ascii)
            {
                if (_header.HasValue && Encoding.ASCII.GetString(data, 0, 4) != _header.Value.ToString("X2") + "00")
                    return Result<bool>.ProtocolFail("响应副标题错误");
                int width = _header.HasValue ? 4 : 2;
                if (!TryHex(data, _offset - width, width, out code)) return Result<bool>.ProtocolFail("结束码格式错误");
            }
            else
            {
                if (_header.HasValue && (data[0] != _header.Value || data[1] != 0))
                    return Result<bool>.ProtocolFail("响应副标题错误");
                code = _header.HasValue ? BitConverter.ToUInt16(data, _offset - 2) : data[1];
            }
            return code == 0 ? Result<bool>.Success(true) : Result<bool>.DeviceFail($"设备结束码: 0x{code:X4}", code);
        }

        internal Result<bool[]> ParseBits(byte[] data, int size)
        {
            var header = ParseWrite(data);
            if (!header.IsSuccess) return header.CopyFailure<bool[]>();
            if (size <= 0 || (_header.HasValue && size > 7168)) return Result<bool[]>.Fail("读取点数超出范围", ErrorKind.Validation);
            if (data.Length - _offset < (_ascii ? size : (size + 1L) / 2)) return Result<bool[]>.ProtocolFail("返回位数据长度不足");
            var bits = new bool[size];
            for (int i = 0; i < size; i++)
            {
                int value = _ascii ? data[_offset + i] - '0' : (data[_offset + i / 2] >> (i % 2 == 0 ? 4 : 0)) & 15;
                if (value != 0 && value != 1) return Result<bool[]>.ProtocolFail("位数据不是 0 或 1");
                bits[i] = value == 1;
            }
            return Result<bool[]>.Success(bits);
        }

        internal Result<short[]> ParseWords(byte[] data, int size)
        {
            var header = ParseWrite(data);
            if (!header.IsSuccess) return header.CopyFailure<short[]>();
            if (size <= 0 || (_header.HasValue && size > 960)) return Result<short[]>.Fail("读取点数超出范围", ErrorKind.Validation);
            if ((data.Length - _offset) / (_ascii ? 4 : 2) < size) return Result<short[]>.ProtocolFail("返回字数据长度不足");
            var words = new short[size];
            for (int i = 0; i < size; i++)
            {
                if (!_ascii) words[i] = BitConverter.ToInt16(data, _offset + i * 2);
                else if (TryHex(data, _offset + i * 4, 4, out var value)) words[i] = unchecked((short)value);
                else return Result<short[]>.ProtocolFail("返回字数据不是十六进制");
            }
            return Result<short[]>.Success(words);
        }

        private static bool TryHex(byte[] data, int offset, int length, out ushort value)
            => ushort.TryParse(Encoding.ASCII.GetString(data, offset, length), NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out value);
    }
}
