using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using Google.Protobuf;

namespace EsphomeNetdaemonServer
{
    internal static class FramingHelpers
    {
        // small internal helper record used to return raw plaintext frames
        public record RawMsg(int MsgType, byte[] Payload);

        public static async Task<RawMsg> ReadRawPlaintext(NetworkStream s)
        {
            // Read indicator
            int ind = s.ReadByte();
            if (ind != 0x00) throw new IOException("Unexpected indicator");

            // Read varint size (capture raw bytes)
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

            // Read varint message type (capture raw bytes)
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
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Received raw msgType={msgType} size={size} sizeBytes={sizeHex} typeBytes={typeHex} payloadPrefix={payloadHex}");
            }
            catch { }

            return new RawMsg(msgType, payload);
        }

        public static async Task<T> ReadPlaintext<T>(NetworkStream s) where T : IMessage<T>, new()
        {
            // Read indicator (1 byte), expect 0x00
            int ind = s.ReadByte();
            if (ind != 0x00) throw new IOException("Unexpected indicator");

            // Read varint payload size (capture raw bytes)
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

            // Read varint message type (capture raw bytes)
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

            // Read payload
            byte[] payload = new byte[size];
            await s.ReadExactlyAsync(payload);

            var parser = new MessageParser<T>(() => new T());
            var msg = parser.ParseFrom(payload);
            try
            {
                string sizeHex = BitConverter.ToString(sizeBytes.ToArray());
                string typeHex = BitConverter.ToString(typeBytes.ToArray());
                string payloadHex = BitConverter.ToString(payload.Length > 0 ? payload.Take(Math.Min(32, payload.Length)).ToArray() : new byte[0]);
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Received {typeof(T).Name} (msgType={msgType}, size={size}) sizeBytes={sizeHex} typeBytes={typeHex} payloadPrefix={payloadHex}");
            }
            catch { }
            return msg;
        }

        public static async Task WritePlaintext(NetworkStream s, IMessage msg, int messageType)
        {
            // Encode payload
            byte[] payload = msg.ToByteArray();

            // Frame: [0x00][varint(payload.Length)][varint(messageType)][payload]
            await s.WriteAsync(new byte[] { 0x00 });
            await WriteVarint(s, payload.Length);
            await WriteVarint(s, messageType);
            await s.WriteAsync(payload);
            await s.FlushAsync();
            try
            {
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Sent {msg.Descriptor.Name} (type={messageType}, size={payload.Length})");
            }
            catch { }
        }

        // Minimal varint (unsigned) helpers
        public static int ReadVarint(NetworkStream s)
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

        public static async Task WriteVarint(NetworkStream s, int value)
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
