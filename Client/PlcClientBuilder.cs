using PlcTest.Client.PlcClient;
using PlcTest.Client.PlcClient.Omron;
using PlcTest.Client.PlcClient.Siemens;
using PlcTest.Client.ClientCommunication;
using PlcTest.Client.ClientInterface;
using PlcTest.Models;
using System;
using System.IO.Ports;

namespace PlcTest.Client
{
    /// <summary>
    /// 保存配置和工厂，每次 Build 都创建独立的协议与传输。
    /// </summary>
    public class PlcClientBuilder
    {
        /// <summary>
        /// 通讯方式实例，用于与 PLC 进行数据交换
        /// </summary>
        private Func<IClientCommunication> _communication;
        private ProtocolRegistry.Registration _registration;
        private DataFormat? _format;

        /// <summary>
        /// 协议私有选项（机型、字节序、机架槽号……）。在 <see cref="Build"/> 里交给协议应用，
        /// 所以与 UseProtocol 的先后顺序无所谓。
        /// </summary>
        private ProtocolOptions _options = new ProtocolOptions();

        /// <summary>
        /// 设置协议私有选项。键的含义见 <see cref="PlcTest.Protocols.ProtocolOptionCatalog"/>；
        /// 协议不认识的多余键会被忽略，不会抛异常。
        /// </summary>
        /// <param name="options">选项集，可传 null 表示不设置</param>
        /// <returns>构建器本身，便于链式调用</returns>
        public PlcClientBuilder UseOptions(ProtocolOptions options)
        {
            _options = options ?? new ProtocolOptions();
            return this;
        }

        /// <summary>
        /// 设置单个选项，等价于 <c>UseOptions(new ProtocolOptions().Set(key, value))</c>，便于调用方按需拼。
        /// </summary>
        public PlcClientBuilder SetOption(string key, object value)
        {
            _options.Set(key, value);
            return this;
        }

        #region 通讯方式
        /// <summary>
        /// 使用TCP通讯方式，指定PLC的IP地址和端口号
        /// </summary>
        /// <param name="ip">IP地址</param>
        /// <param name="port">端口号</param>
        /// <returns></returns>
        public PlcClientBuilder UseTcp(string ip, int port)
        {
            _communication = () => new TcpClientCommunication(ip, port);
            return this;
        }
        /// <summary>
        /// 使用串口通讯方式，指定串口名称、波特率、校验位、数据位和停止位
        /// </summary>
        /// <param name="portName">串口号</param>
        /// <param name="baudRate">波特率</param>
        /// <param name="parity">校验位</param>
        /// <param name="dataBits">数据位</param>
        /// <param name="stopBits">停止位</param>
        /// <returns></returns>
        public PlcClientBuilder UseSerial(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits)
        {
            _communication = () => new SerialPortClientCommunication(portName, baudRate, parity, dataBits, stopBits);
            return this;
        }
        #endregion

        /// <summary>通过统一登记选择协议，再次选择时清除上一协议的便捷参数。</summary>
        public PlcClientBuilder UseProtocol(ProtocolType protocol)
        {
            _registration = ProtocolRegistry.Get(protocol);
            _format = null;
            return this;
        }

        #region 通讯协议（三菱 MC）
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的1E帧 Binary 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc1EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc1EBinary);
        }
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的1E帧 ASCII 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc1EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc1EAscii);
        }
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的3E帧 Binary 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc3EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc3EBinary);
        }
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的3E帧 ASCII 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc3EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc3EAscii);
        }
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的4E帧 Binary 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc4EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc4EBinary);
        }
        /// <summary>
        /// 三菱PLC通讯协议，使用MC协议的4E帧 ASCII 模式进行数据交换
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseMelsecMc4EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc4EAscii);
        }
        #endregion

        #region 通讯协议（汇川 Modbus）
        /// <summary>
        /// 汇川PLC通讯协议，使用Modbus TCP协议进行数据交换
        /// </summary>
        /// <param name="format">32 位数据的排列方式，默认低字在前（CDAB）</param>
        /// <returns></returns>
        public PlcClientBuilder UseInovanceModbusTcp(DataFormat format = DataFormat.CDAB)
        {
            UseProtocol(ProtocolType.InovanceModbusTcp);
            _format = format;
            return this;
        }
        /// <summary>
        /// 汇川PLC通讯协议，使用Modbus RTU协议进行数据交换
        /// </summary>
        /// <param name="format">32 位数据的排列方式，默认低字在前（CDAB）</param>
        /// <returns></returns>
        public PlcClientBuilder UseInovanceModbusRtu(DataFormat format = DataFormat.CDAB)
        {
            UseProtocol(ProtocolType.InovanceModbusRtu);
            _format = format;
            return this;
        }
        #endregion

        #region 通讯协议（欧姆龙 FINS）
        /// <summary>
        /// 欧姆龙PLC通讯协议，使用 FINS/TCP 进行数据交换。
        /// 建连后需做节点地址握手，<see cref="Build()"/> 会自动换成 OmronPlcClient。
        /// </summary>
        /// <param name="format">32 位数据的排列方式，默认低字在前（CDAB）</param>
        /// <returns></returns>
        public PlcClientBuilder UseOmronFinsTcp(DataFormat format = DataFormat.CDAB)
        {
            UseProtocol(ProtocolType.OmronFinsTcp);
            _format = format;
            return this;
        }
        #endregion

        #region 通讯协议（西门子 S7）
        /// <summary>
        /// 西门子PLC通讯协议，使用S7协议进行数据交换。
        /// </summary>
        /// <returns></returns>
        public PlcClientBuilder UseSiemensS71200()
        {
            return UseProtocol(ProtocolType.SiemensS71200);
        }
        #endregion

        #region 构建客户端
        /// <summary>
        /// 按会话能力分派专用客户端。显式选项优先于便捷参数。
        /// </summary>
        /// <returns>已配置好的客户端</returns>
        /// <exception cref="InvalidOperationException">通讯方式或协议未配置</exception>
        public IPlcClient Build()
        {
            if (_communication == null)
            {
                throw new InvalidOperationException("请先配置通讯方式（UseTcp / UseSerial）。");
            }
            if (_registration == null)
            {
                throw new InvalidOperationException("请先选择协议（UseProtocol 或 UseMelsecMc3EBinary 等）。");
            }

            var protocol = _registration.CreateClientProtocol();
            if (_format.HasValue && protocol is IDataFormatConfigurable configurable)
                configurable.DataFormat = _format.Value;
            (protocol as IProtocolOptionHost)?.ApplyOptions(_options);

            var communication = _communication();
            if (protocol is IOmronFinsClientProtocol) return new OmronPlcClient(communication, protocol);
            if (protocol is IS7SessionProtocol) return new S7PlcClient(communication, protocol);
            return new CommunicationPlcClient(communication, protocol);
        }
        #endregion
    }
}
