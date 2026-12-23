using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class PngWriterTests
    {
        static byte Sample(int x, int y, int channel) => (byte)(x * 37 + y * 101 + channel * 59);

        static byte[] Encode(int width, int height)
        {
            using var file = new MemoryStream();
            PngWriter.Write(file, width, height, (y, row) =>
            {
                for (int i = 0; i < row.Length; i++) row[i] = Sample(i / 3, y, i % 3);
            });
            return file.ToArray();
        }

        static byte[] Chunk(byte[] png, string type)
        {
            for (int at = 8; at < png.Length;)
            {
                int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
                if (Encoding.ASCII.GetString(png, at + 4, 4) == type) return png.AsSpan(at + 8, length).ToArray();
                at += length + 12;
            }
            throw new InvalidDataException(type);
        }

        [Fact]
        public void Decoded_pixels_are_the_ones_written()
        {
            const int width = 7, height = 5;
            using var zlib = new ZLibStream(new MemoryStream(Chunk(Encode(width, height), "IDAT")), CompressionMode.Decompress);
            using var raw = new MemoryStream();
            zlib.CopyTo(raw);
            var rows = raw.ToArray();
            int stride = width * 3 + 1;
            Assert.Equal(stride * height, rows.Length);
            for (int y = 0; y < height; y++)
            {
                var row = rows.AsSpan(y * stride + 1, width * 3).ToArray();
                for (int i = 3; i < row.Length; i++) row[i] += row[i - 3];
                Assert.Equal(Enumerable.Range(0, width * 3).Select(i => Sample(i / 3, y, i % 3)), row);
            }
        }

        [Fact]
        public void Header_carries_the_image_size()
        {
            var header = Chunk(Encode(7, 5), "IHDR");
            Assert.Equal(new byte[] { 0, 0, 0, 7, 0, 0, 0, 5, 8, 2, 0, 0, 0 }, header);
        }

        [Fact]
        public void File_ends_with_the_standard_closing_chunk()
        {
            byte[] knownEnd = { 0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0xAE, 0x42, 0x60, 0x82 };
            Assert.Equal(knownEnd, Encode(2, 2)[^12..]);
        }
    }
}
