using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;
using Microsoft.Extensions.Logging;

namespace EsphomeNetdaemonServer
{
    public record RawMsg(int MsgType, byte[] Payload);

    public interface IFramingHelpers
    {
        Task<RawMsg> ReadRawPlaintext(NetworkStream s);
        Task<T> ReadPlaintext<T>(NetworkStream s) where T : IMessage<T>, new();
        Task WritePlaintext(NetworkStream s, IMessage msg, int messageType);
    }

    public class FramingHelpers : IFramingHelpers
    {
        private readonly ILogger<FramingHelpers> _logger;

        public FramingHelpers(ILogger<FramingHelpers> logger)
        {
            _logger = logger;
        }

        public async Task<RawMsg> ReadRawPlaintext(NetworkStream s)
        {
            int ind = s.ReadByte();
            if (ind != 0x00) throw new IOException("Unexpected indicator");

            var sizeBytes = new List<byte>();
            int shift = 0, size = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                sizeBytes.Add((byte)b);
                size |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }

            var typeBytes = new List<byte>();
            shift = 0; int msgType = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                typeBytes.Add((byte)b);
                msgType |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }

            var payload = new byte[size];
            await s.ReadExactlyAsync(payload);

            try
            {
                string sizeHex = BitConverter.ToString(sizeBytes.ToArray());
                string typeHex = BitConverter.ToString(typeBytes.ToArray());
                string payloadHex = BitConverter.ToString(payload.Length > 0 ? payload.Take(Math.Min(32, payload.Length)).ToArray() : new byte[0]);
                _logger.LogInformation("Received raw msgType={msgType} size={size} sizeBytes={sizeBytes} typeBytes={typeBytes} payloadPrefix={payload}", msgType, size, sizeHex, typeHex, payloadHex);
            }
            catch { }

            return new RawMsg(msgType, payload);
        }

        public async Task<T> ReadPlaintext<T>(NetworkStream s) where T : IMessage<T>, new()
        {
            int ind = s.ReadByte();
            if (ind != 0x00) throw new IOException("Unexpected indicator");

            var sizeBytes = new List<byte>();
            int shift = 0; int size = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                sizeBytes.Add((byte)b);
                size |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }

            var typeBytes = new List<byte>();
            shift = 0; int msgType = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                typeBytes.Add((byte)b);
                msgType |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }

            byte[] payload = new byte[size];
            await s.ReadExactlyAsync(payload);

            var parser = new MessageParser<T>(() => new T());
            var msg = parser.ParseFrom(payload);
            try
            {
                string sizeHex = BitConverter.ToString(sizeBytes.ToArray());
                string typeHex = BitConverter.ToString(typeBytes.ToArray());
                string payloadHex = BitConverter.ToString(payload.Length > 0 ? payload.Take(Math.Min(32, payload.Length)).ToArray() : new byte[0]);
                _logger.LogInformation("Received {typeName} (msgType={msgType}, size={size}) sizeBytes={sizeBytes} typeBytes={typeBytes} payloadPrefix={payload}", typeof(T).Name, msgType, size, sizeHex, typeHex, payloadHex);
            }
            catch { }
            return msg;
        }

        public async Task WritePlaintext(NetworkStream s, IMessage msg, int messageType)
        {
            byte[] payload = msg.ToByteArray();
            await s.WriteAsync(new byte[] { 0x00 });
            await WriteVarint(s, payload.Length);
            await WriteVarint(s, messageType);
            await s.WriteAsync(payload);
            await s.FlushAsync();
            try
            {
                _logger.LogInformation("Sent {name} (type={type}, size={size})", msg.Descriptor.Name, messageType, payload.Length);
            }
            catch { }
        }

        public int ReadVarint(NetworkStream s)
        {
            int shift = 0, result = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new EndOfStreamException();
                result |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            return result;
        }

        public async Task WriteVarint(NetworkStream s, int value)
        {
            uint v = (uint)value;
            while (v >= 0x80)
            {
                await s.WriteAsync(new[] { (byte)(v | 0x80) });
                v >>= 7;
            }
            await s.WriteAsync(new[] { (byte)v });
        }
    }
}
