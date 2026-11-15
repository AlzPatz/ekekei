using System.IO.Compression;
using System.Numerics;

namespace EkEkEi.Tools;

/// <summary>
/// A small 8-bit RGBA png encoder for frame captures: signature, IHDR, one zlib IDAT of filter-0 scanlines
/// (top row first), IEND. No engine types, so it is testable without a GPU.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>round(clamp(v, 0, 1) * 255); NaN maps to 0.</summary>
    public static byte FloatToByte(float v)
    {
        if (float.IsNaN(v))
        {
            return 0;
        }

        return (byte)Math.Round(Math.Clamp(v, 0f, 1f) * 255f, MidpointRounding.AwayFromZero);
    }

    /// <summary>Normalised RGBA floats (4 per pixel) to bytes.</summary>
    public static byte[] ToBytes(float[] pixels, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        var n = Math.Min(bytes.Length, pixels.Length);
        for (var i = 0; i < n; i++)
        {
            bytes[i] = FloatToByte(pixels[i]);
        }

        return bytes;
    }

    /// <summary>
    /// Normalised RGBA floats (4 per pixel) to bytes as <see cref="ToBytes(float[], int, int)"/>, but every alpha byte
    /// 255: the image as the window shows it (the window copy ignores alpha).
    /// </summary>
    public static byte[] ToOpaqueBytes(float[] pixels, int width, int height)
    {
        var bytes = ToBytes(pixels, width, height);
        for (var i = 3; i < bytes.Length; i += 4)
        {
            bytes[i] = 255;
        }

        return bytes;
    }

    /// <summary>
    /// <see cref="ToOpaqueBytes(float[], int, int)"/> for one Vector4 per pixel (TextureData.Pixels is read through
    /// whichever overload its type selects, as <see cref="ToBytes(Vector4[], int, int)"/>).
    /// </summary>
    public static byte[] ToOpaqueBytes(Vector4[] pixels, int width, int height)
    {
        var bytes = ToBytes(pixels, width, height);
        for (var i = 3; i < bytes.Length; i += 4)
        {
            bytes[i] = 255;
        }

        return bytes;
    }

    /// <summary>Normalised RGBA pixels (one Vector4 per pixel) to bytes.</summary>
    public static byte[] ToBytes(Vector4[] pixels, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        var n = Math.Min(width * height, pixels.Length);
        for (var i = 0; i < n; i++)
        {
            var p = pixels[i];
            bytes[i * 4] = FloatToByte(p.X);
            bytes[i * 4 + 1] = FloatToByte(p.Y);
            bytes[i * 4 + 2] = FloatToByte(p.Z);
            bytes[i * 4 + 3] = FloatToByte(p.W);
        }

        return bytes;
    }

    public static void Write(string path, int width, int height, ReadOnlySpan<byte> rgba) =>
        File.WriteAllBytes(path, Encode(width, height, rgba));

    public static byte[] Encode(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "width and height must be positive");
        }

        var stride = width * 4;
        if (rgba.Length != stride * height)
        {
            throw new ArgumentException($"expected {stride * height} bytes for {width}x{height} RGBA, got {rgba.Length}", nameof(rgba));
        }

        using var output = new MemoryStream();
        output.Write(Signature);

        Span<byte> ihdr = stackalloc byte[13];
        WriteBigEndian(ihdr[0..4], (uint)width);
        WriteBigEndian(ihdr[4..8], (uint)height);
        ihdr[8] = 8;  // bit depth
        ihdr[9] = 6;  // colour type: RGBA
        ihdr[10] = 0; // compression
        ihdr[11] = 0; // filter method
        ihdr[12] = 0; // interlace: none
        WriteChunk(output, "IHDR"u8, ihdr);

        byte[] idat;
        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                ReadOnlySpan<byte> filterNone = [0];
                for (var y = 0; y < height; y++)
                {
                    zlib.Write(filterNone);
                    zlib.Write(rgba.Slice(y * stride, stride));
                }
            }

            idat = compressed.ToArray();
        }

        WriteChunk(output, "IDAT"u8, idat);
        WriteChunk(output, "IEND"u8, ReadOnlySpan<byte>.Empty);
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        WriteBigEndian(word, (uint)data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);

        var crc = 0xFFFFFFFFu;
        crc = UpdateCrc(crc, type);
        crc = UpdateCrc(crc, data);
        WriteBigEndian(word, crc ^ 0xFFFFFFFFu);
        output.Write(word);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var b in bytes)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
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

    private static void WriteBigEndian(Span<byte> b, uint v)
    {
        b[0] = (byte)(v >> 24);
        b[1] = (byte)(v >> 16);
        b[2] = (byte)(v >> 8);
        b[3] = (byte)v;
    }
}
