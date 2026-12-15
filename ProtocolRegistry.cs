using PlcTest.Client.ClientInterface;
using PlcTest.Client.ClientProtocolManagement.Inovance;
using PlcTest.Client.ClientProtocolManagement.Melsec;
using PlcTest.Client.ClientProtocolManagement.Omron;
using PlcTest.Client.ClientProtocolManagement.Siemens;
using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.PlcServer.Inovance;
using PlcTest.Server.PlcServer.Melsec;
using PlcTest.Server.PlcServer.Omron;
using PlcTest.Server.PlcServer.Siemens;
using PlcTest.Server.ServerInterface;
using PlcTest.Server.ServerProtocolManagement.Inovance;
using PlcTest.Server.ServerProtocolManagement.Melsec;
using PlcTest.Server.ServerProtocolManagement.Omron;
using PlcTest.Server.ServerProtocolManagement.Siemens;
using System;
using System.Collections.Generic;
using System.Linq;
using Areas = PlcTest.Protocols.DeviceAreaInfoProvider;
using Options = PlcTest.Protocols.ProtocolOptionCatalog;

namespace PlcTest
{
    /// <summary>组装层只保存描述和工厂。会话状态、机型及其地址布局属于每次 Build 的实例。</summary>
    internal static class ProtocolRegistry
    {
        private static readonly Dictionary<ProtocolType, Registration> Entries = new[]
        {
            Mc(ProtocolType.MelsecMc3EBinary, () => new MelsecMc3EBinaryClientProtocol(), () => new MelsecMc3EBinaryServerProtocol()),
            Mc(ProtocolType.MelsecMc3EAscii, () => new MelsecMc3EAsciiClientProtocol(), () => new MelsecMc3EAsciiServerProtocol()),
            Mc(ProtocolType.MelsecMc4EBinary, () => new MelsecMc4EBinaryClientProtocol(), () => new MelsecMc4EBinaryServerProtocol()),
            Mc(ProtocolType.MelsecMc4EAscii, () => new MelsecMc4EAsciiClientProtocol(), () => new MelsecMc4EAsciiServerProtocol()),
            Mc(ProtocolType.MelsecMc1EBinary, () => new MelsecMc1EBinaryClientProtocol(), () => new MelsecMc1EBinaryServerProtocol(), firstEdition: true),
            Mc(ProtocolType.MelsecMc1EAscii, () => new MelsecMc1EAsciiClientProtocol(), () => new MelsecMc1EAsciiServerProtocol(), firstEdition: true),
            Modbus(ProtocolType.InovanceModbusTcp, () => new InovanceModbusTcpClientProtocol(), () => new InovanceModbusTcpServerProtocol()),
            Modbus(ProtocolType.InovanceModbusRtu, () => new InovanceModbusRtuClientProtocol(), () => new InovanceModbusRtuServerProtocol()),
            new Registration(ProtocolType.SiemensS71200, () => new SiemensS71200ClientProtocol(),
                (comm, options) => new S7PlcServer(comm, new SiemensS71200ServerProtocol()), Areas.Siemens(), Options.Siemens()),
            new Registration(ProtocolType.OmronFinsTcp, () => new OmronFinsTcpClientProtocol(),
                (comm, options) => new OmronFinsServer(comm, new OmronFinsTcpServerProtocol()), Areas.Omron(), Options.Omron())
        }.ToDictionary(entry => entry.Type);

        private static Registration Mc(ProtocolType type, Func<IPlcClientProtocol> client,
            Func<IServerProtocol> server, bool firstEdition = false)
            => new Registration(type, client, (comm, options) => new MelsecPlcServer(comm, server()),
                firstEdition ? Areas.Melsec1E() : Areas.Melsec3E4E(), firstEdition ? null : Options.Melsec());

        private static Registration Modbus(ProtocolType type, Func<IPlcClientProtocol> client, Func<IModbusServerProtocol> server)
            => new Registration(type, client, (comm, options) => new InovancePlcServer(comm, server(),
                options.GetValue("CpuModel", InovanceCpuModel.H3U)), Areas.Inovance(InovanceCpuModel.H3U),
                Options.InovanceClient(), Options.InovanceServer(), Areas.Inovance(InovanceCpuModel.Easy));

        internal static Registration Get(ProtocolType protocol)
        {
            if (!Entries.TryGetValue(protocol, out var entry))
                throw new ArgumentOutOfRangeException(nameof(protocol), protocol, "协议没有登记");
            return entry;
        }

        internal static IEnumerable<Registration> Available(CommunicationType transport, bool isServer)
            => ProtocolTypeExtensions.GetProtocols(transport, isServer).Select(Get);

        internal sealed class Registration
        {
            internal ProtocolType Type { get; }
            internal ProtocolInfoAttribute Info { get; }
            internal Func<IPlcClientProtocol> CreateClientProtocol { get; }
            internal Func<IServerCommunication, ProtocolOptions, IPlcServer> CreateServer { get; }
            internal IReadOnlyList<DeviceAreaInfo> DefaultAreas { get; }
            internal IReadOnlyList<ProtocolOption> ClientOptions { get; }
            internal IReadOnlyList<ProtocolOption> ServerOptions { get; }
            private readonly Dictionary<MemoryArea, DeviceAreaInfo> _byArea;

            internal Registration(ProtocolType type, Func<IPlcClientProtocol> client,
                Func<IServerCommunication, ProtocolOptions, IPlcServer> server, DeviceAreaInfo[] areas,
                ProtocolOption[] clientOptions = null, ProtocolOption[] serverOptions = null, DeviceAreaInfo[] alternateAreas = null)
            {
                Type = type;
                Info = type.GetProtocolInfo() ?? throw new InvalidOperationException(type + " 缺少协议元信息");
                CreateClientProtocol = client;
                CreateServer = server;
                DefaultAreas = Array.AsReadOnly(areas);
                ClientOptions = Array.AsReadOnly(clientOptions ?? Array.Empty<ProtocolOption>());
                ServerOptions = Array.AsReadOnly(serverOptions ?? Array.Empty<ProtocolOption>());
                _byArea = areas.ToDictionary(info => info.Area);
                if (alternateAreas != null)
                    foreach (var info in alternateAreas)
                        if (!_byArea.ContainsKey(info.Area)) _byArea.Add(info.Area, info);
            }

            internal DeviceAreaInfo Find(MemoryArea area) => _byArea.TryGetValue(area, out var info) ? info : null;
        }
    }
}
