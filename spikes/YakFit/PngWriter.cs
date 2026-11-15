using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace YakFit;

/// <summary>
/// A minimal PNG encoder for <c>--dump-diff</c>, BCL only: 8-bit RGBA (colour type 6), no interlace, the signature,
/// IHDR, one IDAT (every scanline with filter byte 0, compressed with <see cref="ZLibStream"/>) and IEND. The chunk
/// CRC-32 is hand-rolled (polynomial 0xEDB88320) because System.IO.Hashing is not referenced and cannot be added
/// offline. Only the running program writes files; the repo holds no PNG.
/// </summary>
public static class PngWriter
{
    /// <summary>The 8-byte PNG file signature.</summary>
    public static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>The image as PNG bytes: each channel round(c·255), clamped to 0..255; row 0 is the top row.</summary>
    public static byte[] Encode(RgbaImage image)
    {
        var w = image.Width;
        var h = image.Height;

        // Raw scanlines: one filter byte (0, None) then w RGBA pixels.
        var raw = new byte[h * (1 + (w * 4))];
        var o = 0;
        for (var y = 0; y < h; y++)
        {
            raw[o++] = 0;
            for (var x = 0; x < w; x++)
            {
                var p = image[x, y];
                raw[o++] = ToByte(p.X);
                raw[o++] = ToByte(p.Y);
                raw[o++] = ToByte(p.Z);
                raw[o++] = ToByte(p.W);
            }
        }

        byte[] idat;
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw, 0, raw.Length);
            }

            idat = compressed.ToArray();
        }

        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(0, 4), (uint)w);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4, 4), (uint)h);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // colour type: truecolour with alpha
        ihdr[10] = 0; // compression: deflate
        ihdr[11] = 0; // filter method 0
        ihdr[12] = 0; // no interlace

        using var png = new MemoryStream();
        png.Write(Signature, 0, Signature.Length);
        WriteChunk(png, "IHDR", ihdr);
        WriteChunk(png, "IDAT", idat);
        WriteChunk(png, "IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    /// <summary>Writes <see cref="Encode"/>'s bytes to <paramref name="path"/>.</summary>
    public static void Write(string path, RgbaImage image) => File.WriteAllBytes(path, Encode(image));

    /// <summary>CRC-32 (ISO-HDLC, as PNG uses: reflected polynomial 0xEDB88320, init and final xor 0xFFFFFFFF).</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var header = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0, 4), (uint)data.Length);
        Encoding.ASCII.GetBytes(type.AsSpan(), header.AsSpan(4, 4));
        stream.Write(header, 0, header.Length);
        stream.Write(data, 0, data.Length);

        // The CRC covers the chunk type and data, not the length.
        var typeAndData = new byte[4 + data.Length];
        Array.Copy(header, 4, typeAndData, 0, 4);
        Array.Copy(data, 0, typeAndData, 4, data.Length);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typeAndData));
        stream.Write(crc, 0, crc.Length);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (var n = 0u; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static byte ToByte(float v) => float.IsNaN(v) ? (byte)0 : (byte)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);
}
