using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

public record Material(Texture2D Albedo, Texture2D Normal, Texture2D Orm);

// Všechny textury se počítají při startu z procedurálního šumu (bez souborů).
public static class ProceduralTextures
{
    private record struct Sample(float Height, Vector3 Color, float Occlusion, float Roughness, float Metal);

    public static Material Create(GraphicsDevice device, Surface surface)
    {
        int size = surface is Surface.Ground or Surface.Gravel ? 512 : 256;
        var samples = new Sample[size * size];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
                samples[y * size + x] = Evaluate(surface, (x + 0.5f) / size, (y + 0.5f) / size);
        });

        float strength = surface switch
        {
            Surface.Gravel => 9f, Surface.Plaster => 4.5f, Surface.Roof => 8f, Surface.Bark => 8f,
            Surface.Ground => 5.5f, Surface.Wood => 5f, Surface.Leaves => 5f,
            Surface.Metal => 0.8f, Surface.Glow => 0f, _ => 3.5f
        };

        var albedo = new Color[size * size];
        var normal = new Color[size * size];
        var orm = new Color[size * size];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                var s = samples[i];
                float H(int px, int py) => samples[((py + size) % size) * size + (px + size) % size].Height;
                float dx = (H(x + 1, y) - H(x - 1, y)) * strength * size / 256f;
                float dy = (H(x, y + 1) - H(x, y - 1)) * strength * size / 256f;
                var n = Vector3.Normalize(new Vector3(-dx, -dy, 1));
                albedo[i] = new Color(s.Color);
                normal[i] = new Color(n * 0.5f + new Vector3(0.5f));
                orm[i] = new Color(s.Occlusion, s.Roughness, s.Metal);
            }
        });

        return new Material(Upload(device, albedo, size), Upload(device, normal, size), Upload(device, orm, size));
    }

    public static Texture2D CreateNoise(GraphicsDevice device)
    {
        const int size = 256;
        var data = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float v = Fbm((x + 0.5f) / size, (y + 0.5f) / size, 6, 5, 91);
                data[y * size + x] = new Color(v, v, v);
            }
        return Upload(device, data, size);
    }

    private static Sample Evaluate(Surface surface, float u, float v)
    {
        switch (surface)
        {
            case Surface.Ground:
            {
                float n = Fbm(u, v, 6, 5, 1), fine = Fbm(u, v, 64, 3, 2);
                float h = n * 0.5f + fine * 0.5f;
                var color = Vector3.Lerp(new Vector3(0.62f, 0.55f, 0.40f), new Vector3(1f), Smooth(0.35f, 0.65f, n))
                            * (0.65f + fine * 0.7f);
                return new(h, color, 0.6f + fine * 0.4f, 0.92f, 0);
            }
            case Surface.Gravel:
            {
                var (distance, edge, id) = Cells(u, v, 22, 3);
                float stone = Smooth(0.0f, 0.22f, edge);
                float h = stone * (1 - distance * 0.6f) + Fbm(u, v, 64, 2, 4) * 0.2f;
                return new(h, new Vector3(0.55f + id * 0.6f) * (0.55f + stone * 0.45f),
                           0.3f + stone * 0.7f, 0.75f + id * 0.2f, 0);
            }
            case Surface.Wood:
            {
                float grain = Fbm(u, v * 12, 3, 4, 5);
                float ring = MathF.Abs(MathF.Sin(grain * 30));
                return new(ring * 0.3f + grain * 0.4f, new Vector3(0.65f + ring * 0.25f + grain * 0.3f),
                           0.7f + ring * 0.3f, 0.7f + grain * 0.2f, 0);
            }
            case Surface.Metal:
            {
                float brush = Fbm(u * 24, v, 4, 4, 6), rust = Smooth(0.55f, 0.75f, Fbm(u, v, 5, 5, 7));
                var color = Vector3.Lerp(new Vector3(0.85f + brush * 0.15f), new Vector3(0.55f, 0.33f, 0.22f), rust);
                return new(brush * 0.2f, color, 1, 0.22f + brush * 0.12f + rust * 0.45f, 1 - rust * 0.8f);
            }
            case Surface.Plaster:
            {
                float row = MathF.Floor(v * 12);
                float bu = u * 6 + (row % 2) * 0.5f;
                float joint = Smooth(0.02f, 0.06f, Math.Min(Frac(bu), 1 - Frac(bu)))
                              * Smooth(0.04f, 0.12f, Math.Min(Frac(v * 12), 1 - Frac(v * 12)));
                float n = Fbm(u, v, 32, 4, 8);
                float tone = Hash((int)MathF.Floor(bu) % 6, (int)row, 9);
                return new(joint * 0.6f + n * 0.35f, new Vector3(0.75f + tone * 0.25f + n * 0.15f) * (0.8f + joint * 0.2f),
                           0.6f + joint * 0.4f, 0.85f, 0);
            }
            case Surface.Roof:
            {
                float row = MathF.Floor(v * 10);
                float tu = Frac(u * 8 + (row % 2) * 0.5f), tv = Frac(v * 10);
                float curve = MathF.Sin(tu * MathF.PI);
                float n = Fbm(u, v, 16, 4, 10);
                return new(tv * 0.6f + curve * 0.3f, new Vector3(0.7f + n * 0.5f) * (0.6f + tv * 0.4f),
                           0.45f + tv * 0.55f, 0.55f + n * 0.3f, 0);
            }
            case Surface.Leaves:
            {
                var (distance, edge, id) = Cells(u, v, 14, 11);
                float leaf = Smooth(0, 0.18f, edge);
                return new(leaf * (1 - distance), new Vector3(0.7f + id * 0.45f) * (0.55f + leaf * 0.45f),
                           0.35f + leaf * 0.65f, 0.6f, 0);
            }
            case Surface.Bark:
            {
                float n = Fbm(u * 8, v, 4, 5, 12);
                float crack = Smooth(0.35f, 0.55f, n);
                return new(crack, new Vector3(0.45f + crack * 0.6f), 0.4f + crack * 0.6f, 0.9f, 0);
            }
            default:
                return new(0, Vector3.One, 1, 1, 0);
        }
    }

    private static float Frac(float x) => x - MathF.Floor(x);

    private static float Smooth(float a, float b, float x)
    {
        float t = MathHelper.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    // Hodnotový šum, který na sebe na okrajích navazuje.
    private static float Value(float x, float y, int period, int seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float At(int a, int b) => Hash(((a % period) + period) % period, ((b % period) + period) % period, seed);
        return MathHelper.Lerp(MathHelper.Lerp(At(ix, iy), At(ix + 1, iy), fx),
                               MathHelper.Lerp(At(ix, iy + 1), At(ix + 1, iy + 1), fx), fy);
    }

    private static float Fbm(float u, float v, int period, int octaves, int seed)
    {
        float sum = 0, amplitude = 0.5f, total = 0;
        for (int i = 0; i < octaves; i++)
        {
            int p = period << i;
            sum += Value(u * p, v * p, p, seed + i) * amplitude;
            total += amplitude;
            amplitude *= 0.5f;
        }
        return sum / total;
    }

    // Buněčný šum: vzdálenost ke středu, k hraně buňky a náhodné číslo buňky.
    private static (float, float, float) Cells(float u, float v, int count, int seed)
    {
        float x = u * count, y = v * count;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float first = 9, second = 9, id = 0;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int cx = (ix + i + count) % count, cy = (iy + j + count) % count;
                float dx = ix + i + Hash(cx, cy, seed) - x, dy = iy + j + Hash(cx, cy, seed + 1) - y;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d < first) { second = first; first = d; id = Hash(cx, cy, seed + 2); }
                else if (d < second) second = d;
            }
        return (first, second - first, id);
    }

    private static Texture2D Upload(GraphicsDevice device, Color[] data, int size)
    {
        var texture = new Texture2D(device, size, size, true, SurfaceFormat.Color);
        for (int level = 0; size > 0; level++)
        {
            texture.SetData(level, null, data, 0, size * size);
            int half = size / 2;
            if (half > 0)
            {
                var next = new Color[half * half];
                for (int y = 0; y < half; y++)
                    for (int x = 0; x < half; x++)
                    {
                        int i = y * 2 * size + x * 2;
                        next[y * half + x] = new Color(
                            (data[i].R + data[i + 1].R + data[i + size].R + data[i + size + 1].R) / 4,
                            (data[i].G + data[i + 1].G + data[i + size].G + data[i + size + 1].G) / 4,
                            (data[i].B + data[i + 1].B + data[i + size].B + data[i + size + 1].B) / 4);
                    }
                data = next;
            }
            size = half;
        }
        return texture;
    }
}
