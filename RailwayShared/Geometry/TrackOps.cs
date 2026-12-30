using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Geometry;

public static class TrackOps
{
    public static TrackPoint ToPoint(Vector3 v) => new(v.X, v.Y, v.Z);

    // Rovnoběžná kolej o "offset" metrů vpravo (soustředný oblouk).
    public static TrackPath? Parallel(TrackPath path, float offset)
    {
        if (offset == 0) return path;
        var (start, startDirection) = path.At(0);
        var (end, endDirection) = path.At(path.Length);
        return TrackPath.Create(start + Vector3.Cross(startDirection, Vector3.Up) * offset, startDirection,
                                end + Vector3.Cross(endDirection, Vector3.Up) * offset, 1f);
    }

    public static TrackSegment ToSegment(TrackPath path, int speed, TrackKind kind, float cant)
    {
        var (start, direction) = path.At(0);
        var end = path.At(path.Length).Position;
        return new TrackSegment(ToPoint(start), direction.X, direction.Z, ToPoint(end), 1, speed, kind, cant);
    }

    // Starší mapy měly dvě koleje v jednom úseku, teď má každá kolej vlastní.
    public static void SplitMultiTracks(TrackMap map)
    {
        var result = new List<TrackSegment>();
        foreach (var segment in map.Segments)
        {
            if (segment.Tracks <= 1 || TrackPath.FromSegment(segment) is not TrackPath path)
            {
                result.Add(segment);
                continue;
            }
            for (int t = 0; t < segment.Tracks; t++)
                if (Parallel(path, (t - (segment.Tracks - 1) / 2f) * 4f) is TrackPath track)
                    result.Add(ToSegment(track, segment.Speed, segment.Kind, segment.Cant));
        }
        map.Segments = result;
    }

    // Převýšení podle rychlosti a poloměru (mm), nejvýš 150.
    public static float AutoCant(int speed, float? radius) =>
        radius is float r ? MathF.Round(MathF.Min(150, 0.67f * 11.8f * speed * speed / MathF.Abs(r)) / 5) * 5 : 0;

    // Nejvyšší rychlost v oblouku při nedostatku převýšení 100 mm.
    public static int MaxSpeed(float? radius, float cant) =>
        radius is float r ? (int)MathF.Sqrt((cant + 100) * MathF.Abs(r) / 11.8f) : 320;

    public static bool Touches(TrackSegment a, TrackSegment b)
    {
        bool Near(TrackPoint p, TrackPoint q) => Vector3.Distance(TrackPath.ToVector(p), TrackPath.ToVector(q)) < 0.3f;
        return Near(a.Start, b.Start) || Near(a.Start, b.End) || Near(a.End, b.Start) || Near(a.End, b.End);
    }

    // Zruší výhybky, u kterých už chybí odbočná nebo hlavní kolej.
    public static void PruneSwitches(TrackMap map)
    {
        map.Switches.RemoveAll(sw =>
        {
            var at = TrackPath.ToVector(sw.Position);
            int touching = 0;
            foreach (var segment in map.Segments)
            {
                if (TrackPath.FromSegment(segment) is not TrackPath path) continue;
                for (float s = 0; s <= path.Length + 0.5f; s += 0.5f)
                    if (Vector3.Distance(path.At(MathF.Min(s, path.Length)).Position, at) < 0.6f)
                    {
                        touching++;
                        break;
                    }
            }
            return touching < 2;
        });
    }
}
