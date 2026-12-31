using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;

namespace OdjezdEditor;

// Živý svět během jízdy: přejezdy se závorami, auta, semafory a protijedoucí vlaky.
public partial class EditorGame
{
    private class OtherTrain
    {
        public required Route Route;
        public required string Name;
        public Vector3 Meet;
        public float Front, Speed, Wait = 6;
        public bool Leaving;
    }

    private class Crossing
    {
        public Vector3 At;
        public float Closed;   // 0 = závory nahoře, 1 = dole
        public readonly float[] Cars = { -20, 15, 110, 80 };   // z souřadnice aut
    }

    private readonly List<OtherTrain> _others = new();
    private readonly List<Crossing> _crossings = new();
    private SceneVertex[] _worldGlow = Array.Empty<SceneVertex>();
    private float _worldTime;

    private void StartWorld()
    {
        _others.Clear();
        _crossings.Clear();
        _crossings.AddRange(Map.Crossings.Select(c => new Crossing { At = TrackPath.ToVector(c) }));
        foreach (var meet in Map.Scenarios[_scenario].Meetings)
        {
            var trip = new Scenario();
            trip.Stops.Add(new ScenarioStop { Station = meet.Station, Track = meet.Track });
            trip.Stops.Add(new ScenarioStop { Station = meet.To, Track = meet.ToTrack });
            var route = Route.Build(Map, trip, out _);
            if (route == null) continue;
            var middle = route.At(route.Stops[0] - TrainModel.UnitLength / 2);
            _others.Add(new OtherTrain { Route = route, Name = meet.Name, Meet = middle, Front = route.Stops[0] });
        }
    }

    private IEnumerable<Microsoft.Xna.Framework.Graphics.VertexPositionColorTexture> OtherContacts() =>
        _others.Where(o => Vector3.Distance(o.Meet, _route!.At(_front)) < 900 || o.Leaving)
               .SelectMany(o => Consist.Contact(o.Route, o.Front, TrainModel.UnitLength));

    // vozidla protijedoucích vlaků
    private IEnumerable<(Microsoft.Xna.Framework.Graphics.Texture2D, SceneVertex[])> OtherVehicles() =>
        _others.Where(o => Vector3.Distance(o.Meet, _route!.At(_front)) < 900 || o.Leaving)
               .SelectMany(o => _train!.Build(o.Route, o.Front));

    private void UpdateWorld(MeshBuilder mesh, float dt)
    {
        _worldTime += dt;
        var head = _route!.At(_front);
        var glow = new MeshBuilder();

        foreach (var other in _others.ToList())
        {
            var mine = _route.At(_front - _consist!.Length / 2);
            // odjede, až zastavíš ve stejné stanici
            if (!other.Leaving && _speed < 0.1f && Vector3.Distance(mine, other.Meet) < 80 && (other.Wait -= dt) <= 0)
            {
                other.Leaving = true;
                _message = $"{other.Name} odjíždí";
                _sounds?.HornShort.Play(0.5f, 0, 0);
            }
            if (!other.Leaving) continue;
            other.Speed = MathF.Min(20, other.Speed + 0.5f * dt);
            other.Front += other.Speed * dt;
            if (other.Front > other.Route.Length - 2) _others.Remove(other);
        }

        var trains = _others.Select(o => (Head: o.Route.At(o.Front), Tail: o.Route.At(o.Front - TrainModel.UnitLength), Moving: o.Leaving))
                            .Append((Head: head, Tail: _route.At(_front - _consist!.Length), Moving: _speed > 0.3f)).ToList();

        foreach (var crossing in _crossings)
        {
            if (MathF.Abs(crossing.At.X - head.X) > 700) continue;
            bool closed = trains.Any(t =>
            {
                float toHead = crossing.At.X - t.Head.X, direction = t.Head.X - t.Tail.X;
                bool on = toHead * (crossing.At.X - t.Tail.X) <= 0 || MathF.Abs(toHead) < 25;
                return on || (t.Moving && toHead * direction > 0 && MathF.Abs(toHead) < 250);
            });
            crossing.Closed = Math.Clamp(crossing.Closed + (closed ? dt : -dt) / 4, 0, 1);
            AddCrossing(mesh, glow, crossing, closed, dt);
        }

        // návěstidla: aspect podle obsazenosti úseku (SignalLogic)
        var occupied = SignalLogic.OccupiedBy(Map, trains.Select(t => (t.Head, t.Tail)));
        for (int si = 0; si < Map.Signals.Count; si++)
        {
            var signal = Map.Signals[si];
            var at = TrackPath.ToVector(signal.Position);
            if (Vector3.Distance(at, head) > 700) continue;
            var f = new Vector3(signal.DirX, 0, signal.DirZ);
            var r = Vector3.Cross(f, Vector3.Up);
            var aspect = SignalLogic.Aspect(Map, si, occupied);
            float mast = signal.Type switch { SignalType.Stozarovy => 4.2f, SignalType.Nizky => 2.1f, _ => 0.35f };
            int lamps = (int)(signal.Lamps == 0 ? SignalLamps.Four : signal.Lamps);
            float headH = 0.28f + lamps * 0.34f;
            Color[] order = lamps switch
            {
                2 => new[] { Color.Lime, Color.Red },
                3 => new[] { Color.Lime, Color.Red, Color.White },
                _ => new[] { Color.Yellow, Color.Lime, Color.Red, Color.White }
            };
            int litIdx = aspect switch
            {
                SignalAspect.Red => Array.IndexOf(order, Color.Red),
                SignalAspect.Yellow => Array.IndexOf(order, Color.Yellow) is int y && y >= 0 ? y : Array.IndexOf(order, Color.Lime),
                _ => Array.IndexOf(order, Color.Lime)
            };
            if (litIdx < 0) litIdx = 0;
            for (int i = 0; i < order.Length; i++)
            {
                float ly = mast + headH - 0.22f - i * 0.34f;
                bool lit = i == litIdx;
                var color = lit ? order[i] : order[i] * 0.12f;
                (lit ? glow : mesh).AddBox(at + r * 2.6f - f * 0.18f + Vector3.Up * ly,
                    r, Vector3.Up, f, 0.26f, 0.26f, 0.08f, color, Surface.Glow);
            }
        }
        _worldGlow = glow.Parts.Values.SelectMany(v => v).ToArray();
    }

    private void AddCrossing(MeshBuilder mesh, MeshBuilder glow, Crossing c, bool closed, float dt)
    {
        var at = c.At;
        void Box(MeshBuilder to, float x, float y, float z, float w, float h, float l, Color color) =>
            to.AddBox(at + new Vector3(x, y, z), Vector3.Right, Vector3.Up, Vector3.Backward, w, h, l, color, Surface.Plaster);

        foreach (int side in new[] { -1, 1 })
        {
            float x = side * 4.6f, z = side * 6f;
            // stožár s výstražným křížem
            Box(mesh, x, 1.8f, z, 0.18f, 3.6f, 0.18f, Color.Gray);
            foreach (int tilt in new[] { -1, 1 })
            {
                var right = Vector3.Normalize(new Vector3(1, tilt * 0.6f, 0));
                var up = Vector3.Cross(Vector3.Backward, right);
                var center = at + new Vector3(x, 4.1f, z + side * (0.1f + tilt * 0.01f));
                mesh.AddBox(center, right, up, Vector3.Backward, 1.6f, 0.28f, 0.05f, new Color(200, 30, 30), Surface.Plaster);
                mesh.AddBox(center, right, up, Vector3.Backward, 1.45f, 0.14f, 0.08f, Color.White, Surface.Plaster);
            }
            Box(mesh, x, 3.0f, z, 1.2f, 1f, 0.25f, new Color(15, 15, 18));
            Box(mesh, x, 2.3f, z, 1.2f, 0.3f, 0.1f, Color.White);
            // červená střídavě bliká, bílá když je volno
            bool phase = _worldTime % 1f < 0.5f;
            foreach (int lamp in new[] { -1, 1 })
            {
                bool lit = (closed || c.Closed > 0) && (lamp < 0) == phase;
                Box(lit ? glow : mesh, x + lamp * 0.3f, 3.15f, z + side * 0.16f, 0.34f, 0.34f, 0.08f, lit ? Color.Red : new Color(70, 10, 10));
            }
            if (!closed && c.Closed <= 0 && phase) Box(glow, x, 2.75f, z + side * 0.16f, 0.22f, 0.22f, 0.08f, Color.White);

            // závora přes pruh
            float angle = (1 - c.Closed) * 1.45f;
            var along = new Vector3(-side * MathF.Cos(angle), MathF.Sin(angle), 0);
            var across = Vector3.Cross(along, Vector3.Backward);
            var pivot = at + new Vector3(side * 4f, 1.1f, z - side * 0.4f);
            for (int i = 0; i < 8; i++)
                mesh.AddBox(pivot + along * (0.25f + i * 0.48f), along, across, Vector3.Backward, 0.48f, 0.13f, 0.1f,
                            i % 2 == 0 ? new Color(200, 30, 30) : Color.White, Surface.Plaster);
        }

        // auta jezdí po silnici a před spuštěnými závorami zastaví
        Color[] paint = { new(40, 90, 180), new(190, 40, 40), new(230, 230, 230), new(240, 180, 30) };
        for (int i = 0; i < c.Cars.Length; i++)
        {
            int way = i < 2 ? 1 : -1;
            float z = c.Cars[i] - at.Z, next = z + way * 9 * dt;
            float line = -way * 8f;
            if ((closed || c.Closed > 0.05f) && z * way <= line * way && next * way > line * way) next = line;
            // odstup od auta před ním
            int ahead = i ^ 1;
            float gap = (c.Cars[ahead] - at.Z - z) * way;
            if (gap > 0 && gap < 6) next = z;
            if (next * way > 90) next = -way * 70;
            c.Cars[i] = at.Z + next;

            float x = -way * 1.6f;
            Box(mesh, x, 0.7f, next, 1.8f, 0.6f, 4f, paint[i]);
            Box(mesh, x, 1.25f, next - way * 0.3f, 1.65f, 0.55f, 2f, new Color(50, 70, 95));
            Box(mesh, x, 1.57f, next - way * 0.3f, 1.7f, 0.1f, 2.05f, paint[i]);
            foreach (float wx in new[] { -0.85f, 0.85f })
                foreach (float wz in new[] { -1.3f, 1.3f }) Box(mesh, x + wx, 0.38f, next + wz, 0.25f, 0.62f, 0.62f, new Color(20, 20, 20));
            Box(glow, x, 0.75f, next + way * 2.02f, 1.4f, 0.14f, 0.05f, new Color(255, 245, 200));
        }
    }
}
