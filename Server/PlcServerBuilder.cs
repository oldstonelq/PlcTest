using PlcTest.Models;
using PlcTest.Protocols;
using PlcTest.Server.ServerCommunication;
using PlcTest.Server.ServerInterface;
using System;
using System.IO.Ports;

namespace PlcTest.Server
{
    /// <summary>
    /// 保存配置和工厂，每次 Build 都创建独立的协议与传输。
    /// </summary>
    public class PlcServerBuilder
    {
        /// <summary>
        /// 服务端通讯方式实例
        /// </summary>
        private Func<IServerCommunication> _communication;
        private ProtocolRegistry.Registration _registration;
        private InovanceCpuModel? _cpuModel;

        #region 通讯方式
        /// <summary>
        /// 使用TCP通讯方式，指定监听的IP地址和端口号
        /// </summary>
        /// <param name="ip">IP地址</param>
        /// <param name="port">端口号</param>
        /// <returns></returns>
        public PlcServerBuilder UseTcp(string ip, int port)
        {
            _communication = () => new TcpServerCommunication(ip, port);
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
        public PlcServerBuilder UseSerial(string portName, int baudRate, Parity parity, int dataBits, StopBits stopBits)
        {
            _communication = () => new SerialServerCommunication(portName, baudRate, parity, dataBits, stopBits);
            return this;
        }
        #endregion

        /// <summary>通过统一登记选择协议，再次选择时清除上一协议的便捷参数。</summary>
        public PlcServerBuilder UseProtocol(ProtocolType protocol)
        {
            _registration = ProtocolRegistry.Get(protocol);
            _cpuModel = null;
            return this;
        }

        #region 通讯协议（三菱 MC）
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的3E帧Binary模式模拟PLC
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc3EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc3EBinary);
        }
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的3E帧ASCII模式模拟PLC
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc3EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc3EAscii);
        }
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的4E帧Binary模式模拟PLC
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc4EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc4EBinary);
        }
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的4E帧ASCII模式模拟PLC
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc4EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc4EAscii);
        }
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的1E帧Binary模式模拟PLC（无外层头，适合串口/直接帧）
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc1EBinary()
        {
            return UseProtocol(ProtocolType.MelsecMc1EBinary);
        }
        /// <summary>
        /// 三菱PLC服务端协议，使用MC协议的1E帧ASCII模式模拟PLC（无外层头，适合串口/直接帧）
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseMelsecMc1EAscii()
        {
            return UseProtocol(ProtocolType.MelsecMc1EAscii);
        }
        #endregion

        #region 通讯协议（汇川 Modbus）
        /// <summary>
        /// 汇川 PLC 服务端，使用 Modbus TCP 从站模拟（功能码 01/03/05/06/0F/10）
        /// </summary>
        /// <param name="cpuModel">机型：影响支持的软元件区域（Easy 比 H3U 少一半）</param>
        /// <returns></returns>
        public PlcServerBuilder UseInovanceModbusTcp(InovanceCpuModel cpuModel = InovanceCpuModel.H3U)
        {
            UseProtocol(ProtocolType.InovanceModbusTcp);
            _cpuModel = cpuModel;
            return this;
        }
        /// <summary>
        /// 汇川 PLC 服务端，使用 Modbus RTU 从站模拟（功能码 01/03/05/06/0F/10，带 CRC16）
        /// </summary>
        /// <param name="cpuModel">机型：影响支持的软元件区域（Easy 比 H3U 少一半）</param>
        /// <returns></returns>
        public PlcServerBuilder UseInovanceModbusRtu(InovanceCpuModel cpuModel = InovanceCpuModel.H3U)
        {
            UseProtocol(ProtocolType.InovanceModbusRtu);
            _cpuModel = cpuModel;
            return this;
        }
        #endregion

        #region 通讯协议（欧姆龙 FINS）
        /// <summary>
        /// 欧姆龙 PLC 服务端，使用 FINS/TCP 从站模拟（含节点地址握手，支持 0101 读 / 0102 写）
        /// </summary>
        /// <returns></returns>
        public PlcServerBuilder UseOmronFinsTcp()
        {
            return UseProtocol(ProtocolType.OmronFinsTcp);
        }

        /// <summary>
        /// 西门子 S7-1200 服务端协议。
        /// 服务端按字节模拟 I / Q / M，按块号分配 DB。
        /// </summary>
        /// <returns>构建器本身</returns>
        public PlcServerBuilder UseSiemensS71200()
        {
            return UseProtocol(ProtocolType.SiemensS71200);
        }
        #endregion

        /// <summary>
        /// 选项优先于 UseInovanceModbusTcp 等便捷方法的机型参数。
        /// </summary>
        private ProtocolOptions _options = new ProtocolOptions();

        /// <summary>
        /// 设置协议私有选项；服务端不认识的多余键会被忽略。
        /// </summary>
        /// <param name="options">选项集，可传 null</param>
        /// <returns>构建器本身，便于链式调用</returns>
        public PlcServerBuilder UseOptions(ProtocolOptions options)
        {
            _options = options ?? new ProtocolOptions();
            return this;
        }

        #region 构建服务端
        /// <summary>
        /// 构建服务端实例：协议族的配对由登记工厂负责。
        /// </summary>
        /// <returns>服务端实例</returns>
        /// <exception cref="InvalidOperationException">通讯方式或协议未配置</exception>
        public IPlcServer Build()
        {
            if (_communication == null)
            {
                throw new InvalidOperationException("未配置服务端通讯方式，请先调用 UseTcp 或 UseSerial");
            }
            if (_registration == null)
            {
                throw new InvalidOperationException(
                    "未配置服务端协议，请先调用 UseProtocol(...) 或 UseMelsecMc3EBinary / UseInovanceModbusTcp / UseOmronFinsTcp 等");
            }

            var options = _options.Clone();
            if (_cpuModel.HasValue && !options.Contains("CpuModel")) options.Set("CpuModel", _cpuModel.Value);
            return _registration.CreateServer(_communication(), options);
        }
        #endregion
    }
}
