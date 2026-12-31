using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Geometry;

// Cesta po kolejích přes všechny zastávky scénáře.
public class Route
{
    private readonly List<Vector3> _points = new();
    private readonly List<float> _distance = new();
    public List<float> Speeds { get; } = new();
    public List<float> Stops { get; } = new();   // kde má zastavit čelo vlaku
    public float Length => _distance.Count > 0 ? _distance[^1] : 0;

    public int IndexAt(float s)
    {
        int i = _distance.BinarySearch(s);
        return Math.Clamp(i < 0 ? ~i - 1 : i, 0, _points.Count - 2);
    }

    public Vector3 At(float s)
    {
        int i = IndexAt(s);
        float step = MathF.Max(0.001f, _distance[i + 1] - _distance[i]);
        return Vector3.Lerp(_points[i], _points[i + 1], (s - _distance[i]) / step);
    }

    private void Push(Vector3 p, float speed)
    {
        float d = _points.Count == 0 ? 0 : Vector3.Distance(_points[^1], p);
        if (_points.Count > 0 && d < 0.3f) return;
        _distance.Add(Length + d);
        _points.Add(p);
        Speeds.Add(speed);
    }

    public static Route? Build(TrackMap map, Scenario scenario, out string error,
                               float trainLength = Rendering.TrainModel.UnitLength)
    {
        error = "Scénář potřebuje aspoň dvě zastávky";
        if (scenario.Stops.Count < 2) return null;

        var segments = map.Segments.Where(s => TrackPath.FromSegment(s) != null).ToList();
        var lines = segments.Select(s =>
        {
            var path = TrackPath.FromSegment(s)!;
            int n = Math.Max(1, (int)MathF.Ceiling(path.Length));
            return Enumerable.Range(0, n + 1).Select(i => path.At(path.Length * i / n)).ToArray();
        }).ToList();

        var targets = new List<(int Line, int Index)>();
        foreach (var stop in scenario.Stops)
        {
            var track = map.Stations.FirstOrDefault(s => s.Name == stop.Station)?.Tracks.FirstOrDefault(t => t.Name == stop.Track);
            int line = track == null ? -1 : segments.FindIndex(s => s.Start == track.Start && s.End == track.End);
            if (line < 0) { error = $"Nenašel jsem kolej {stop.Track} ve stanici {stop.Station}"; return null; }
            targets.Add((line, lines[line].Length / 2));
        }

        // hledání do šířky; vlak nikdy neotáčí směr
        List<(int L, int I, int S)>? Find((int L, int I, int S) from, (int Line, int Index) goal)
        {
            var parent = new Dictionary<(int, int, int), (int, int, int)>();
            var queue = new Queue<(int, int, int)>();
            queue.Enqueue(from);
            parent[from] = from;
            while (queue.Count > 0)
            {
                var (l, i, sign) = queue.Dequeue();
                if (l == goal.Line && i == goal.Index)
                {
                    var result = new List<(int, int, int)>();
                    for (var c = (l, i, sign); c != from; c = parent[c]) result.Add(c);
                    result.Reverse();
                    return result;
                }
                void Visit((int, int, int) next)
                {
                    if (parent.TryAdd(next, (l, i, sign))) queue.Enqueue(next);
                }
                int j = i + sign;
                bool end = j < 0 || j >= lines[l].Length;
                if (!end) Visit((l, j, sign));
                var (p, d) = lines[l][i];
                for (int m = 0; m < lines.Count; m++)
                {
                    if (m == l) continue;
                    int skip = end ? 1 : Math.Max(1, lines[m].Length - 1);
                    for (int n = 0; n < lines[m].Length; n += skip)
                    {
                        var (q, e) = lines[m][n];
                        float dot = Vector3.Dot(d * sign, e);
                        if ((end || n == 0 || n == lines[m].Length - 1) && Vector3.DistanceSquared(p, q) < 0.36f && MathF.Abs(dot) > 0.9f)
                            Visit((m, n, dot > 0 ? 1 : -1));
                    }
                }
            }
            return null;
        }

        foreach (int direction in new[] { 1, -1 })
        {
            var route = new Route();
            var (line, index) = targets[0];
            var state = (line, Math.Clamp(index - direction * 20, 0, lines[line].Length - 1), direction);
            void Add((int L, int I, int S) c) => route.Push(lines[c.L][c.I].Position, segments[c.L].Speed);
            Add(state);
            bool ok = true;
            for (int t = 0; t < targets.Count && ok; t++)
            {
                var path = Find(state, targets[t]);
                if (path == null) { ok = false; error = $"Do stanice {scenario.Stops[t].Station} nevede cesta"; break; }
                foreach (var c in path) { Add(c); state = c; }
                route.Stops.Add(route.Length + trainLength / 2);
            }
            if (!ok) continue;
            // dojezd za poslední zastávkou
            var last = route._points[^1];
            var forward = Vector3.Normalize(last - route._points[^2]);
            for (int i = 1; i <= 40 + trainLength / 2; i++) route.Push(last + forward * i, route.Speeds[^1]);
            return route;
        }
        return null;
    }
}
