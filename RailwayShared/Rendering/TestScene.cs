using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class TestScene
{
    private const float Gauge = TrackMesh.Gauge;

    public static readonly Vector3 ChimneyTop = new(-7f, 5.9f, 2.5f);

    // poslední postavený terén (simulátor po něm chodí)
    private static Dictionary<MapTile, Terrain> _terrains = new();
    public static bool OnMap(float x, float z) => _terrains.ContainsKey(Terrain.TileAt(x, z));
    public static float HeightAt(float x, float z) =>
        _terrains.TryGetValue(Terrain.TileAt(x, z), out var t) ? t.HeightAt(x, z) : Terrain.Ground;

    private static int _terrainKey;
    private static MeshBuilder? _terrainMesh;

    // terén se přepočítá jen po změně kolejí nebo tilů
    private static MeshBuilder TerrainMesh(TrackMap map)
    {
        var hash = new HashCode();
        hash.Add(map.TerrainSlope);
        hash.Add(map.Scenery);
        foreach (var p in map.Points) hash.Add(p);
        foreach (var s in map.Segments) { hash.Add(s.Start); hash.Add(s.End); hash.Add(s.DirX); hash.Add(s.DirZ); }
        foreach (var t in map.AllTiles()) hash.Add(t);
        int key = hash.ToHashCode();
        if (_terrainMesh != null && key == _terrainKey) return _terrainMesh;

        var tiles = map.AllTiles().ToArray();
        var built = new Terrain[tiles.Length];
        Parallel.For(0, tiles.Length, i => built[i] = Terrain.Build(map, tiles[i]));
        _terrains = Enumerable.Range(0, tiles.Length).ToDictionary(i => tiles[i], i => built[i]);
        _terrainKey = key;
        _terrainMesh = new MeshBuilder();
        foreach (var t in built) AddTerrain(_terrainMesh, t, 2);
        return _terrainMesh;
    }

    public static MeshBuilder Create(TrackMap map)
    {
        var mesh = new MeshBuilder();

        // terén a zkušební budova
        mesh.Append(TerrainMesh(map));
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
        foreach (var o in map.Objects)
            mesh.Objects.Add(new ObjectInstance(o.File, new Vector3(o.X, HeightAt(o.X, o.Z) + o.Height, o.Z), o.Rotation, o.Scale));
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
                // kmen
                AddUpright(mesh, root + Vector3.Up * 1.5f * scale, 0.32f * scale, 3.0f * scale, 0.32f * scale,
                           new Color(118, 88, 62), Surface.Bark);
                // koruna z více blobů – méně „mlhový“ vzhled
                var dark = new Color((int)Next(45, 70), (int)Next(95, 125), (int)Next(35, 50));
                mesh.AddBlob(root + new Vector3(0, 3.6f, 0) * scale, new Vector3(1.5f, 1.3f, 1.5f) * scale, leaf, Surface.Leaves, i);
                mesh.AddBlob(root + new Vector3(0.55f, 4.2f, 0.3f) * scale, new Vector3(1.0f, 0.9f, 1.0f) * scale, dark, Surface.Leaves, i + 57);
                mesh.AddBlob(root + new Vector3(-0.4f, 4.0f, -0.2f) * scale, new Vector3(0.95f, 0.85f, 0.95f) * scale, leaf, Surface.Leaves, i + 113);
                mesh.AddBlob(root + new Vector3(0.1f, 4.7f, 0) * scale, new Vector3(0.8f, 0.7f, 0.8f) * scale, leaf, Surface.Leaves, i + 171);
            }
        }
    }

    // tint != null = náhled stavby nebo zvýraznění výběru
    public static void AddPath(MeshBuilder mesh, TrackPath path, TrackSegment segment, Color? tint)
    {
        float ramp = MathF.Max(1, MathF.Min(20, path.Length / 3));   // náběh náklonu
        var ballast = segment.Kind == TrackKind.Siding ? new Color(122, 104, 90)
                    : segment.Kind == TrackKind.Station ? new Color(158, 152, 145)
                    : new Color(146, 138, 130);

        TrackMesh.Frame At(float s)
        {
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
            return new TrackMesh.Frame(position, right, up, forward);
        }

        // na rovné vodorovné koleji stačí delší díly
        bool simple = path.Radius == null && MathF.Abs(path.Grade(path.Length / 2)) < 0.001f;
        int count = Math.Max(1, (int)MathF.Ceiling(path.Length / (simple ? 3f : 1.5f)));
        float step = path.Length / count;

        var previous = At(0);
        for (int i = 0; i < count; i++)
        {
            var next = At((i + 1) * step);
            TrackMesh.Run(mesh, previous, next, ballast, tint);

            if (tint == null && segment.Kind == TrackKind.Station && segment.Platform != 0)
            {
                var middle = At((i + 0.5f) * step);
                float o = segment.Platform * 2.4f;
                float piece = Vector3.Distance(previous.Position, next.Position) + 0.05f;
                var flatRight = Vector3.Normalize(Vector3.Cross(middle.Forward, Vector3.Up));
                var flatUp = Vector3.Cross(flatRight, middle.Forward);
                mesh.AddBox(middle.Position + flatRight * o + flatUp * 0.25f, flatRight, flatUp, middle.Forward,
                            1.4f, 0.6f, piece, new Color(185, 182, 176), Surface.Plaster);
                mesh.AddBox(middle.Position + flatRight * (o - segment.Platform * 0.62f) + flatUp * 0.56f,
                            flatRight, flatUp, middle.Forward, 0.14f, 0.03f, piece, new Color(240, 196, 60), Surface.Plaster);
            }
            previous = next;
        }

        if (tint == null)
        {
            var (color, surface) = segment.Style switch
            {
                TrackStyle.Brown => (new Color(150, 108, 72), Surface.Wood),
                TrackStyle.Concrete => (new Color(188, 184, 176), Surface.Plaster),
                _ => (new Color(92, 70, 55), Surface.Wood)
            };
            int sleepers = Math.Max(1, (int)(path.Length / TrackMesh.SleeperSpacing));
            float spacing = path.Length / sleepers;
            for (int k = 0; k < sleepers; k++)
                TrackMesh.Sleeper(mesh, At((k + 0.5f) * spacing), color, surface);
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
        // Realističtější přestavník (podle klasického mechanického návěstidla výhybky)
        var forward = new Vector3(sw.DirX, 0, sw.DirZ);
        var right = Vector3.Cross(forward, Vector3.Up);
        var at = TrackPath.ToVector(sw.Position) - right * (sw.Side * 2.2f);

        void Box(Vector3 center, float w, float h, float l, Color c, Surface s = Surface.Metal) =>
            mesh.AddBox(center, right, Vector3.Up, forward, w, h, l, c, s);

        // základna / patka
        Box(at + Vector3.Up * 0.08f, 0.45f, 0.16f, 0.45f, new Color(40, 40, 42));

        // svislý sloup
        Box(at + Vector3.Up * 0.55f, 0.11f, 0.9f, 0.11f, new Color(55, 55, 58));

        // horní držák cíle
        Box(at + Vector3.Up * 1.05f, 0.18f, 0.12f, 0.18f, new Color(45, 45, 48));

        // bílý cíl (deska / terč) – mírně nakloněný do strany
        var targetCenter = at + Vector3.Up * 1.15f + right * 0.22f;
        Box(targetCenter, 0.55f, 0.38f, 0.06f, Color.White, Surface.Plaster);
        // černý okraj cíle
        Box(targetCenter + forward * 0.01f, 0.58f, 0.41f, 0.03f, new Color(20, 20, 22));

        // páka s protizávažím (bílá koule)
        var leverPivot = at + Vector3.Up * 0.55f - right * 0.05f;
        // rameno páky
        Box(leverPivot + right * (-0.35f) + Vector3.Up * (-0.05f), 0.55f, 0.06f, 0.06f, new Color(60, 60, 65));
        // protizávaží (koule)
        mesh.AddBlob(leverPivot + right * (-0.62f) + Vector3.Up * (-0.12f),
                     new Vector3(0.18f, 0.18f, 0.18f), Color.White, Surface.Plaster, 42);
    }

    private static void AddTerrain(MeshBuilder mesh, Terrain terrain, int step)
    {
        var color = new Color(106, 128, 62);
        const int Block = 16;
        void Quad(int x, int z, int size)
        {
            foreach (var (cx, cz) in new[] { (x, z), (x + size, z), (x + size, z + size), (x, z), (x + size, z + size), (x, z + size) })
                mesh.AddTerrain(terrain.Vertex(cx, cz), terrain.Normal(cx, cz), color);
        }

        for (int bz = 0; bz < Terrain.Cells; bz += Block)
            for (int bx = 0; bx < Terrain.Cells; bx += Block)
            {
                // úplně rovný blok stačí jako jediný čtverec
                float level = terrain.Vertex(bx, bz).Y;
                bool flat = true;
                for (int z = bz; z <= bz + Block && flat; z++)
                    for (int x = bx; x <= bx + Block && flat; x++)
                        flat = terrain.Vertex(x, z).Y == level;
                if (flat) { Quad(bx, bz, Block); continue; }
                for (int z = bz; z < bz + Block; z += step)
                    for (int x = bx; x < bx + Block; x += step)
                        Quad(x, z, step);
            }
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