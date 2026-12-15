using System;
using System.IO;

namespace PlcTest.Protocols
{
    /// <summary>一条连接独占一个缓冲。每次只消费一帧，余量可能是下一帧的任意前缀。</summary>
    internal sealed class StreamFrameBuffer
    {
        // 长度字段至多 16 位，另留出外层头。未知长度的协议不按输入无限扩容。
        private const int MaxFrameSize = ushort.MaxValue + 32;
        private byte[] _bytes = new byte[4096];
        private int _count;

        internal byte[] ReadFrame(Func<byte[], int, int> resolve, Func<byte[], int, int, int> read,
            Func<bool> waitForMore)
        {
            int length = 0;
            while (true)
            {
                if (length == 0 && _count > 0)
                {
                    try { length = resolve(_bytes, _count); }
                    catch (Exception ex) { throw new InvalidDataException("协议帧长解析失败", ex); }
                    if (length < -1 || length > MaxFrameSize)
                        throw new InvalidDataException("帧头非法或长度超限");
                    if (length > _bytes.Length) Array.Resize(ref _bytes, length);
                }

                if (length > 0 && _count >= length) return Take(length);
                if (length == -1 && !waitForMore()) return Take(_count);
                if (_count == _bytes.Length) throw new InvalidDataException("未能确定帧边界，缓冲区已满");
                int limit = length > 0 ? length : _bytes.Length;
                int received = read(_bytes, _count, limit - _count);
                if (received <= 0) return null; // 断开时绝不把半帧当成请求处理
                _count += received;
            }
        }

        private byte[] Take(int length)
        {
            var frame = new byte[length];
            Buffer.BlockCopy(_bytes, 0, frame, 0, length);
            _count -= length;
            if (_count > 0) Buffer.BlockCopy(_bytes, length, _bytes, 0, _count);
            return frame;
        }
    }
}
