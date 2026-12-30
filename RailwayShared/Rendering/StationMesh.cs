using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class StationMesh
{
    private const float Edge = 1.7f;   // odstup hrany od osy koleje

    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        var tracks = new List<Vector3>();
        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
                for (float s = 0; s <= path.Length; s += 0.5f) tracks.Add(path.At(s).Position);

        foreach (var platform in map.Stations.SelectMany(s => s.Platforms))
            AddPlatform(mesh, platform, tracks);
    }

    private static void AddPlatform(MeshBuilder mesh, PlatformPiece p, List<Vector3> tracks)
    {
        if (TrackPath.FromSegment(p.Track) is not TrackPath path) return;
        var (width, height, color, surface) = p.Kind switch
        {
            PlatformKind.Peron => (1.8f, 0.25f, new Color(150, 130, 105), Surface.Gravel),
            PlatformKind.Drevene => (2.5f, 0.55f, new Color(140, 100, 65), Surface.Wood),
            _ => (5f, 0.75f, new Color(185, 182, 176), Surface.Plaster)
        };
        int count = Math.Max(1, (int)MathF.Ceiling(path.Length / 1.5f));
        float step = path.Length / count;

        for (int i = 0; i < count; i++)
        {
            var (at, dir) = path.At((i + 0.5f) * step);
            var right = Vector3.Cross(dir, Vector3.Up);
            var side = right * p.Side;

            // druhá kolej v cestě: nástupiště se zúží a kolej je pak na jeho druhé straně
            float outer = Edge + width;
            foreach (var q in tracks)
            {
                var d = q - at;
                float lateral = Vector3.Dot(d, side);
                if (lateral > 0.8f && MathF.Abs(d.Y) < 2 && MathF.Abs(Vector3.Dot(d, dir)) < 1)
                    outer = MathF.Min(outer, lateral - Edge);
            }
            float w = outer - Edge;
            if (w < 0.8f) continue;

            void Box(float offset, float y, float bw, float bh, float len, Color c, Surface s) =>
                mesh.AddBox(at + side * offset + Vector3.Up * y, right, Vector3.Up, dir, bw, bh, len, c, s);

            float mid = Edge + w / 2, long_ = step + 0.05f;
            Box(mid, height / 2, w, height, long_, color, surface);
            if (p.Kind != PlatformKind.Peron)
                Box(Edge + 0.6f, height + 0.01f, 0.15f, 0.02f, long_, new Color(240, 196, 60), Surface.Plaster);

            bool roof = p.Kind is PlatformKind.CervenaStrecha or PlatformKind.OcelovaStrecha;
            if (roof)
            {
                bool red = p.Kind == PlatformKind.CervenaStrecha;
                var top = red ? new Color(185, 70, 40) : new Color(175, 180, 185);
                Box(mid, height + 3.6f, w * 0.9f, 0.25f, long_, top, red ? Surface.Plaster : Surface.Metal);
                if (i % 6 == 3)
                {
                    Box(mid, height + 1.8f, 0.3f, 3.6f, 0.3f, new Color(55, 60, 70), Surface.Metal);
                    Box(mid, height + 2.8f, 0.15f, 0.55f, 2f, new Color(30, 60, 150), Surface.Plaster);  // tabule
                }
            }
            else if (i % 10 == 5 && p.Kind != PlatformKind.Peron)   // lampa
            {
                Box(mid, height + 1.8f, 0.12f, 3.6f, 0.12f, new Color(70, 70, 75), Surface.Metal);
                Box(mid, height + 3.6f, 0.4f, 0.15f, 0.4f, new Color(255, 230, 160), Surface.Glow);
            }
            if (i % 12 == 8 && w > 2)   // lavička
                Box(mid, height + 0.35f, 0.5f, 0.15f, 1.6f, new Color(120, 80, 50), Surface.Wood);
        }
    }
}
