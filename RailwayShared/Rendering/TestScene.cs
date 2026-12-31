using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class TestScene
{
    private const float Gauge = 1.435f;

    public static readonly Vector3 ChimneyTop = new(-7f, 5.9f, 2.5f);

    // poslední postavený terén (simulátor po něm chodí)
    private static Dictionary<MapTile, Terrain> _terrains = new();
    public static bool OnMap(float x, float z) => _terrains.ContainsKey(Terrain.TileAt(x, z));
    public static float HeightAt(float x, float z) =>
        _terrains.TryGetValue(Terrain.TileAt(x, z), out var t) ? t.HeightAt(x, z) : Terrain.Ground;

    public static MeshBuilder Create(TrackMap map)
    {
        var mesh = new MeshBuilder();

        // terén a zkušební budova
        _terrains = map.AllTiles().ToDictionary(t => t, t => Terrain.Build(map, t));
        foreach (var t in _terrains.Values) AddTerrain(mesh, t, map.Scenery ? 2 : 1);
        AddUpright(mesh, new Vector3(-8, 1.9f, 0), 5, 4, 10, Color.BurlyWood, Surface.Plaster);
        AddUpright(mesh, new Vector3(-8, 4.2f, 0), 6, 0.6f, 11, new Color(176, 62, 48), Surface.Roof);
        AddUpright(mesh, new Vector3(ChimneyTop.X, 5.0f, ChimneyTop.Z), 0.7f, 1.6f, 0.7f, new Color(150, 80, 62), Surface.Plaster);
        foreach (float z in new[] { -3f, 0f, 3f })
            AddUpright(mesh, new Vector3(-5.48f, 2.1f, z), 0.06f, 1.4f, 1.1f, new Color(70, 92, 120), Surface.Metal);

        for (int n = 0; n < map.Points.Count - 1; n++)
            AddTrack(mesh, ToVector(map.Points[n]), ToVector(map.Points[n + 1]));

        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
                AddPath(mesh, path, segment, null);

        foreach (var sw in map.Switches)
            AddSwitchStand(mesh, sw);

        StationMesh.Add(mesh, map);
        SignalMesh.Add(mesh, map);
        if (map.RandomTrees) AddTrees(mesh, map);
        NatureMesh.Add(mesh, map);
        StructureMesh.Add(mesh, map);
        if (map.Scenery) Scenery.Add(mesh, map);
        return mesh;
    }

    // Náhodné, ale pokaždé stejné stromy; u kolejí a budovy nerostou.
    private static void AddTrees(MeshBuilder mesh, TrackMap map)
    {
        var occupied = new List<Vector2> { new(-8, 0), new(-8, 4), new(-8, -4) };
        for (int n = 0; n < map.Points.Count - 1; n++)
        {
            Vector3 a = ToVector(map.Points[n]), b = ToVector(map.Points[n + 1]);
            int count = (int)(Vector3.Distance(a, b) / 3) + 1;
            for (int i = 0; i <= count; i++)
            {
                var p = Vector3.Lerp(a, b, (float)i / count);
                occupied.Add(new Vector2(p.X, p.Z));
            }
        }
        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
                for (float s = 0; s <= path.Length; s += 3)
                {
                    var p = path.At(s).Position;
                    occupied.Add(new Vector2(p.X, p.Z));
                }

        foreach (var tile in map.AllTiles())
        {
            var random = new Random(814 + tile.X * 73 + tile.Z * 179);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            for (int i = 0; i < 160; i++)
            {
                var at = new Vector2(Next(-95, 95), Next(-95, 95)) + new Vector2(tile.X, tile.Z) * Terrain.Size;
                float scale = Next(0.7f, 1.35f);
                var leaf = new Color((int)Next(78, 125), (int)Next(125, 160), (int)Next(40, 62));
                if (occupied.Any(o => Vector2.DistanceSquared(o, at) < 81)) continue;

                var root = new Vector3(at.X, HeightAt(at.X, at.Y), at.Y);
                AddUpright(mesh, root + Vector3.Up * 1.4f * scale, 0.35f * scale, 2.8f * scale, 0.35f * scale,
                           new Color(128, 96, 70), Surface.Bark);
                mesh.AddBlob(root + new Vector3(0, 3.5f, 0) * scale, new Vector3(1.7f, 1.5f, 1.7f) * scale, leaf, Surface.Leaves, i);
                mesh.AddBlob(root + new Vector3(0.5f, 4.6f, 0.3f) * scale, new Vector3(1.1f, 1.1f, 1.1f) * scale, leaf, Surface.Leaves, i + 57);
            }
        }
    }

    // tint != null = náhled stavby nebo zvýraznění výběru
    public static void AddPath(MeshBuilder mesh, TrackPath path, TrackSegment segment, Color? tint)
    {
        int count = Math.Max(1, (int)MathF.Ceiling(path.Length / 1.5f));
        float step = path.Length / count;
        float ramp = MathF.Max(1, MathF.Min(20, path.Length / 3));   // náběh náklonu
        var ballast = segment.Kind == TrackKind.Siding ? new Color(128, 104, 86)
                    : segment.Kind == TrackKind.Station ? new Color(168, 160, 150)
                    : new Color(150, 140, 130);

        for (int i = 0; i < count; i++)
        {
            float s = (i + 0.5f) * step;
            var (position, direction) = path.At(s);
            float grade = path.Grade(s);
            var forward = Vector3.Normalize(new Vector3(direction.X, grade, direction.Z));
            var flatRight = Vector3.Normalize(Vector3.Cross(direction, Vector3.Up));
            var flatUp = Vector3.Cross(flatRight, forward);

            // náklon: vnější kolejnice je výš
            float angle = 0;
            if (path.Radius is float curve)
                angle = MathF.Atan(segment.Cant / 1500f) * MathF.Sign(curve)
                        * MathHelper.Clamp(MathF.Min(s, path.Length - s) / ramp, 0, 1);
            var right = flatRight * MathF.Cos(angle) - flatUp * MathF.Sin(angle);
            var up = flatUp * MathF.Cos(angle) + flatRight * MathF.Sin(angle);
            position += flatUp * (MathF.Abs(MathF.Sin(angle)) * 0.9f);

            float stretch = MathF.Sqrt(1 + grade * grade);
            // vnější strana oblouku je delší, proto se díly trochu prodlouží
            float Piece(float offset) => step * stretch * (path.Radius is float r ? MathF.Abs((r - offset) / r) : 1) + 0.05f;
            float outer = step * stretch * (path.Radius is float radius ? 1 + 1.8f / MathF.Abs(radius) : 1) + 0.05f;

            mesh.AddBox(position - up * 0.04f, right, up, forward, 3.6f, 0.12f, outer,
                        tint ?? ballast, tint == null ? Surface.Gravel : Surface.Glow);
            if (tint == null)
                for (int k = 0; k < 2; k++)
                {
                    var (color, surface) = segment.Style switch
                    {
                        TrackStyle.Brown => (new Color(176, 128, 72), Surface.Wood),
                        TrackStyle.Concrete => (new Color(220, 218, 212), Surface.Plaster),
                        _ => (new Color(70, 52, 40), Surface.Wood)
                    };
                    mesh.AddBox(position + forward * ((k - 0.5f) * step / 2) + up * 0.07f,
                                right, up, forward, 2.5f, 0.1f, 0.25f, color, surface);
                }

            foreach (float side in new[] { -1f, 1f })
            {
                float o = side * Gauge / 2;
                mesh.AddBox(position + right * o + up * 0.2f, right, up, forward,
                            0.07f, 0.16f, Piece(o), tint ?? new Color(190, 188, 184),
                            tint == null ? Surface.Metal : Surface.Glow);
            }

            if (tint == null && segment.Kind == TrackKind.Station && segment.Platform != 0)
            {
                float o = segment.Platform * 2.4f;
                mesh.AddBox(position + flatRight * o + flatUp * 0.25f, flatRight, flatUp, forward,
                            1.4f, 0.6f, Piece(o), new Color(185, 182, 176), Surface.Plaster);
                mesh.AddBox(position + flatRight * (o - segment.Platform * 0.62f) + flatUp * 0.56f,
                            flatRight, flatUp, forward, 0.14f, 0.03f, Piece(o), new Color(240, 196, 60), Surface.Plaster);
            }
        }

        if (tint == null && segment.BufferStop) AddBufferStop(mesh, path);
        if (tint == null && segment.Wires) AddWires(mesh, path);
    }

    private static void AddWires(MeshBuilder mesh, TrackPath path)
    {
        var color = new Color(60, 60, 65);
        void Beam(Vector3 a, Vector3 b, float w)
        {
            var f = Vector3.Normalize(b - a);
            var r = Vector3.Normalize(Vector3.Cross(f, Vector3.Up));
            mesh.AddBox((a + b) / 2, r, Vector3.Cross(r, f), f, w, w, Vector3.Distance(a, b), color, Surface.Metal);
        }
        int count = Math.Max(1, (int)MathF.Ceiling(path.Length / 2));
        for (int i = 0; i < count; i++)
        {
            var a = path.At(path.Length * i / count).Position;
            var b = path.At(path.Length * (i + 1) / count).Position;
            foreach (float h in new[] { 5.5f, 6.4f }) Beam(a + Vector3.Up * h, b + Vector3.Up * h, 0.05f);
        }
        int poles = Math.Max(1, (int)MathF.Ceiling(path.Length / 25));
        for (int i = 0; i <= poles; i++)
        {
            var (p, dir) = path.At(path.Length * i / poles);
            var right = Vector3.Cross(dir, Vector3.Up);
            mesh.AddBox(p + right * 2.8f + Vector3.Up * 3.4f, right, Vector3.Up, dir, 0.2f, 6.8f, 0.2f, color, Surface.Metal);
            mesh.AddBox(p + right * 1.4f + Vector3.Up * 6.4f, right, Vector3.Up, dir, 2.8f, 0.08f, 0.08f, color, Surface.Metal);
        }
    }

    private static void AddBufferStop(MeshBuilder mesh, TrackPath path)
    {
        var (position, forward) = path.At(path.Length);
        var right = Vector3.Cross(forward, Vector3.Up);
        foreach (float side in new[] { -1f, 1f })
            mesh.AddBox(position + right * (side * Gauge / 2) + Vector3.Up * 0.6f, right, Vector3.Up, forward,
                        0.16f, 0.9f, 0.3f, new Color(110, 108, 105), Surface.Metal);
        mesh.AddBox(position + Vector3.Up * 1.05f, right, Vector3.Up, forward,
                    2.3f, 0.3f, 0.3f, new Color(200, 50, 40), Surface.Plaster);
    }

    private static void AddSwitchStand(MeshBuilder mesh, TrackSwitch sw)
    {
        var forward = new Vector3(sw.DirX, 0, sw.DirZ);
        var right = Vector3.Cross(forward, Vector3.Up);
        var at = TrackPath.ToVector(sw.Position) - right * (sw.Side * 2.2f);
        mesh.AddBox(at + Vector3.Up * 0.4f, right, Vector3.Up, forward, 0.12f, 0.8f, 0.12f,
                    new Color(70, 70, 75), Surface.Metal);
        mesh.AddBox(at + Vector3.Up * 0.95f, right, Vector3.Up, forward, 0.35f, 0.35f, 0.35f,
                    new Color(255, 190, 40), Surface.Glow);
    }

    private static void AddTerrain(MeshBuilder mesh, Terrain terrain, int step)
    {
        var color = new Color(106, 128, 62);
        for (int z = 0; z < Terrain.Cells; z += step)
            for (int x = 0; x < Terrain.Cells; x += step)
                foreach (var (cx, cz) in new[] { (x, z), (x + step, z), (x + step, z + step), (x, z), (x + step, z + step), (x, z + step) })
                    mesh.AddTerrain(terrain.Vertex(cx, cz), terrain.Normal(cx, cz), color);
    }

    private static void AddTrack(MeshBuilder mesh, Vector3 start, Vector3 end)
    {
        float length = Vector3.Distance(start, end);
        if (length < 0.01f) return;

        var forward = Vector3.Normalize(end - start);
        var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.Up));
        var up = Vector3.Cross(right, forward);

        for (float d = 0.3f; d < length; d += 0.6f)
            mesh.AddBox(start + forward * d + up * 0.05f, right, up, forward,
                        2.5f, 0.1f, 0.25f, new Color(130, 92, 64), Surface.Wood);

        var middle = (start + end) / 2 + up * 0.18f;
        foreach (float side in new[] { -1f, 1f })
            mesh.AddBox(middle + right * side * Gauge / 2, right, up, forward,
                        0.07f, 0.16f, length, new Color(190, 188, 184), Surface.Metal);
    }

    private static void AddUpright(MeshBuilder mesh, Vector3 center, float w, float h, float l, Color color, Surface surface) =>
        mesh.AddBox(center, Vector3.Right, Vector3.Up, Vector3.Forward, w, h, l, color, surface);

    private static Vector3 ToVector(TrackPoint p) => new(p.X, p.Y, p.Z);
}