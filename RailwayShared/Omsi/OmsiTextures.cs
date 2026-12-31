using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Omsi;

// Textury objektů: bmp/png/jpg přes MonoGame, dds a tga vlastním dekodérem. Ke všem se dopočítají mipmapy.
public static class OmsiTextures
{
    public static Texture2D Load(GraphicsDevice device, string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var bytes = File.ReadAllBytes(path);
        var (pixels, width, height) =
            bytes.Length > 128 && bytes[0] == 'D' && bytes[1] == 'D' && bytes[2] == 'S' ? Dds(bytes) :
            extension == ".tga" ? Tga(bytes) : Image(device, bytes);
        return Upload(device, pixels, width, height);
    }

    private static (Color[], int, int) Image(GraphicsDevice device, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var texture = Texture2D.FromStream(device, stream);
        var pixels = new Color[texture.Width * texture.Height];
        texture.GetData(pixels);
        return (pixels, texture.Width, texture.Height);
    }

    private static Texture2D Upload(GraphicsDevice device, Color[] pixels, int width, int height)
    {
        var texture = new Texture2D(device, width, height, true, SurfaceFormat.Color);
        for (int level = 0; level < texture.LevelCount; level++)
        {
            texture.SetData(level, null, pixels, 0, width * height);
            int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            var next = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int x1 = Math.Min(x * 2 + 1, width - 1), y1 = Math.Min(y * 2 + 1, height - 1);
                    Color a = pixels[y * 2 * width + x * 2], b = pixels[y * 2 * width + x1];
                    Color c = pixels[y1 * width + x * 2], d = pixels[y1 * width + x1];
                    next[y * w + x] = new Color((a.R + b.R + c.R + d.R) / 4, (a.G + b.G + c.G + d.G) / 4,
                                                (a.B + b.B + c.B + d.B) / 4, (a.A + b.A + c.A + d.A) / 4);
                }
            (pixels, width, height) = (next, w, h);
        }
        return texture;
    }

    private static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 8192 || height > 8192)
            throw new InvalidDataException("nesmyslný rozměr textury");
    }

    // ---------- DDS ----------

    private static (Color[], int, int) Dds(byte[] data)
    {
        int height = BitConverter.ToInt32(data, 12), width = BitConverter.ToInt32(data, 16);
        CheckSize(width, height);
        uint flags = BitConverter.ToUInt32(data, 80);
        var pixels = new Color[width * height];

        if ((flags & 0x4) != 0)
        {
            var format = System.Text.Encoding.ASCII.GetString(data, 84, 4);
            if (format is not ("DXT1" or "DXT2" or "DXT3" or "DXT4" or "DXT5"))
                throw new InvalidDataException($"DDS formát {format} neumím");
            int offset = 128, blockSize = format == "DXT1" ? 8 : 16;
            var block = new Color[16];
            for (int by = 0; by < height; by += 4)
                for (int bx = 0; bx < width; bx += 4, offset += blockSize)
                {
                    DecodeColors(data, offset + blockSize - 8, block, format == "DXT1");
                    if (format is "DXT2" or "DXT3")
                        for (int i = 0; i < 16; i++)
                            block[i].A = (byte)(((data[offset + i / 2] >> (i % 2 * 4)) & 15) * 17);
                    else if (blockSize == 16) DecodeAlpha(data, offset, block);
                    for (int y = 0; y < 4 && by + y < height; y++)
                        for (int x = 0; x < 4 && bx + x < width; x++)
                            pixels[(by + y) * width + bx + x] = block[y * 4 + x];
                }
        }
        else
        {
            int bits = BitConverter.ToInt32(data, 88), size = bits / 8;
            if (size is < 1 or > 4) throw new InvalidDataException("DDS formát neumím");
            uint r = BitConverter.ToUInt32(data, 92), g = BitConverter.ToUInt32(data, 96);
            uint b = BitConverter.ToUInt32(data, 100), a = (flags & 0x1) != 0 ? BitConverter.ToUInt32(data, 104) : 0;
            if ((flags & 0x20000) != 0) g = b = r;   // odstíny šedi

            int Channel(uint value, uint mask)
            {
                if (mask == 0) return 255;
                int shift = System.Numerics.BitOperations.TrailingZeroCount(mask);
                return (int)(((value & mask) >> shift) * 255UL / (mask >> shift));
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                uint value = 0;
                for (int k = 0; k < size; k++) value |= (uint)data[128 + i * size + k] << (8 * k);
                pixels[i] = new Color(Channel(value, r), Channel(value, g), Channel(value, b), Channel(value, a));
            }
        }
        return (pixels, width, height);
    }

    private static void DecodeColors(byte[] data, int o, Color[] block, bool dxt1)
    {
        ushort c0 = BitConverter.ToUInt16(data, o), c1 = BitConverter.ToUInt16(data, o + 2);
        static Color From565(ushort c) => new((c >> 11) * 255 / 31, ((c >> 5) & 63) * 255 / 63, (c & 31) * 255 / 31);
        static Color Mix(Color a, Color b, int wa, int wb) =>
            new((a.R * wa + b.R * wb) / (wa + wb), (a.G * wa + b.G * wb) / (wa + wb), (a.B * wa + b.B * wb) / (wa + wb));
        Color a = From565(c0), b = From565(c1);
        bool three = dxt1 && c0 <= c1;
        var palette = new[]
        {
            a, b,
            three ? Mix(a, b, 1, 1) : Mix(a, b, 2, 1),
            three ? new Color(0, 0, 0, 0) : Mix(a, b, 1, 2)
        };
        uint codes = BitConverter.ToUInt32(data, o + 4);
        for (int i = 0; i < 16; i++) block[i] = palette[(codes >> (i * 2)) & 3];
    }

    private static void DecodeAlpha(byte[] data, int o, Color[] block)
    {
        var alpha = new int[8];
        alpha[0] = data[o]; alpha[1] = data[o + 1];
        if (alpha[0] > alpha[1])
            for (int i = 1; i < 7; i++) alpha[i + 1] = ((7 - i) * alpha[0] + i * alpha[1]) / 7;
        else
        {
            for (int i = 1; i < 5; i++) alpha[i + 1] = ((5 - i) * alpha[0] + i * alpha[1]) / 5;
            alpha[6] = 0; alpha[7] = 255;
        }
        ulong codes = 0;
        for (int i = 0; i < 6; i++) codes |= (ulong)data[o + 2 + i] << (8 * i);
        for (int i = 0; i < 16; i++) block[i].A = (byte)alpha[(int)((codes >> (i * 3)) & 7)];
    }

    // ---------- TGA ----------

    private static (Color[], int, int) Tga(byte[] data)
    {
        int type = data[2], mapLength = BitConverter.ToUInt16(data, 5), mapBits = data[7];
        int width = BitConverter.ToUInt16(data, 12), height = BitConverter.ToUInt16(data, 14);
        int bits = data[16];
        bool topDown = (data[17] & 0x20) != 0, rle = type >= 9;
        int kind = type & 7;   // 1 paleta, 2 barvy, 3 šedá
        CheckSize(width, height);
        if (kind is < 1 or > 3) throw new InvalidDataException("TGA formát neumím");

        int offset = 18 + data[0];
        Color Read(int at, int depth) => depth switch
        {
            32 => new Color(data[at + 2], data[at + 1], data[at], data[at + 3]),
            24 => new Color(data[at + 2], data[at + 1], data[at]),
            15 or 16 => From555(BitConverter.ToUInt16(data, at)),
            _ => new Color(data[at], data[at], data[at])
        };
        static Color From555(ushort c) => new(((c >> 10) & 31) * 255 / 31, ((c >> 5) & 31) * 255 / 31, (c & 31) * 255 / 31);

        var map = new Color[data[1] == 1 ? mapLength : 0];
        for (int i = 0; i < map.Length; i++, offset += (mapBits + 7) / 8) map[i] = Read(offset, mapBits);

        int size = (bits + 7) / 8;
        Color Pixel(int at) => kind == 1 ? map[data[at]] : Read(at, bits);
        var pixels = new Color[width * height];
        int n = 0;
        void Put(Color color)
        {
            int y = n / width, x = n % width;
            pixels[(topDown ? y : height - 1 - y) * width + x] = color;
            n++;
        }
        while (n < pixels.Length)
        {
            if (!rle) { Put(Pixel(offset)); offset += size; continue; }
            int packet = data[offset++], count = (packet & 127) + 1;
            bool repeat = packet >= 128;
            for (int i = 0; i < count && n < pixels.Length; i++)
            {
                Put(Pixel(offset));
                if (!repeat) offset += size;
            }
            if (repeat) offset += size;
        }
        return (pixels, width, height);
    }
}
