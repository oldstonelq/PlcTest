using PlcTest.Models;
using System.Linq;
using System.Collections.Generic;

namespace PlcTest.Protocols
{
    /// <summary>
    /// 把「协议 + 软元件区域」翻译成界面要显示的描述与位/字能力。
    /// <para>
    /// 这里**不维护任何范围或名称表**，全部查各厂商的 catalog：
    /// 三菱 3E/4E、三菱 1E、汇川、欧姆龙各有一份；西门子在这里定义 I/Q/M/DB 的界面信息。
    /// 这样 README 里「一个区域叫什么、能不能按位读」只有一处真相。
    /// </para>
    /// </summary>
    public static class DeviceAreaInfoProvider
    {
        /// <summary>
        /// 该协议支持的全部软元件区域（按 catalog 的声明顺序）。
        /// 客户端界面的行集合建议直接用 <c>IPlcClient.GetSupportedAreas()</c>，
        /// 那个反映的是实际机型（例如汇川 Easy 比 H3U 少一半区域）；本方法供服务端等拿不到客户端实例的场景使用。
        /// </summary>
        public static IReadOnlyList<DeviceAreaInfo> GetAreas(ProtocolType protocol)
            => ProtocolRegistry.Get(protocol).DefaultAreas;

        public static DeviceAreaInfo Get(ProtocolType protocol, MemoryArea area)
            => ProtocolRegistry.Get(protocol).Find(area);

        internal static DeviceAreaInfo[] Melsec3E4E() => Melsec3E4EDeviceCatalog.All
            .Select(spec => DeviceAreaInfo.FromAccess(spec.Area, spec.Name, spec.Access)).ToArray();

        internal static DeviceAreaInfo[] Melsec1E() => Melsec1EDeviceCatalog.All
            .Select(spec => DeviceAreaInfo.FromAccess(spec.Area, spec.Name, spec.Access)).ToArray();

        internal static DeviceAreaInfo[] Inovance(InovanceCpuModel model) => InovanceDeviceCatalog.All
            .Where(spec => InovanceDeviceCatalog.Contains(spec.Area, model))
            .Select(spec => DeviceAreaInfo.FromAccess(spec.Area, spec.Name, spec.Access)).ToArray();

        internal static DeviceAreaInfo[] Omron() => OmronFinsDeviceCatalog.All
            .Select(spec => new DeviceAreaInfo(spec.Area, spec.Name, spec.SupportsBit, spec.SupportsWord)).ToArray();

        internal static DeviceAreaInfo[] Siemens() => new[]
        {
            new DeviceAreaInfo(MemoryArea.X, "输入", true, true),
            new DeviceAreaInfo(MemoryArea.Y, "输出", true, true),
            new DeviceAreaInfo(MemoryArea.M, "位存储区", true, true),
            new DeviceAreaInfo(MemoryArea.DB, "数据块", false, true,
                "写法 DB1.DBW0：块号与块内字节偏移用点分隔，目前只支持按字")
        };

        /// <summary>
        /// 取描述文本，查不到时回退成区域枚举名（保证界面永远有内容可显示）。
        /// </summary>
        public static string GetName(ProtocolType protocol, MemoryArea area)
        {
            DeviceAreaInfo info = Get(protocol, area);
            return info != null ? info.Name : area.ToString();
        }
    }
}
