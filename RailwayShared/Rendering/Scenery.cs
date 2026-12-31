using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

// Okolní krajina (jen mapy se "Scenery": true): hory až k obzoru, lesy, vesnice, pole,
// kostel, hrad, větrné mlýny, balóny a tunely na koncích trati.
public static class Scenery
{
    private const float Step = 50f;

    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        var track = new List<Vector3>();
        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
                for (float s = 0; s <= path.Length; s += 6) track.Add(path.At(s).Position);
        if (track.Count == 0) return;

        var tiles = map.AllTiles().ToList();
        float minX = tiles.Min(t => t.X) * Terrain.Size - 100, maxX = tiles.Max(t => t.X) * Terrain.Size + 100;
        float startX = track.Min(p => p.X), endX = track.Max(p => p.X);
        var water = map.Rivers.SelectMany(r => r.Points).ToList();
        var random = new Random(2026);
        float Next(float a, float b) => a + (float)random.NextDouble() * (b - a);

        // výška okolní krajiny; uvnitř dlaždic trati je terén hry
        float Height(float x, float z)
        {
            float dx = MathF.Max(0, MathF.Max(minX - x, x - maxX)), dz = MathF.Max(0, MathF.Max(-100 - z, z - (x > 7900 && x < 9800 ? 300 : 100)));
            float t = MathHelper.Clamp((MathF.Sqrt(dx * dx + dz * dz) - 60) / 450, 0, 1);
            float wave = MathF.Sin(x * 0.011f) * MathF.Sin(z * 0.013f) + 0.6f * MathF.Sin(x * 0.027f + z * 0.019f);
            float ridge = 1 + 0.45f * MathF.Sin(x * 0.0017f + (z < 0 ? 2.1f : 0)) + 0.2f * MathF.Sin(x * 0.0043f);
            return Terrain.Ground + t * t * (3 - 2 * t) * (90 + wave * 45) * ridge;
        }
        bool Inside(float x, float z) => x > minX && x < maxX && MathF.Abs(z) < 100;
        float Ground(float x, float z) => Inside(x, z) ? TestScene.HeightAt(x, z) : Height(x, z);
        float detail = (endX - startX) / 5000;
        bool Free(float x, float z, float distance) =>
            !track.Any(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < distance * distance) &&
            !water.Any(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < 225);

        void Box(Vector3 at, float w, float h, float l, Color c, Surface s = Surface.Plaster) =>
            mesh.AddBox(at + Vector3.Up * (h / 2), Vector3.Right, Vector3.Up, Vector3.Forward, w, h, l, c, s);
        // jehlan: střechy, stromy, věže
        void Cone(Vector3 at, float radius, float height, int sides, Color c, Surface s, float turn = 0)
        {
            var top = at + Vector3.Up * height;
            Vector3 Rim(int i)
            {
                float a = turn + MathHelper.TwoPi * i / sides;
                return at + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * radius;
            }
            for (int i = 0; i < sides; i++) mesh.AddTriangle(Rim(i), Rim(i + 1), top, c, s);
        }

        // okolní terén
        int columns = (int)MathF.Ceiling((maxX - minX + 1600) / Step);
        Color Shade(float y) => y > 100 ? new Color(240, 243, 250) : y > 72 ? new Color(125, 118, 108)
                              : y > 30 ? new Color(66, 98, 50) : new Color(106, 128, 62);
        for (int i = 0; i < columns; i++)
            for (int j = -18; j < 18; j++)
            {
                float x = minX - 800 + i * Step, z = j * Step;
                if (TestScene.OnMap(x + Step / 2, z + Step / 2)) continue;
                Vector3 P(float px, float pz) => new(px, Height(px, pz), pz);
                foreach (var (a, b, c) in new[] { (P(x, z), P(x + Step, z), P(x + Step, z + Step)),
                                                  (P(x, z), P(x + Step, z + Step), P(x, z + Step)) })
                {
                    var normal = Vector3.Normalize(Vector3.Cross(c - a, b - a));
                    if (normal.Y < 0) normal = -normal;
                    foreach (var p in new[] { a, b, c }) mesh.AddTerrain(p, normal, Shade(p.Y));
                }
            }

        // lesy
        void Spruce(float x, float z, float k)
        {
            var at = new Vector3(x, Ground(x, z), z);
            var green = new Color((int)Next(35, 65), (int)Next(85, 120), (int)Next(45, 60));
            Cone(at + Vector3.Up * k, 2.4f * k, 4.5f * k, 6, green, Surface.Leaves);
            Cone(at + Vector3.Up * 3 * k, 1.7f * k, 4 * k, 6, green, Surface.Leaves);
        }
        for (int i = 0; i < 4200 * detail; i++)
        {
            float x = Next(minX - 350, maxX + 350), z = Next(110, 420) * (random.Next(2) == 0 ? -1 : 1);
            if (Height(x, z) < 90 && (z < 0 || x < 8100 || Free(x, z, 14))) Spruce(x, z, Next(0.8f, 1.7f));
        }

        // domy se sedlovou (jehlanovou) střechou a okny
        Color[] walls = { new(240, 225, 190), new(235, 180, 140), new(190, 215, 225), new(245, 240, 230), new(225, 205, 110) };
        void House(float x, float z)
        {
            if (!Free(x, z, 16) || map.Crossings.Any(c => MathF.Abs(c.X - x) < 9)) return;
            var at = new Vector3(x, Ground(x, z) - 0.2f, z);
            var wall = walls[random.Next(walls.Length)];
            Box(at, 7, 4, 6, wall);
            Cone(at + Vector3.Up * 4, 5.4f, 3.2f, 4, new Color(170, (int)Next(55, 90), 45), Surface.Roof, MathHelper.PiOver4);
            Box(at + new Vector3(2, 4.5f, 0), 0.7f, 2.4f, 0.7f, new Color(140, 80, 60));
            foreach (float side in new[] { -3.05f, 3.05f })
            {
                Box(at + new Vector3(-2, 1.6f, side), 1.2f, 1.3f, 0.1f, new Color(255, 215, 130), Surface.Glow);
                Box(at + new Vector3(2, 1.6f, side), 1.2f, 1.3f, 0.1f, new Color(60, 90, 130), Surface.Metal);
                Box(at + new Vector3(0, 0, side), 1.1f, 2.2f, 0.1f, new Color(110, 65, 40), Surface.Wood);
            }
        }
        void Church(float x, float z)
        {
            var church = new Vector3(x, Ground(x, z) - 0.2f, z);
            Box(church, 16, 8, 9, new Color(245, 238, 220));
            Cone(church + Vector3.Up * 8, 9, 5, 4, new Color(150, 60, 45), Surface.Roof, MathHelper.PiOver4);
            Box(church + Vector3.Right * 10, 6, 19, 6, new Color(245, 238, 220));
            Cone(church + new Vector3(10, 19, 0), 4.6f, 10, 8, new Color(70, 130, 115), Surface.Metal);
            Box(church + new Vector3(10, 28.5f, 0), 0.2f, 2.4f, 0.2f, new Color(255, 210, 60), Surface.Glow);
            Box(church + new Vector3(10, 30, 0), 1.2f, 0.2f, 0.2f, new Color(255, 210, 60), Surface.Glow);
        }
        void WaterTower(float x, float z)
        {
            var at = new Vector3(x, Ground(x, z) - 0.2f, z);
            Cone(at, 4, 30, 8, new Color(165, 80, 60), Surface.Plaster);
            Box(at + Vector3.Up * 17, 7, 6, 7, new Color(190, 100, 70));
            Cone(at + Vector3.Up * 23, 5.6f, 4, 8, new Color(60, 65, 75), Surface.Metal);
        }
        void Barn(float x, float z)
        {
            var at = new Vector3(x, Ground(x, z) - 0.2f, z);
            Box(at, 18, 5, 9, new Color(135, 92, 58), Surface.Wood);
            Box(at + Vector3.Up * 5, 19, 0.7f, 10, new Color(120, 50, 40), Surface.Roof);
            Box(at + Vector3.Up * 5.7f, 18, 0.7f, 6, new Color(120, 50, 40), Surface.Roof);
            Box(at + new Vector3(-12, 0, 0), 4, 9, 4, new Color(190, 188, 180), Surface.Metal);
            Box(at + new Vector3(0, 0, -4.55f), 4, 3.6f, 0.1f, new Color(80, 50, 35), Surface.Wood);
        }
        void Sawmill(float x, float z)
        {
            var at = new Vector3(x, Ground(x, z) - 0.2f, z);
            Box(at, 12, 4, 8, new Color(150, 110, 70), Surface.Wood);
            Box(at + Vector3.Up * 4, 13, 0.4f, 9, new Color(90, 90, 95), Surface.Metal);
            Box(at + new Vector3(4, 4, 2), 1, 7, 1, new Color(140, 80, 60));
            for (int stack = 0; stack < 3; stack++)
                for (int row = 0; row < 3; row++)
                    for (int k = 0; k < 5 - row; k++)
                        Box(at + new Vector3(12 + stack * 8 + k * 0.9f + row * 0.45f, row * 0.8f, 0), 0.8f, 0.8f, 7, new Color(165, 122, 78), Surface.Bark);
        }

        // každá stanice má jinak velkou a jinak postavenou obec
        for (int n = 0; n < map.Stations.Count; n++)
        {
            var station = map.Stations[n];
            if (station.Area.Count == 0 || station.Area[0].Z > 100) continue;
            float center = station.Area.Average(p => p.X);
            var (houses, perRow) = (n % 10) switch
            {
                0 => (34, 9), 1 => (7, 7), 2 => (18, 6), 3 => (5, 3), 4 => (38, 11),
                5 => (14, 7), 6 => (20, 5), 7 => (28, 8), 8 => (11, 4), _ => (24, 10)
            };
            float x0 = center - perRow * 11 + Next(-35, 35);
            for (int i = 0; i < houses; i++)
            {
                int row = i / perRow;
                float bendZ = MathF.Sin(i % perRow * (0.35f + n * 0.07f) + n) * 7;
                House(x0 + i % perRow * 22 + row % 2 * 11 + Next(-6, 6), 92 + row * 19 + bendZ + Next(-3, 3));
            }

            float side = x0 + perRow * 22 + 18;
            if (n is 0 or 4 or 7) Church(side, 105);
            if (n is 2 or 9) Church(x0 - 30, 125);
            if (n is 4 or 7) WaterTower(x0 - 24, 92);
            if (n is 1 or 5) Barn(side + 5, 100);
            if (n is 6 or 8) Sawmill(x0 - 55, 98);
            if (n == 3) Barn(x0 - 40, 115);
        }

        // silnice s přerušovanou čárou a lampami
        void Road(float x0, float z0, float x1, float z1)
        {
            var forward = Vector3.Normalize(new Vector3(x1 - x0, 0, z1 - z0));
            var right = Vector3.Cross(forward, Vector3.Up);
            float length = Vector2.Distance(new(x0, z0), new(x1, z1));
            for (float d = 0; d < length; d += 4)
            {
                var p = new Vector3(x0, 0, z0) + forward * (d + 2);
                p.Y = Ground(p.X, p.Z) + 0.05f;
                bool rails = track.Any(t => MathF.Abs(t.X - p.X) < 4 && MathF.Abs(t.Z - p.Z) < 3);
                mesh.AddBox(p, right, Vector3.Up, forward, 6.5f, rails ? 0.2f : 0.1f, 4.05f, new Color(75, 75, 80), Surface.Plaster);
                if (!rails) mesh.AddBox(p + Vector3.Up * 0.07f, right, Vector3.Up, forward, 0.18f, 0.02f, 2, Color.White, Surface.Plaster);
                if ((int)d % 40 != 0 || rails) continue;
                Box(p + right * 4, 0.15f, 4.5f, 0.15f, new Color(70, 70, 75), Surface.Metal);
                Box(p + right * 4 + Vector3.Up * 4.5f, 0.5f, 0.25f, 0.5f, new Color(255, 225, 150), Surface.Glow);
            }
        }
        foreach (var crossing in map.Crossings) Road(crossing.X, -30, crossing.X, 130);
        foreach (var station in map.Stations.Where(s => s.Area.Count > 0 && s.Area[0].Z < 100))
        {
            float center = station.Area.Average(p => p.X);
            Road(center - 95, 80, center + 135, 80);
        }

        // barevná pole, ploty a balíky slámy
        Color[] crops = { new(235, 210, 50), new(205, 165, 80), new(135, 105, 180), new(120, 170, 60), new(200, 70, 55) };
        for (float x = startX + 60; x < endX - 140; x += Next(70, 210))
        {
            if (random.Next(5) == 0) continue;   // občas jen louka
            var color = crops[random.Next(crops.Length)];
            int rows = random.Next(3, 9), length = random.Next(8, 24);
            float near = Next(-104, -88);
            for (int row = 0; row < rows; row++)
                for (int k = 0; k < length; k++)
                {
                    float px = x + k * 4.5f + row * 1.3f, pz = near - row * 5;
                    if (!Free(px, pz, 14)) continue;
                    Box(new Vector3(px, Ground(px, pz), pz), 4.2f, Next(0.35f, 0.6f), 2.2f, color, Surface.Leaves);
                }
            if (random.Next(2) == 0) continue;
            for (int k = 0; k < length; k++)
            {
                float px = x + k * 4.5f, pz = near + 5;
                if (Free(px, pz, 8)) Box(new Vector3(px, Ground(px, pz), pz), 0.18f, 1.1f, 0.18f, new Color(120, 85, 55), Surface.Wood);
            }
        }

        // květinové louky podél trati
        Color[] petals = { new(230, 50, 50), new(255, 220, 40), new(250, 250, 250), new(170, 90, 220), new(255, 140, 180) };
        for (int i = 0; i < 3500 * detail; i++)
        {
            float x = Next(startX, endX), z = Next(-30, 100);
            if (!Free(x, z, 7)) continue;
            var at = new Vector3(x, Ground(x, z), z);
            Box(at, 0.08f, 0.35f, 0.08f, new Color(70, 130, 50), Surface.Leaves);
            Box(at + Vector3.Up * 0.33f, 0.3f, 0.14f, 0.3f, petals[i / 40 % petals.Length]);
        }

        // větrné mlýny na kopcích
        for (float x = minX + 500; x < maxX; x += Next(650, 2100))
        {
            var at = new Vector3(x, Height(x, -300) - 1, -300);
            Cone(at, 7, 34, 8, new Color(235, 235, 230), Surface.Plaster);
            var hub = at + new Vector3(0, 23, 5);
            Box(hub - Vector3.Up, 2, 2, 2.5f, new Color(150, 60, 45));
            for (int i = 0; i < 4; i++)
            {
                float a = MathHelper.PiOver2 * i + 0.4f;
                var out_ = new Vector3(MathF.Cos(a), MathF.Sin(a), 0);
                mesh.AddBox(hub + out_ * 8 + Vector3.Backward * 1.5f, Vector3.Cross(out_, Vector3.Forward), out_,
                            Vector3.Forward, 2.2f, 15, 0.15f, new Color(250, 245, 225), Surface.Wood);
            }
        }

        // hrad na kopci uprostřed trati
        {
            float x = (startX + endX) / 2, z = 340;
            var at = new Vector3(x, Height(x, z) - 4, z);
            var stone = new Color(190, 180, 165);
            Box(at, 44, 18, 26, stone);
            for (int i = -10; i <= 10; i += 2) Box(at + new Vector3(i * 2.1f, 18, -12.5f), 2, 2, 1.5f, stone);
            foreach (var (tx, tz) in new[] { (-23, -13), (23, -13), (-23, 13), (23, 13), (0, 4) })
            {
                float h = tx == 0 ? 44 : 28;
                Box(at + new Vector3(tx, 0, tz), 9, h, 9, stone);
                Cone(at + new Vector3(tx, h, tz), 7.5f, 14, 8, new Color(175, 55, 50), Surface.Roof);
                Box(at + new Vector3(tx, h + 14, tz), 0.3f, 4, 0.3f, Color.Gray, Surface.Metal);
                Box(at + new Vector3(tx + 1.6f, h + 16.5f, tz), 3, 1.4f, 0.1f, new Color(220, 40, 40));
            }
        }

        // horkovzdušné balóny
        Color[] balloons = { new(230, 60, 50), new(250, 190, 40), new(50, 130, 220), new(150, 70, 190), new(40, 170, 120) };
        for (int i = 0; i < 14; i++)
        {
            var at = new Vector3(Next(startX, endX), Next(55, 110), Next(90, 260) * (i % 2 == 0 ? -1 : 1));
            var color = balloons[i % balloons.Length];
            mesh.AddBlob(at, new Vector3(7, 8.5f, 7), color, Surface.Plaster, 0);
            Cone(at + Vector3.Down * 7, 4, -4, 8, color, Surface.Plaster);
            Box(at + Vector3.Down * 14, 2.4f, 1.8f, 2.4f, new Color(130, 90, 55), Surface.Wood);
        }

        // tunely na obou koncích, ať trať nekončí v prázdnu
        foreach (var (x, outward) in new[] { (startX + 6, -1f), (endX - 6, 1f) })
        {
            var at = new Vector3(x, 0, 40);
            var stone = new Color(150, 140, 128);
            foreach (float side in new[] { -5.5f, 5.5f }) Box(at + new Vector3(0, 0, side), 3, 8, 4, stone);
            Box(at + Vector3.Up * 7.5f, 3, 3, 15, stone);
            Box(at + new Vector3(outward * 3, 0, 0), 0.5f, 7.5f, 7, Color.Black);   // tma v tunelu
            var rock = new Color(90, 105, 70);
            foreach (var (dx, dy, dz, size) in new[] { (30f, 8f, 0f, 24f), (22f, 2f, 34f, 26f), (22f, 2f, -34f, 26f), (60f, 15f, 0f, 45f) })
                mesh.AddBlob(at + new Vector3(outward * dx, dy, dz), new Vector3(size, size * 0.85f, size), rock, Surface.Leaves, 3);
        }
    }
}
