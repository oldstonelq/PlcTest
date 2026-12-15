using PlcTest.Client.ClientInterface;
using PlcTest.Models;
using System;

namespace PlcTest.Client.PlcClient.Siemens
{
    /// <summary>
    /// 西门子 S7 客户端。
    /// 与其它厂商的差别只有一处：TCP 建连后还要做 COTP 连接与 Setup Communication 两段握手，
    /// 其余 8 个读写方法全部复用 <see cref="CommunicationPlcClient"/>，不再重复实现。
    /// </summary>
    public class S7PlcClient : CommunicationPlcClient
    {
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="comm">通讯方式</param>
        /// <param name="protocol">S7 协议实现；必须实现 <see cref="IS7SessionProtocol"/> 才能握手</param>
        public S7PlcClient(IClientCommunication comm, IPlcClientProtocol protocol)
            : base(comm, protocol)
        {
            if (!(protocol is IS7SessionProtocol))
            {
                // 传错了协议就别等到 Connect 才发现「TCP 连上了但读不到」
                throw new ArgumentException("S7PlcClient 需要实现了 IS7SessionProtocol 的协议实现", nameof(protocol));
            }
        }

        /// <summary>
        /// 两段握手：COTP 连接（0xE0）→ Setup Communication（0xF0，协商 PDU 长度）。
        /// 每次都重新握手：TCP 会话已经换了，旧会话的协商结果不能沿用。
        /// </summary>
        protected override Result<bool> EstablishSession()
        {
            var s7 = (IS7SessionProtocol)_communicationProtocol;

            try
            {
                // 1) COTP 连接
                byte[] cotpRequest = s7.BuildCotpConnectRequest();
                if (!TrySendAndReceive(cotpRequest, out var cotpResponse, out var error, out var kind))
                    return Result<bool>.Fail("S7 COTP 连接失败: " + error, kind);

                if (!s7.TryParseCotpConnectResponse(cotpResponse, out error))
                {
                    return Result<bool>.Fail(error, ErrorKind.Protocol);
                }
                RaiseCommMessage("S7 COTP 连接已建立");

                // 2) Setup Communication
                byte[] setupRequest = s7.BuildSetupCommunicationRequest();
                if (!TrySendAndReceive(setupRequest, out var setupResponse, out error, out kind))
                    return Result<bool>.Fail("S7 Setup Communication 失败: " + error, kind);

                int pduLength;
                if (!s7.TryParseSetupCommunicationResponse(setupResponse, out pduLength, out error))
                {
                    return Result<bool>.Fail(error, ErrorKind.Protocol);
                }
                RaiseCommMessage($"S7 会话已建立：协商 PDU 长度 {pduLength} 字节");
                return Result<bool>.Success(true);
            }
            catch (Exception ex)
            {
                return Result<bool>.Fail("S7 建链握手异常: " + ex.Message, ErrorKind.Protocol);
            }
        }
    }
}
