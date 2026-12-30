using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Geometry;

public static class SignalLogic
{
    // true = mezi signálem a dalším signálem (nebo koncem koleje) stojí vlak
    public static bool IsOccupied(TrackMap map, Signal signal)
    {
        var lines = new List<List<(Vector3 P, Vector3 D)>>();
        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
            {
                int n = Math.Max(1, (int)MathF.Ceiling(path.Length));
                lines.Add(Enumerable.Range(0, n + 1).Select(i => path.At(path.Length * i / n)).ToList());
            }

        var trains = new List<Vector3>();
        foreach (var t in map.Trains)
            for (int o = -5; o <= 5; o++)
                trains.Add(TrackPath.ToVector(t.Position) + new Vector3(t.DirX, 0, t.DirZ) * o);

        var start = TrackPath.ToVector(signal.Position);
        var heading = new Vector3(signal.DirX, 0, signal.DirZ);
        var queue = new Queue<(int Line, int Index, int Sign)>();
        var seen = new HashSet<(int, int, int)>();

        // přidá všechny koleje, na které se z bodu dá pokračovat daným směrem
        void Join(Vector3 at, Vector3 dir, bool fromEnd)
        {
            for (int l = 0; l < lines.Count; l++)
                for (int i = 0; i < lines[l].Count; i++)
                {
                    var (p, d) = lines[l][i];
                    bool isEnd = i == 0 || i == lines[l].Count - 1;
                    float dot = Vector3.Dot(d, dir);
                    if ((fromEnd || isEnd) && Vector3.DistanceSquared(p, at) < 0.36f && MathF.Abs(dot) > 0.9f)
                        queue.Enqueue((l, i, dot > 0 ? 1 : -1));
                }
        }

        Join(start, heading, true);
        while (queue.Count > 0)
        {
            var state = queue.Dequeue();
            if (!seen.Add(state)) continue;
            var (l, i, sign) = state;
            var p = lines[l][i].P;
            var dir = lines[l][i].D * sign;

            if (trains.Any(t => Vector3.DistanceSquared(t, p) < 2.25f)) return true;

            // další signál ve stejném směru ukončuje úsek
            if (Vector3.Distance(p, start) > 2 && map.Signals.Any(s =>
                    Vector3.Distance(TrackPath.ToVector(s.Position), p) < 0.8f &&
                    Vector3.Dot(new Vector3(s.DirX, 0, s.DirZ), dir) > 0.9f))
                continue;

            int next = i + sign;
            bool atEnd = next < 0 || next >= lines[l].Count;
            if (!atEnd) queue.Enqueue((l, next, sign));
            Join(p, dir, atEnd);
        }
        return false;
    }
}
