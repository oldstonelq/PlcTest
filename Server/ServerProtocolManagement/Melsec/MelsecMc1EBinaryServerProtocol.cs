using PlcTest.Models;
using PlcTest.Server.ServerProtocolManagement;
using PlcTest.Server.ServerInterface;
using System;
using System.Linq;
using System.Collections.Generic;
using PlcTest.Protocols;

namespace PlcTest.Server.ServerProtocolManagement.Melsec
{
    /// <summary>
    /// 三菱 MC 1E 二进制服务端协议实现。
    /// 请求帧（12 字节固定头）：功能码(1) + PLC号(1) + 定时器(2) + 地址(4) + 设备码(2) + 点数(2) + [写数据]；
    /// 响应帧：副标题(1) + 结束码(2) + 数据。
    /// </summary>
    public class MelsecMc1EBinaryServerProtocol : IServerProtocol
    {
        /// <summary>本协议支持的软元件区域（来自 Melsec1EDeviceCatalog）</summary>
        public IReadOnlyList<MemoryArea> GetSupportedAreas()
        {
            return Melsec1EDeviceCatalog.All.Select(spec => spec.Area).ToList();
        }
        /// <summary>
        /// 验证请求报文头（1E 无外层头，只校验长度与功能码）
        /// </summary>
        /// <summary>
        /// 1E 二进制读请求固定 12 字节，写请求按功能码和点数计算数据长度。
        /// </summary>
        public int GetRequestFrameLength(byte[] buffer, int available)
        {
            if (buffer == null || available < 12)
            {
                return 0;
            }

            byte subHeader = buffer[0];
            // 0x00 批量位读、0x01 批量字读，帧长固定 12 字节
            if (subHeader <= 0x01) return 12;
            int points = buffer[10] | (buffer[11] << 8);
            if (subHeader == 0x02) return 12 + (points + 1) / 2;
            return subHeader == 0x03 ? 12 + points * 2 : -2;
        }

        /// <inheritdoc/>
        public bool ValidateRequestHeader(byte[] data)
        {
            if (data == null || data.Length < 12)
                return false;
            // 功能码 0x00/0x01 读、0x02/0x03 写
            return data[0] <= 0x03;
        }

        /// <summary>
        /// 解析请求报文为结构化数据
        /// </summary>
        public RequestInfo ParseRequest(byte[] data)
        {
            var info = new RequestInfo();
            if (data == null || data.Length < 12)
            {
                info.Command = 0;
                return info;
            }

            // 功能码：0/1 读，2/3 写（位/字的区别由软元件区域决定）
            info.Command = data[0] <= 0x01 ? (ushort)0x0401 : (ushort)0x1401;
            // 功能码最低位：0/2 是位读写，1/3 是字读写
            info.IsBit = (data[0] & 0x01) == 0;

            // 起始地址（4 字节小端，24 位有效）
            info.StartAddress = data[4] | (data[5] << 8) | (data[6] << 16);

            // 设备码：2 字节小端（低字节先），高字节为第 1 个 ASCII 字符
            info.DeviceCode = data[8] | (data[9] << 8);
            info.DeviceArea = DecodeDeviceArea(info.DeviceCode);

            // 点数（2 字节小端）
            info.Points = BitConverter.ToUInt16(data, 10);

            // 写入数据区
            if (info.Command == 0x1401 && data.Length > 12)
            {
                info.WriteData = new byte[data.Length - 12];
                Array.Copy(data, 12, info.WriteData, 0, info.WriteData.Length);
            }

            return info;
        }

        /// <summary>
        /// 1E 双字符设备码（12 种）
        /// </summary>
        private static MemoryArea? DecodeDeviceArea(int deviceCode)
        {
            return MelsecServerDeviceMapper.From1E(deviceCode);
        }

        /// <summary>
        /// 构建响应头（1 字节副标题，不含结束码；结束码由 <see cref="BuildEndCodeResponse"/> 提供）
        /// </summary>
        public byte[] BuildResponseHeader(byte[] request, int responseDataLength)
        {
            // 副标题 = 0x80 | 指令码：位读 0x80、字读 0x81、位写 0x82、字写 0x83
            byte command = (request != null && request.Length > 0) ? request[0] : (byte)0x00;
            return new byte[1] { (byte)(0x80 | (command & 0x7F)) };
        }

        /// <summary>
        /// 构建字设备读取响应数据（每个 short → 2 字节，小端）
        /// </summary>
        public byte[] BuildWordReadResponse(short[] words)
        {
            if (words == null || words.Length == 0)
                return new byte[0];

            byte[] data = new byte[words.Length * 2];
            Buffer.BlockCopy(words, 0, data, 0, data.Length);
            return data;
        }

        /// <summary>
        /// 构建位设备读取响应数据（每字节 2 点，高4位=偶数位，低4位=奇数位）
        /// </summary>
        public byte[] BuildBitReadResponse(bool[] bits)
        {
            if (bits == null || bits.Length == 0)
                return new byte[0];

            int byteCount = (bits.Length + 1) / 2;
            byte[] data = new byte[byteCount];

            for (int bIdx = 0; bIdx < byteCount; bIdx++)
            {
                int idx0 = bIdx * 2;
                if (idx0 < bits.Length && bits[idx0])
                    data[bIdx] |= 0x10;

                int idx1 = bIdx * 2 + 1;
                if (idx1 < bits.Length && bits[idx1])
                    data[bIdx] |= 0x01;
            }

            return data;
        }

        /// <summary>
        /// 构建结束码响应数据区（1 字节；1E 的结束代码只有 8 位，与 3E/4E 的 2 字节不同）
        /// </summary>
        public byte[] BuildEndCodeResponse(ushort endCode)
        {
            return new byte[1] { (byte)(endCode & 0xFF) };
        }

        /// <summary>
        /// 从写入数据区解析位数据（每字节 2 点）
        /// </summary>
        public bool[] ParseWriteBits(byte[] data, int points)
        {
            if (data == null || points <= 0)
                return new bool[0];

            bool[] bits = new bool[points];
            int byteCount = (points + 1) / 2;
            for (int bIdx = 0; bIdx < byteCount && bIdx < data.Length; bIdx++)
            {
                int idx0 = bIdx * 2;
                if (idx0 < points)
                    bits[idx0] = (data[bIdx] & 0x10) != 0;

                int idx1 = bIdx * 2 + 1;
                if (idx1 < points)
                    bits[idx1] = (data[bIdx] & 0x01) != 0;
            }
            return bits;
        }

        /// <summary>
        /// 从写入数据区解析字数据（每字 2 字节小端）
        /// </summary>
        public short[] ParseWriteWords(byte[] data, int points)
        {
            if (data == null || points <= 0)
                return new short[0];

            short[] words = new short[points];
            for (int i = 0; i < points; i++)
            {
                int off = i * 2;
                if (data.Length >= off + 2)
                    words[i] = BitConverter.ToInt16(data, off);
            }
            return words;
        }
    }
}
