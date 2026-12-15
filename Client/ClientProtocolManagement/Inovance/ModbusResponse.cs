using PlcTest.Models;

namespace PlcTest.Client.ClientProtocolManagement.Inovance
{
    /// <summary>TCP 与 RTU 外层不同，PDU 中的异常码、回显和数据长度规则相同。</summary>
    internal static class ModbusResponse
    {
        internal static string Match(byte[] request, byte[] response, int offset, int trailer)
        {
            if (response.Length < offset + 2 + trailer) return "响应过短";
            byte function = request[offset];
            if ((response[offset] & 0x7F) != function) return "响应功能码与请求不符";
            if ((response[offset] & 0x80) != 0 || function == 1 || function == 3) return null;
            // 单写回显地址与值，多写回显地址与数量。
            if (response.Length != offset + 5 + trailer) return "写响应长度错误";
            for (int i = 1; i < 5; i++)
                if (response[offset + i] != request[offset + i]) return "写响应回显与请求不符";
            return null;
        }

        internal static Result<bool> Validate(byte[] data, int offset, int trailer, int expectedFunction)
        {
            int length = data.Length - offset - trailer;
            if (length < 2) return Result<bool>.ProtocolFail("响应数据过短");
            int function = data[offset] & 0x7F;
            bool write = expectedFunction == 0;
            if (write ? function != 5 && function != 6 && function != 15 && function != 16 : function != expectedFunction)
                return Result<bool>.ProtocolFail("功能码不匹配");
            byte count = data[offset + 1];
            if ((data[offset] & 0x80) != 0)
                return length == 2 && count != 0 ? Result<bool>.DeviceFail($"Modbus 异常响应: 0x{count:X2}", count)
                    : Result<bool>.ProtocolFail("异常响应格式错误");
            if (write ? length != 5 : length != 2 + count) return Result<bool>.ProtocolFail("响应长度不匹配");
            return Result<bool>.Success(true);
        }

        internal static Result<bool[]> Bits(byte[] data, int offset, int size, Result<bool> header)
        {
            if (!header.IsSuccess) return header.CopyFailure<bool[]>();
            if (size <= 0 || data[offset + 1] != (size + 7L) / 8) return Result<bool[]>.ProtocolFail("返回字节数与期望不符");
            var bits = new bool[size];
            for (int i = 0; i < size; i++) bits[i] = (data[offset + 2 + i / 8] & (1 << (i % 8))) != 0;
            return Result<bool[]>.Success(bits);
        }

        internal static Result<short[]> Words(byte[] data, int offset, int size, Result<bool> header)
        {
            if (!header.IsSuccess) return header.CopyFailure<short[]>();
            // 32 位点占两个寄存器。实际元素数由知道地址布局的客户端再次核对。
            int count = data[offset + 1];
            if (size <= 0 || count % 2 != 0 || count / 2 < size) return Result<short[]>.ProtocolFail("返回字节数与期望不符");
            var words = new short[count / 2];
            for (int i = 0; i < words.Length; i++)
            {
                int index = offset + 2 + i * 2;
                words[i] = (short)((data[index] << 8) | data[index + 1]);
            }
            return Result<short[]>.Success(words);
        }
    }
}
