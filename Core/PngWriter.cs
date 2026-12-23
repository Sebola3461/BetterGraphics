using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BetterGraphics.Core
{
    // PNG RGB de 8 bits em código gerenciado: roda fora da thread do jogo, e a imagem de até 100 MB não entra no heap do
    // Il2Cpp, onde faria crescer a pausa de coleta de lixo do jogo.
    public static class PngWriter
    {
        const int BytesPerPixel = 3;
        const byte SubFilter = 1;
        static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        static readonly uint[] CrcTable = BuildCrcTable();

        // readRow(linha, destino): preenche a linha, contada de cima para baixo, em RGB.
        public static void Write(Stream output, int width, int height, Action<int, byte[]> readRow)
        {
            output.Write(Signature);
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
            header[8] = 8;
            header[9] = 2;
            WriteChunk(output, "IHDR", header);
            using (var pixels = Compress(width, height, readRow)) WriteChunk(output, "IDAT", pixels.GetBuffer().AsSpan(0, (int)pixels.Length));
            WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
        }

        static MemoryStream Compress(int width, int height, Action<int, byte[]> readRow)
        {
            var compressed = new MemoryStream();
            var row = new byte[width * BytesPerPixel];
            var filtered = new byte[row.Length + 1];
            filtered[0] = SubFilter;
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            for (int y = 0; y < height; y++)
            {
                readRow(y, row);
                for (int i = 0; i < row.Length; i++) filtered[i + 1] = (byte)(row[i] - (i >= BytesPerPixel ? row[i - BytesPerPixel] : 0));
                zlib.Write(filtered);
            }
            return compressed;
        }

        static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            output.Write(number);
            var name = Encoding.ASCII.GetBytes(type);
            output.Write(name);
            output.Write(data);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~UpdateCrc(UpdateCrc(uint.MaxValue, name), data));
            output.Write(number);
        }

        static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
        {
            foreach (byte value in data) crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < table.Length; n++)
            {
                uint c = n;
                for (int bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }
    }
}
