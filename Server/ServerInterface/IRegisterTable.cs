using PlcTest.Models;

namespace PlcTest.Server.ServerInterface
{
    /// <summary>清零模拟内存，不增删登记；固定地址空间无需提供登记表。</summary>
    public interface IRegisterInitializer
    {
        void ResetRegisterValues(PlcAddress address, int length);
        void ResetRegisterValues(MemoryArea area, int start, int length);
        void ResetAllRegisterValues(MemoryArea area);
    }

    /// <summary>登记不是访问权限。未登记的有效地址仍可读写。</summary>
    public interface IRegisterRegistry
    {
        /// <summary>移除时是否连同值一起删除。否则只取消登记。</summary>
        bool RemovesValues { get; }
        bool ContainsRegister(PlcAddress address);
        bool TryAddRegister(PlcAddress address);
        void RemoveAllRegisters(MemoryArea area);
        int GetRegisterCount(MemoryArea area);
    }

    /// <summary>同时支持登记与清零的模拟器。旧重载不适合带块号的地址。</summary>
    public interface IRegisterTable : IRegisterRegistry, IRegisterInitializer
    {
        bool ContainsRegister(MemoryArea area, int address);
        bool TryAddRegister(MemoryArea area, int address);
    }
}
