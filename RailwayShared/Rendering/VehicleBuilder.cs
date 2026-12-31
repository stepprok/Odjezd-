using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

// Lokomotiva a rychlíkové vagóny ČD: tvar i nátěr se skládají v kódu.
// Souřadnice jako u modelu 848: x napříč, y od temene kolejnice, z dopředu.
internal static class VehicleBuilder
{
    internal record Result(float Length, int Seats, float[] DoorPositions, List<TrainModel.Part> Parts,
                           Texture2D[] Textures, List<TrainModel.Door> Doors, List<TrainModel.Lamp> Lamps);

    private const int TextureWidth = 1024, TextureHeight = 160;
    private const float Half = 1.42f, Bottom = 1.0f, Top = 3.55f;
    private const int Side = 0, Roof = 1, Dark = 2, End = 3, Glass = 4;

    private static readonly Color Navy = new(28, 55, 112), Blue = new(0, 150, 214), Grey = new(206, 210, 214),
                                  White = new(240, 242, 245), Yellow = new(245, 205, 30), Window = new(22, 30, 42),
                                  Frame = new(180, 188, 196);

    public static Texture2D Solid(GraphicsDevice device, Color color)
    {
        var texture = new Texture2D(device, 1, 1);
        texture.SetData(new[] { color });
        return texture;
    }

    public static Result Build(GraphicsDevice device, VehicleKind kind, Texture2D inside)
    {
        bool loco = kind == VehicleKind.Brejlovec;
        float length = loco ? 16.6f : 26.4f;
        float half = length / 2;
        float bogie = loco ? 4.6f : 9.5f;

        var side = Paint(device, kind, length);
        var textures = new[]
        {
            side, Solid(device, loco ? new Color(150, 156, 165) : new Color(48, 70, 120)), Solid(device, new Color(38, 40, 44)),
            Solid(device, loco ? Blue : Navy), Solid(device, Window)
        };

        var meshes = Enumerable.Range(0, textures.Length).Select(_ => new List<float>()).ToArray();
        float body = loco ? half - 0.75f : half - 0.35f;   // konec skříně

        void Vertex(int m, Vector3 p, Vector3 n, Vector2 uv) =>
            meshes[m].AddRange(new[] { p.X, p.Y, p.Z, n.X, n.Y, n.Z, uv.X, uv.Y });
        void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
        {
            foreach (var p in new[] { a, b, c, a, c, d }) Vertex(m, p, n, Vector2.Zero);
        }

        // bočnice; na každé straně se textura mapuje opačně, ať nejsou nápisy zrcadlově
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2 Uv(float z, float y) => new(sx > 0 ? (half - z) / length : (z + half) / length, (Top - y) / (Top - Bottom));
            foreach (var (y, z) in new[] { (Top, -body), (Top, body), (Bottom, body), (Top, -body), (Bottom, body), (Bottom, -body) })
                Vertex(Side, new Vector3(sx * Half, y, z), new Vector3(sx, 0, 0), Uv(z, y));
        }

        // zaoblená střecha a čela nad bočnicemi
        var profile = new[] { new Vector2(-Half, Top), new(-1.25f, 3.9f), new(-0.8f, 4.12f), new(0, 4.2f),
                              new(0.8f, 4.12f), new(1.25f, 3.9f), new(Half, Top) };
        float roof = loco ? body - 0.5f : body;
        for (int i = 0; i + 1 < profile.Length; i++)
        {
            Vector2 a = profile[i], b = profile[i + 1];
            var n = Vector3.Normalize(new Vector3(-(b.Y - a.Y), b.X - a.X, 0));
            Quad(Roof, new(a.X, a.Y, -roof), new(a.X, a.Y, roof), new(b.X, b.Y, roof), new(b.X, b.Y, -roof), n);
            foreach (float e in new[] { -1f, 1f })
                foreach (var p in new[] { new Vector3(0, Top, e * roof), new(a.X, a.Y, e * roof), new(b.X, b.Y, e * roof) })
                    Vertex(Roof, p, new Vector3(0, 0, e), Vector2.Zero);
        }
        Quad(Dark, new(-Half, Bottom, -body), new(Half, Bottom, -body), new(Half, Bottom, body), new(-Half, Bottom, body), Vector3.Down);

        void Box(int m, float x, float y, float z, float w, float h, float l)
        {
            Vector3 P(int i, int j, int k) => new(x + i * w / 2, y + j * h / 2, z + k * l / 2);
            Quad(m, P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.Up);
            Quad(m, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.Down);
            Quad(m, P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), Vector3.Forward);
            Quad(m, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.Backward);
            Quad(m, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), Vector3.Left);
            Quad(m, P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), Vector3.Right);
        }

        foreach (float e in new[] { -1f, 1f })
        {
            if (loco)
            {
                // čelo kabiny s předsazenými "brýlemi"
                float z0 = e * body, nose = e * (half - 0.35f);
                Box(End, 0, 1.75f, (z0 + nose) / 2, Half * 2, 1.5f, MathF.Abs(nose - z0));
                Box(Roof, 0, 3.75f, e * (body - 0.25f), 2.5f, 0.35f, 0.9f);
                Box(End, 0, 3.05f, z0 - e * 0.05f, Half * 2, 1.1f, 0.2f);
                foreach (float x in new[] { -0.66f, 0.66f })
                {
                    Box(End, x, 3.05f, z0 + e * 0.25f, 1.25f, 1.05f, 0.5f);
                    Box(Glass, x, 3.07f, z0 + e * 0.51f, 1.03f, 0.78f, 0.06f);
                }
                Box(Dark, 0, 1.05f, nose, 2.9f, 0.4f, 0.25f);
                Box(Dark, 0, 0.55f, nose - e * 0.2f, 2.6f, 0.5f, 0.15f);   // pluh
            }
            else
            {
                Quad(End, new(-Half, Bottom, e * body), new(Half, Bottom, e * body), new(Half, Top, e * body), new(-Half, Top, e * body), new(0, 0, e));
                Box(Dark, 0, 2.45f, e * (half - 0.18f), 1.7f, 2.9f, 0.36f);   // přechodový měch
            }
            foreach (float x in new[] { -0.9f, 0.9f }) Box(Dark, x, 1.05f, e * (half - 0.13f), 0.38f, 0.38f, 0.26f);
        }

        // skříně pod podlahou (u lokomotivy nádrž)
        if (loco) Box(Dark, 0, 0.72f, 0, 2.6f, 0.7f, 4.6f);
        else foreach (var (z, l) in new[] { (-3.6f, 3.6f), (0.8f, 3.2f), (4.6f, 2.2f) }) Box(Dark, 0, 0.7f, z, 2.4f, 0.6f, l);

        var parts = new List<TrainModel.Part>();
        float partHalf = bogie / 0.7f;
        for (int m = 0; m < meshes.Length; m++)
            if (meshes[m].Count > 0) parts.Add(new TrainModel.Part(0, partHalf, m, meshes[m].ToArray()));

        // podvozky se natáčejí podle koleje každý zvlášť
        foreach (float c in new[] { -bogie, bogie })
        {
            foreach (var mesh in meshes) mesh.Clear();
            foreach (float x in new[] { -1.02f, 1.02f }) Box(Dark, x, 0.62f, c, 0.16f, 0.3f, 3.3f);
            Box(Dark, 0, 0.82f, c, 2.3f, 0.22f, 0.7f);
            foreach (float z in new[] { -1.25f, 1.25f })
                foreach (float x in new[] { -0.76f, 0.76f })
                    for (int i = 0; i < 14; i++)
                    {
                        Vector3 Rim(int k) => new(x, 0.46f + 0.46f * MathF.Sin(k * MathHelper.TwoPi / 14),
                                                  c + z + 0.46f * MathF.Cos(k * MathHelper.TwoPi / 14));
                        foreach (var p in new[] { new Vector3(x, 0.46f, c + z), Rim(i), Rim(i + 1) })
                            Vertex(Dark, p, new Vector3(MathF.Sign(x), 0, 0), Vector2.Zero);
                    }
            parts.Add(new TrainModel.Part(c, 1.8f, Dark, meshes[Dark].ToArray()));
        }

        var doors = new List<TrainModel.Door>();
        var positions = Array.Empty<float>();
        if (!loco)
        {
            positions = new[] { -(half - 1.25f), half - 1.25f };
            foreach (float car in positions)
                foreach (float outward in new[] { -1f, 1f })
                {
                    // u0 patří k z0; vpravo textura roste dopředu, vlevo dozadu
                    float z0 = car - outward * 0.48f, z1 = car + outward * 0.48f;
                    float U(float z) => outward > 0 ? (z + half) / length : (half - z) / length;
                    doors.Add(new TrainModel.Door(0, bogie, z0, z1, outward, 1.02f, 3.2f, Half + 0.07f, side,
                        new Vector2(U(z0), (Top - 3.2f) / (Top - Bottom)), new Vector2(U(z1), (Top - 1.02f) / (Top - Bottom))));
                }
        }

        var lamps = new List<TrainModel.Lamp>();
        foreach (float e in new[] { -1f, 1f })
            lamps.Add(new TrainModel.Lamp(e, 0, partHalf, e * (half - 0.33f), loco ? 0.85f : 1.0f, loco ? 1.7f : 1.5f));

        int seats = kind switch { VehicleKind.Ampz => 56, VehicleKind.B => 108, VehicleKind.Bmz => 106, _ => 0 };
        return new Result(length, seats, positions, parts, textures, doors, lamps);
    }

    // ---------- nátěr ----------

    private static Texture2D Paint(GraphicsDevice device, VehicleKind kind, float length)
    {
        var pixels = new Color[TextureWidth * TextureHeight];
        float sx = TextureWidth / length, sy = TextureHeight / (Top - Bottom);

        void Pixels(int x0, int y0, int w, int h, Color c)
        {
            for (int y = Math.Max(0, y0); y < Math.Min(TextureHeight, y0 + h); y++)
                for (int x = Math.Max(0, x0); x < Math.Min(TextureWidth, x0 + w); x++)
                    pixels[y * TextureWidth + x] = c;
        }
        // s = metry od levého okraje, výšky v metrech nad kolejí
        void Rect(float s0, float s1, float low, float high, Color c) =>
            Pixels((int)(s0 * sx), (int)((Top - high) * sy), (int)MathF.Round((s1 - s0) * sx), (int)MathF.Round((high - low) * sy), c);
        void Band(float low, float high, Color c) => Rect(0, length, low, high, c);
        void Glazing(float s, float width, float low, float high, Color frame, bool split)
        {
            Rect(s, s + width, low + 0.04f, high - 0.04f, frame);
            Rect(s + 0.04f, s + width - 0.04f, low, high, frame);
            Rect(s + 0.07f, s + width - 0.07f, low + 0.07f, high - 0.07f, Window);
            Rect(s + 0.07f, s + width - 0.07f, high - 0.3f, high - 0.07f, new Color(55, 75, 100));
            if (split) Rect(s + 0.05f, s + width - 0.05f, high - 0.34f, high - 0.3f, frame);
        }
        void Text(string text, float s, float high, int px, int py, Color color)
        {
            int x0 = (int)(s * sx), y0 = (int)((Top - high) * sy);
            for (int i = 0; i < text.Length; i++)
            {
                var split = text[i].ToString().Normalize(NormalizationForm.FormD);
                int at = x0 + i * 4 * px;
                var rows = StructureMesh.Glyph(split[0]);
                if (rows == null) continue;
                for (int row = 0; row < 5; row++)
                    for (int col = 0; col < 3; col++)
                        if ((rows[row] & (4 >> col)) != 0) Pixels(at + col * px, y0 + row * py, px, py, color);
                if (split.Length > 1) Pixels(at + px, y0 - py * 3 / 2, px, py, color);
            }
        }

        if (kind == VehicleKind.Brejlovec)
        {
            Band(Bottom, Top, Blue);
            Band(Bottom, 1.45f, Navy);
            Band(1.45f, 1.62f, White);
            Band(3.3f, Top, Navy);
            for (int i = 0; i < 6; i++)                       // žaluzie
                for (int k = 0; k < 7; k++)
                    Rect(3.6f + i * 1.6f, 4.9f + i * 1.6f, 2.35f + k * 0.11f, 2.41f + k * 0.11f, Navy);
            foreach (float s in new[] { 3.9f, 5.5f, 9.5f, 11.1f }) Glazing(s, 0.8f, 2.55f, 3.2f, Frame, false);
            foreach (float s in new[] { 0.5f, length - 1.3f })
            {
                Rect(s, s + 0.8f, 1.02f, 3.1f, Navy);        // dveře strojvedoucího
                Glazing(s + 0.1f, 0.6f, 2.35f, 2.95f, Frame, false);
            }
            Text("ČD", 7.55f, 2.15f, 5, 6, White);
            Text("754 018", 7.0f, 1.36f, 3, 3, White);
        }
        else
        {
            bool first = kind == VehicleKind.Ampz;
            Band(Bottom, Top, Blue);
            Band(Bottom, 1.95f, Grey);
            if (kind == VehicleKind.Bmz) Band(Bottom, 1.22f, Navy);
            Band(1.95f, 2.08f, Navy);
            Band(3.3f, 3.4f, White);
            Band(3.4f, Top, Navy);
            if (first) Band(3.19f, 3.26f, Yellow);

            int windows = first ? 9 : 11;
            float start = 2.45f, pitch = (length - 2 * start) / windows;
            for (int i = 0; i < windows; i++)
                Glazing(start + i * pitch + 0.14f, pitch - 0.28f, 2.2f, 3.12f, first ? Window : Frame, kind == VehicleKind.B);

            foreach (float c in new[] { 1.25f, length - 1.25f })
            {
                Rect(c - 0.52f, c + 0.52f, 1.0f, 3.26f, Navy);
                Rect(c - 0.01f, c + 0.01f, 1.02f, 3.2f, Window);
                Glazing(c - 0.38f, 0.34f, 2.25f, 3.0f, Frame, false);
                Glazing(c + 0.04f, 0.34f, 2.25f, 3.0f, Frame, false);
            }
            Rect(1.85f, 2.35f, 2.5f, 3.1f, Navy);
            Text(first ? "1" : "2", 1.95f, 3.02f, 4, 5, White);
            Text("ČD ČESKÉ DRÁHY", 4.0f, 1.72f, 3, 4, Navy);
            Text(kind switch { VehicleKind.Ampz => "61 54 19-91", VehicleKind.B => "51 54 20-41", _ => "61 54 21-91" },
                 length - 8, 1.4f, 2, 3, Navy);
        }

        return Upload(device, pixels);
    }

    // textura s mipmapami, ať se nátěr v dálce netřpytí
    private static Texture2D Upload(GraphicsDevice device, Color[] data)
    {
        var texture = new Texture2D(device, TextureWidth, TextureHeight, true, SurfaceFormat.Color);
        int width = TextureWidth, height = TextureHeight;
        for (int level = 0; level < texture.LevelCount; level++)
        {
            texture.SetData(level, null, data, 0, width * height);
            int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
            var next = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Min(width - 1, x * 2), x1 = Math.Min(width - 1, x * 2 + 1);
                    int y0 = Math.Min(height - 1, y * 2) * width, y1 = Math.Min(height - 1, y * 2 + 1) * width;
                    Color a = data[y0 + x0], b = data[y0 + x1], c = data[y1 + x0], d = data[y1 + x1];
                    next[y * w + x] = new Color((a.R + b.R + c.R + d.R) / 4, (a.G + b.G + c.G + d.G) / 4, (a.B + b.B + c.B + d.B) / 4);
                }
            (data, width, height) = (next, w, h);
        }
        return texture;
    }
}
