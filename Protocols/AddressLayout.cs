using PlcTest.Models;
using System;

namespace PlcTest.Protocols
{
    internal interface IAddressLayoutProvider
    {
        AddressLayout Layout { get; }
    }

    /// <summary>Length 始终是逻辑点数；数组元素数和地址跨度是两种不同的单位。</summary>
    internal sealed class AddressLayout
    {
        private static readonly AddressLayout Standard = new AddressLayout();
        internal static readonly AddressLayout S7 = new AddressLayout(byteOffsets: true);
        private readonly InovanceCpuModel? _model;
        private readonly bool _byteOffsets;
        private readonly int _limit;

        private AddressLayout(InovanceCpuModel? model = null, bool byteOffsets = false, int limit = 0xFFFFFF / 8)
        {
            _model = model;
            _byteOffsets = byteOffsets;
            _limit = limit;
        }

        internal static AddressLayout Inovance(InovanceCpuModel model) => new AddressLayout(model);
        internal static AddressLayout ByteMemory(int size) => new AddressLayout(byteOffsets: true, limit: size - 1);
        internal static AddressLayout For(object source) => (source as IAddressLayoutProvider)?.Layout ?? Standard;

        internal string Validate(PlcAddress address, int maxIndex = -1)
        {
            if (address == null) return "地址不能为空";
            if (address.Address < 0 || address.Length <= 0) return "地址不能为负，操作长度必须大于 0";
            long span = address.Length;
            if (_byteOffsets)
            {
                if (address.Area == MemoryArea.DB && (!(address.DbNumber > 0) || address.DbNumber > ushort.MaxValue))
                    return "DB 块号应为 1~65535";
                span = address.IsBit ? (span + 7) / 8 : span * 2;
                // ANY 指针用 24 位表示位地址，不能让高位在编码时截断。
                maxIndex = maxIndex < 0 ? _limit : Math.Min(_limit, maxIndex);
            }
            if (_model.HasValue)
            {
                if (!InovanceDeviceCatalog.Contains(address.Area, _model.Value)) return "机型不支持该区域";
                var spec = InovanceDeviceCatalog.Get(address.Area, _model.Value);
                maxIndex = spec.GetMaxIndex(_model.Value);
                if (!spec.CanAccess(address.Address, address.Length)) return "编号越界或跨越地址段边界，请分段读写";
            }
            long last = address.Address + span - 1;
            int limit = maxIndex >= 0 ? maxIndex : int.MaxValue;
            return last > limit ? $"软元件区域 {address.Area} 连续访问到编号 {last}，超出允许范围 0~{limit}" : null;
        }

        internal int ElementCount(PlcAddress address)
        {
            return _model.HasValue
                ? InovanceDeviceCatalog.Get(address.Area, _model.Value).ResolveRegisterCount(address.Address, address.Length)
                : address.Length;
        }

        internal PlcAddress ForWrite(PlcAddress start, int elements)
        {
            var address = Advance(start, 0);
            int width = ElementCount(address);
            if (elements <= 0 || elements % width != 0)
                throw new ArgumentException($"每个点需要 {width} 个值，当前输入 {elements} 个");
            address.Length = elements / width;
            string error = Validate(address);
            if (error != null) throw new ArgumentException(error);
            return address;
        }

        // S7 位地址没有单独的位偏移，登记以字节为一组，尾组只填指定的位。
        internal int RegistrationSize(PlcAddress address) => _byteOffsets && address.IsBit ? 8 : 1;

        internal PlcAddress Advance(PlcAddress start, int points, int length = 1)
        {
            if (_byteOffsets && start.IsBit && points % 8 != 0)
                throw new ArgumentException("S7 位段起点必须在字节边界");
            int offset = !_byteOffsets ? points : start.IsBit ? points / 8 : checked(points * 2);
            return new PlcAddress(start.Area, checked(start.Address + offset), start.IsBit, start.DbNumber, length);
        }
    }
}
