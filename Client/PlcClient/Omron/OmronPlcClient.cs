using PlcTest.Client.ClientInterface;
using PlcTest.Models;
using System;

namespace PlcTest.Client.PlcClient.Omron
{
    /// <summary>
    /// 欧姆龙 FINS/TCP 客户端。
    /// 与其它厂商的差别只有一处：TCP 建连后必须先做节点地址握手，
    /// 其余 8 个读写方法全部复用 <see cref="CommunicationPlcClient"/>，不再重复实现。
    /// </summary>
    public class OmronPlcClient : CommunicationPlcClient
    {
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="comm">通讯方式</param>
        /// <param name="protocol">FINS 协议实现；必须实现 <see cref="IOmronFinsClientProtocol"/> 才能握手</param>
        public OmronPlcClient(IClientCommunication comm, IPlcClientProtocol protocol)
            : base(comm, protocol)
        {
            if (!(protocol is IOmronFinsClientProtocol))
            {
                // 传错了协议就别等到 Connect 才发现「连上了但读不到」
                throw new ArgumentException("OmronPlcClient 需要实现了 IOmronFinsClientProtocol 的协议实现", nameof(protocol));
            }
        }

        /// <summary>
        /// 节点地址握手：发 20 字节请求，从 24 字节响应里取回本机与 PLC 的节点号。
        /// </summary>
        protected override Result<bool> EstablishSession()
        {
            var fins = (IOmronFinsClientProtocol)_communicationProtocol;

            try
            {
                byte[] request = fins.BuildHandshakeFrame();
                if (!TrySendAndReceive(request, out var response, out var error, out var kind))
                    return Result<bool>.Fail("FINS 节点地址握手失败: " + error, kind);

                byte sa1;
                byte da1;
                if (!fins.TryParseHandshakeResponse(response, out sa1, out da1, out error))
                {
                    return Result<bool>.Fail(error, ErrorKind.Protocol);
                }

                RaiseCommMessage($"FINS 节点地址握手成功：本机节点 {sa1}，PLC 节点 {da1}");
                return Result<bool>.Success(true);
            }
            catch (Exception ex)
            {
                return Result<bool>.Fail("FINS 节点地址握手异常: " + ex.Message, ErrorKind.Protocol);
            }
        }
    }
}
