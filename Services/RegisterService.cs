using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.ServerInterface;
using System;

namespace PlcTest.Services
{
    /// <summary>只按模拟器声明的能力操作；固定内存不参与登记。</summary>
    internal sealed class RegisterService
    {
        private readonly IPlcServer _server;
        private readonly AddressLayout _layout;
        private readonly Random _random = new Random();
        internal IRegisterRegistry Registry { get; }
        internal IRegisterInitializer Initializer { get; }

        internal RegisterService(IPlcServer server)
        {
            _server = server;
            _layout = AddressLayout.For(server);
            Registry = server as IRegisterRegistry;
            Initializer = server as IRegisterInitializer;
        }

        internal string Validate(PlcAddress address)
        {
            string error = _layout.Validate(address);
            if (error != null) return error;
            if (address.Length > 65536) return "请分批操作，每次最多 65536 点";
            return null;
        }

        internal Result<int> Register(PlcAddress address) => Visit(address, true);
        internal Result<int> FillRandom(PlcAddress address) => Visit(address, false);

        private Result<int> Visit(PlcAddress address, bool register)
        {
            string error = Validate(address);
            if (error != null) return Result<int>.Fail(error, ErrorKind.Validation);
            if (register && Registry == null) return Result<int>.Fail("该服务端没有登记表", ErrorKind.Validation);
            int count = 0;
            int size = _layout.RegistrationSize(address);
            for (int i = 0; i < address.Length; i += size)
            {
                var part = _layout.Advance(address, i, Math.Min(size, address.Length - i));
                if (register)
                {
                    if (Registry.TryAddRegister(part)) count++;
                    else if (!Registry.ContainsRegister(part)) return Result<int>.Fail($"{part} 登记失败，已新增 {count} 项", ErrorKind.Validation);
                    continue;
                }
                if (Registry != null && !Registry.ContainsRegister(part)) continue;
                Result<bool> written;
                if (part.IsBit)
                {
                    var bits = new bool[part.Length];
                    for (int n = 0; n < bits.Length; n++) bits[n] = _random.Next(2) == 1;
                    written = _server.WriteBitArray(part, bits);
                }
                else
                {
                    var words = new short[_layout.ElementCount(part)];
                    for (int n = 0; n < words.Length; n++) words[n] = (short)_random.Next(1000);
                    written = _server.WriteWordArray(part, words);
                }
                if (!written.IsSuccess) return Result<int>.Fail($"已填充 {count} 点，{part} 写入失败：{written.ErrorMsg}", written.Kind);
                count += part.Length;
            }
            return Result<int>.Success(count);
        }
    }
}
