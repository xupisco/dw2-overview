using System.IO.Compression;
using System.Runtime.InteropServices;
using DistantWorlds.Types;
using DistantWorlds2;
using Stride.Graphics;
using static DW2Overview.Snapshot;

namespace DW2Overview;

/// <summary>
/// GET /api/flag?empire=&lt;id&gt; (ours when missing): an empire's flag as a PNG.
///
/// The flags live in the game's content bundles (and other mods', such as Refreshed Flags), not as files, so this
/// reads the texture the game drew it with (Empire.Flag, loaded by LoadFlagIfNecessary) back from the GPU and writes
/// it as a PNG: plain 8-bit RGBA or BGRA, or BC1 / BC3 (DXT1 / DXT5) blocks decoded here. Kept per empire and file.
/// </summary>
internal static class Flags
{
    private static readonly Dictionary<string, byte[]> cache = new();
    private static readonly HashSet<string> told = new();

    public static byte[] Png(string empireParam)
    {
        return Commands.OnGameThread(game =>
        {
            var galaxy = game.Galaxy;
            var empire = short.TryParse(empireParam, out short id)
                ? Safe(() => galaxy?.Empires.GetById(id))
                : (game.Renderer as ScaledRenderer)?.PlayerEmpire;
            if (empire == null)
            {
                return null;
            }
            string file = Safe(() => empire.FlagFilename) ?? "";
            string key = empire.EmpireId + ":" + file;
            if (cache.TryGetValue(key, out var png))
            {
                return png;
            }
            Safe(() => { empire.LoadFlagIfNecessary(game); return 0; });
            var tex = Safe(() => empire.Flag);
            if (tex == null)
            {
                Tell(key, $"Flag {empire.Name}: no texture ({file})");
                return null;
            }
            using var image = tex.GetDataAsImage(game.GraphicsContext.CommandList);
            var pb = image.PixelBuffer[0];
            byte[] rgba = Rgba(pb);
            if (rgba == null)
            {
                Tell(key, $"Flag {empire.Name}: {file}, {pb.Width}x{pb.Height} {pb.Format}: format not read");
                return null;
            }
            png = Encode(pb.Width, pb.Height, rgba);
            cache[key] = png;
            Tell(key, $"Flag {empire.Name}: {file}, {pb.Width}x{pb.Height} {pb.Format}, {png.Length} bytes");
            return png;
        }, 3000);
    }

    private static void Tell(string key, string text)
    {
        if (told.Add(key))
        {
            Log.Info(text);
        }
    }

    /// <summary>The first mip as 8-bit RGBA rows, or null for a format not handled.</summary>
    private static byte[] Rgba(PixelBuffer pb)
    {
        int w = pb.Width, h = pb.Height;
        var src = new byte[pb.BufferStride];
        Marshal.Copy(pb.DataPointer, src, 0, src.Length);
        var dst = new byte[w * h * 4];
        switch (pb.Format)
        {
            case PixelFormat.R8G8B8A8_UNorm:
            case PixelFormat.R8G8B8A8_UNorm_SRgb:
            case PixelFormat.B8G8R8A8_UNorm:
            case PixelFormat.B8G8R8A8_UNorm_SRgb:
            {
                bool bgra = pb.Format is PixelFormat.B8G8R8A8_UNorm or PixelFormat.B8G8R8A8_UNorm_SRgb;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int s = y * pb.RowStride + x * 4, d = (y * w + x) * 4;
                        dst[d] = src[s + (bgra ? 2 : 0)];
                        dst[d + 1] = src[s + 1];
                        dst[d + 2] = src[s + (bgra ? 0 : 2)];
                        dst[d + 3] = src[s + 3];
                    }
                }
                return dst;
            }
            case PixelFormat.BC1_UNorm:
            case PixelFormat.BC1_UNorm_SRgb:
                Blocks(src, w, h, 8, dst, (b, o, px) => Color565Block(b, o, px, true));
                return dst;
            case PixelFormat.BC3_UNorm:
            case PixelFormat.BC3_UNorm_SRgb:
                Blocks(src, w, h, 16, dst, (b, o, px) =>
                {
                    Color565Block(b, o + 8, px, false);
                    AlphaBlock(b, o, px);
                });
                return dst;
            default:
                return null;
        }
    }

    /// <summary>Walks the 4x4 blocks, decoding each into 16 RGBA pixels and placing them.</summary>
    private static void Blocks(byte[] src, int w, int h, int blockSize, byte[] dst, Action<byte[], int, byte[]> decode)
    {
        int bw = (w + 3) / 4, bh = (h + 3) / 4;
        var px = new byte[64];
        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int o = (by * bw + bx) * blockSize;
                if (o + blockSize > src.Length)
                {
                    return;
                }
                decode(src, o, px);
                for (int i = 0; i < 16; i++)
                {
                    int x = bx * 4 + (i & 3), y = by * 4 + (i >> 2);
                    if (x < w && y < h)
                    {
                        System.Buffer.BlockCopy(px, i * 4, dst, (y * w + x) * 4, 4);
                    }
                }
            }
        }
    }

    private static void Color565Block(byte[] b, int o, byte[] px, bool bc1)
    {
        int c0 = b[o] | (b[o + 1] << 8), c1 = b[o + 2] | (b[o + 3] << 8);
        var c = new int[4, 4];
        void Set(int i, int r, int g, int bl, int a) { c[i, 0] = r; c[i, 1] = g; c[i, 2] = bl; c[i, 3] = a; }
        Set(0, (c0 >> 11 & 31) * 255 / 31, (c0 >> 5 & 63) * 255 / 63, (c0 & 31) * 255 / 31, 255);
        Set(1, (c1 >> 11 & 31) * 255 / 31, (c1 >> 5 & 63) * 255 / 63, (c1 & 31) * 255 / 31, 255);
        if (!bc1 || c0 > c1)
        {
            for (int k = 0; k < 3; k++)
            {
                c[2, k] = (2 * c[0, k] + c[1, k]) / 3;
                c[3, k] = (c[0, k] + 2 * c[1, k]) / 3;
            }
            c[2, 3] = c[3, 3] = 255;
        }
        else
        {
            for (int k = 0; k < 3; k++)
            {
                c[2, k] = (c[0, k] + c[1, k]) / 2;
                c[3, k] = 0;
            }
            c[2, 3] = 255;
            c[3, 3] = 0;
        }
        uint bits = (uint)(b[o + 4] | (b[o + 5] << 8) | (b[o + 6] << 16) | (b[o + 7] << 24));
        for (int i = 0; i < 16; i++)
        {
            int idx = (int)(bits >> (2 * i) & 3);
            for (int k = 0; k < 4; k++)
            {
                px[i * 4 + k] = (byte)c[idx, k];
            }
        }
    }

    private static void AlphaBlock(byte[] b, int o, byte[] px)
    {
        int a0 = b[o], a1 = b[o + 1];
        var a = new int[8];
        a[0] = a0;
        a[1] = a1;
        if (a0 > a1)
        {
            for (int i = 1; i < 7; i++)
            {
                a[i + 1] = ((7 - i) * a0 + i * a1) / 7;
            }
        }
        else
        {
            for (int i = 1; i < 5; i++)
            {
                a[i + 1] = ((5 - i) * a0 + i * a1) / 5;
            }
            a[6] = 0;
            a[7] = 255;
        }
        ulong bits = 0;
        for (int i = 0; i < 6; i++)
        {
            bits |= (ulong)b[o + 2 + i] << (8 * i);
        }
        for (int i = 0; i < 16; i++)
        {
            px[i * 4 + 3] = (byte)a[(int)(bits >> (3 * i) & 7)];
        }
    }

    // ---- A minimal PNG: one IDAT, no filtering ----

    private static byte[] Encode(int w, int h, byte[] rgba)
    {
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        BigEndian(ihdr, 0, w);
        BigEndian(ihdr, 4, h);
        ihdr[8] = 8;   // bit depth
        ihdr[9] = 6;   // RGBA
        Chunk(ms, "IHDR", ihdr);
        using (var raw = new MemoryStream())
        {
            using (var z = new ZLibStream(raw, CompressionLevel.Optimal, true))
            {
                for (int y = 0; y < h; y++)
                {
                    z.WriteByte(0);
                    z.Write(rgba, y * w * 4, w * 4);
                }
            }
            Chunk(ms, "IDAT", raw.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var head = new byte[8];
        BigEndian(head, 0, data.Length);
        for (int i = 0; i < 4; i++)
        {
            head[4 + i] = (byte)type[i];
        }
        s.Write(head);
        s.Write(data);
        uint crc = Crc(head.AsSpan(4, 4), 0xFFFFFFFF);
        crc = Crc(data, crc) ^ 0xFFFFFFFF;
        var tail = new byte[4];
        BigEndian(tail, 0, (int)crc);
        s.Write(tail);
    }

    private static readonly uint[] crcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c;
    }).ToArray();

    private static uint Crc(ReadOnlySpan<byte> data, uint crc)
    {
        foreach (byte b in data)
        {
            crc = crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }
        return crc;
    }

    private static void BigEndian(byte[] b, int o, int v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }
}
