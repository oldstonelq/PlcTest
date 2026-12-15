using PlcTest.Client.ClientInterface;
using PlcTest.Protocols;
using System.Threading;

namespace PlcTest.Client.ClientCommunication
{
    /// <summary>
    /// 一帧响应的组装策略：先按协议给出的帧长读满，协议判不出长度时才回退到空闲判据。
    /// <para>
    /// TCP 与串口的差异（阻塞读、可读字节数、异常文案）由 <see cref="IFrameTransport"/> 承担，
    /// 这里只保留「怎么凑齐一帧」这一份实现——两端各写一遍时，改一处漏一处就会变成
    /// 「TCP 正常、串口卡住」这类只在现场才暴露的问题。
    /// </para>
    /// </summary>
    internal static class ResponseFrameAssembler
    {
        /// <summary>
        /// 串口默认缓冲区大小
        /// </summary>
        internal const int MaxBufferLength = 4096;

        /// <summary>
        /// 拼接后续分片时的轮询间隔 ms
        /// </summary>
        private const int IdleWaitMs = 20;

        /// <summary>
        /// 连续多少次没有新数据即认为一帧已收全（20 ms × 3 = 60 ms 兜底）
        /// </summary>
        private const int MaxIdleRounds = 3;

        internal static byte[] ReadFrame(byte[] request, ResponseFrameLengthResolver resolver,
            IFrameTransport transport, StreamFrameBuffer buffer = null)
        {
            var frames = buffer ?? new StreamFrameBuffer();
            var frame = frames.ReadFrame(
                (bytes, count) => resolver == null ? -1 : resolver(request, bytes, count),
                (bytes, offset, count) => transport.Read(bytes, offset, count, offset == 0),
                () => WaitForMore(transport));
            if (frame == null) throw new System.IO.EndOfStreamException(transport.EmptyResponseMessage);
            return frame;
        }

        private static bool WaitForMore(IFrameTransport transport)
        {
            for (int i = 0; i < MaxIdleRounds && !transport.HasPendingData; i++)
                Thread.Sleep(IdleWaitMs);
            return transport.HasPendingData;
        }
    }

    /// <summary>
    /// 帧组装所需的传输层能力：阻塞读一段、是否还有待读字节、读不到数据时的提示文案。
    /// <para>
    /// 实现方负责把底层异常（IOException / TimeoutException / InvalidOperationException）
    /// 翻译成面向用户的中文提示，组装器不关心底层是 TCP 还是串口。
    /// </para>
    /// </summary>
    internal interface IFrameTransport
    {
        /// <summary>
        /// 阻塞读取一段数据。
        /// </summary>
        /// <param name="buffer">目标缓冲区</param>
        /// <param name="offset">写入起点</param>
        /// <param name="count">最多读取字节数</param>
        /// <param name="firstRead">是否为本帧的首段读取；用来区分「设备没响应」与「帧未收全」两种提示</param>
        /// <returns>实际读取字节数；返回 0 表示对端已断开</returns>
        int Read(byte[] buffer, int offset, int count, bool firstRead);

        /// <summary>
        /// 当前是否已有可立即读取的数据（非阻塞探询，用于空闲判据）
        /// </summary>
        bool HasPendingData { get; }

        /// <summary>
        /// 读不到数据时的提示文案
        /// </summary>
        string EmptyResponseMessage { get; }
    }
}
