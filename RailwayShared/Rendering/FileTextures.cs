using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Data;

namespace RailwayShared.Rendering;

// Fotografické PBR textury z data/textures/<složka>/ (soubory z ambientCG).
// Když materiál chybí nebo nejde načíst, použije se procedurální textura.
internal static class FileTextures
{
    private const int Size = 1024;
    private const float Mean = 0.82f;   // průměrný jas; odstín určuje barva modelu

    private record Image(int Width, int Height, Color[] Pixels);

    public static Material? Load(GraphicsDevice device, Surface surface)
    {
        string? name = surface switch
        {
            Surface.Ground => "grass", Surface.Gravel => "gravel",
            Surface.Plaster => "plaster", Surface.Roof => "roof", _ => null
        };
        if (name == null) return null;
        var folder = ProjectPaths.Resolve("data/textures/" + name);
        if (!Directory.Exists(folder)) return null;

        try
        {
            Color[]? Map(string map)
            {
                var file = Directory.EnumerateFiles(folder, "*_" + map + ".*").FirstOrDefault();
                return file == null ? null : Read(device, file);
            }

            var normal = Map("NormalDX");
            if (normal == null) return null;
            var occlusion = Map("AmbientOcclusion");
            var roughness = Map("Roughness");
            var color = Map("Color");

            if (color == null)
            {
                // bez barevné mapy: šedé kameny ze stínování a výšky
                var height = Map("Displacement");
                if (occlusion == null || height == null) return null;
                color = new Color[Size * Size];
                for (int i = 0; i < color.Length; i++)
                {
                    int v = (int)MathF.Min(255, occlusion[i].R * (0.55f + height[i].R / 255f * 0.9f));
                    color[i] = new Color(v, v, v);
                }
            }
            Neutralize(color);

            var orm = new Color[Size * Size];
            for (int i = 0; i < orm.Length; i++)
                orm[i] = new Color(occlusion?[i].R ?? 255,
                                   roughness == null ? 225 : 140 + roughness[i].R * 115 / 255,   // zem se nemá lesknout
                                   0);

            return new Material(ProceduralTextures.Upload(device, color, Size),
                                ProceduralTextures.Upload(device, normal, Size),
                                ProceduralTextures.Upload(device, orm, Size));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException)
        {
            Console.WriteLine($"Textury '{name}' nejdou načíst: {ex.Message}");
            return null;
        }
    }

    // obrázek zmenšený na Size x Size; širší než vyšší se pod sebou zopakuje
    private static Color[] Read(GraphicsDevice device, string file)
    {
        Image image;
        using (var stream = File.OpenRead(file))
        using (var texture = Texture2D.FromStream(device, stream))
        {
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            image = new Image(texture.Width, texture.Height, pixels);
        }

        var result = new Color[Size * Size];
        int step = Math.Max(1, image.Width / Size);
        Parallel.For(0, Size, y =>
        {
            for (int x = 0; x < Size; x++)
            {
                int r = 0, g = 0, b = 0;
                for (int j = 0; j < step; j++)
                    for (int i = 0; i < step; i++)
                    {
                        int px = (x * image.Width / Size + i) % image.Width;
                        int py = (y * image.Width / Size + j) % image.Height;
                        var c = image.Pixels[py * image.Width + px];
                        r += c.R; g += c.G; b += c.B;
                    }
                int n = step * step;
                result[y * Size + x] = new Color(r / n, g / n, b / n);
            }
        });
        return result;
    }

    // vyrovná průměr na neutrální šedou, kresba zůstane
    private static void Neutralize(Color[] pixels)
    {
        double r = 0, g = 0, b = 0;
        foreach (var c in pixels) { r += c.R; g += c.G; b += c.B; }
        float kr = (float)(Mean * 255 * pixels.Length / Math.Max(1, r));
        float kg = (float)(Mean * 255 * pixels.Length / Math.Max(1, g));
        float kb = (float)(Mean * 255 * pixels.Length / Math.Max(1, b));
        for (int i = 0; i < pixels.Length; i++)
        {
            var c = pixels[i];
            pixels[i] = new Color((int)MathF.Min(255, c.R * kr), (int)MathF.Min(255, c.G * kg), (int)MathF.Min(255, c.B * kb));
        }
    }
}
