using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using RailwayShared.Rendering;

namespace OdjezdEditor;

// Cestující, světla vlaku a pípnutí dveří.
public partial class EditorGame
{
    private const float Floor = 0.87f;   // výška podlahy vlaku nad kolejí

    // X = vzdálenost po trase, Y = odstup od osy koleje, Z = výška
    private class Passenger
    {
        public int Stop, Side;
        public bool Boarding, Moving, Active;
        public float Delay, Walk, Height;
        public Vector3 At, Heading;
        public Queue<Vector3> Path = new();
        public Color Shirt, Trousers;
    }

    private readonly List<Passenger> _passengers = new();
    private readonly HashSet<int> _exchanged = new();
    private SoundEffect? _beep;
    private int _aboard, _carried;   // ve vlaku teď a celkem nastoupilo

    private bool DoorwayBusy => _passengers.Any(p => p.Active);
    private int Waiting(int stop) => _passengers.Count(p => p.Stop == stop && p.Boarding && !p.Active);
    private float Between(float a, float b) => a + (b - a) * _random.NextSingle();

    private Passenger NewPassenger(int stop, int side, float height, bool boarding)
    {
        var shirts = new[] { new Color(190, 50, 45), new Color(45, 90, 170), new Color(60, 130, 70),
                             new Color(220, 170, 40), new Color(120, 60, 140), new Color(225, 225, 220) };
        var trousers = new[] { new Color(40, 50, 80), new Color(50, 50, 55), new Color(110, 90, 65) };
        return new Passenger
        {
            Stop = stop, Side = side, Height = height, Boarding = boarding,
            Shirt = shirts[_random.Next(shirts.Length)], Trousers = trousers[_random.Next(trousers.Length)]
        };
    }

    private void SpawnPassengers()
    {
        _passengers.Clear();
        _aboard = _carried = 0;
        _exchanged.Clear();
        var stops = Map.Scenarios[_scenario].Stops;
        for (int i = 0; i < stops.Count - 1; i++)   // na konečné nikdo nečeká
        {
            var (side, height) = PlatformAt(stops[i].Station, _route!.Stops[i]);
            if (side == 0) continue;
            var doors = DoorsAtPlatform(stops[i].Station, _route.Stops[i]);
            if (doors.Length == 0) continue;
            for (int n = _random.Next(5, 11) + 3 * (_consist!.Vehicles.Count - 1); n > 0; n--)
            {
                var p = NewPassenger(i, side, height, true);
                p.At = new Vector3(doors[_random.Next(doors.Length)] + Between(-5, 5), Between(2.4f, 3.3f), height);
                p.Heading = new Vector3(0, -1, 0);   // kouká ke koleji
                _passengers.Add(p);
            }
        }
    }

    // dveře, které při daném čele vlaku stojí u nástupiště (vzdálenost po trase)
    private float[] DoorsAtPlatform(string station, float front) =>
        _consist!.Doors().Select(d => front - d).Where(s => PlatformNear(station, s, 4.5f).Side != 0).ToArray();

    // jakmile se dveře otevřou, nejdřív lidé vystoupí a pak nastoupí
    private void StartExchange()
    {
        var stops = Map.Scenarios[_scenario].Stops;
        var (side, height) = PlatformAt(stops[_next].Station, _front);
        if (side == 0) return;
        var doors = DoorsAtPlatform(stops[_next].Station, _front);
        if (doors.Length == 0) return;
        var delay = new float[doors.Length];

        if (_exchanged.Add(_next))
        {
            // na konečné vystoupí všichni
            int leaving = _next == stops.Count - 1 ? _aboard : Math.Min(_aboard, _random.Next(1, 6));
            _aboard -= leaving;
            for (int n = leaving; n > 0; n--)
            {
                int d = n % doors.Length;
                var p = NewPassenger(_next, side, height, false);
                p.At = new Vector3(doors[d], 1.2f, Floor);
                p.Delay = delay[d] += 0.9f;
                p.Active = true;
                p.Path.Enqueue(new Vector3(doors[d], 2.3f, height));
                p.Path.Enqueue(new Vector3(doors[d] + Between(-7, 7), Between(3, 3.4f), height));
                _passengers.Add(p);
            }
        }

        foreach (var p in _passengers.Where(q => q.Stop == _next && q.Boarding && !q.Active)
                                     .OrderBy(q => doors.Min(x => MathF.Abs(q.At.X - x))))
        {
            int d = Enumerable.Range(0, doors.Length).MinBy(k => MathF.Abs(p.At.X - doors[k]));
            p.Side = side;
            p.Delay = delay[d] += 0.9f;
            p.Active = true;
            p.Path.Clear();
            p.Path.Enqueue(new Vector3(doors[d], 2.2f, height));
            p.Path.Enqueue(new Vector3(doors[d], 1.1f, Floor));
        }
    }

    private void UpdatePassengers(float dt)
    {
        if (_doorOpen >= 1 && _served && !DoorwayBusy && (Waiting(_next) > 0 || !_exchanged.Contains(_next)))
            StartExchange();

        foreach (var p in _passengers.Where(q => q.Active).ToList())
        {
            p.Moving = false;
            if ((p.Delay -= dt) > 0) continue;
            var delta = p.Path.Peek() - p.At;
            float step = 1.6f * dt, distance = delta.Length();
            if (distance > step)
            {
                p.At += delta / distance * step;
                p.Heading = delta;
                p.Moving = true;
                p.Walk += dt * 8;
                continue;
            }
            p.At = p.Path.Dequeue();
            if (p.Path.Count > 0) continue;
            _passengers.Remove(p);   // nastoupil, nebo odešel
            if (p.Boarding) { _aboard++; _carried++; }
        }

        var mesh = new MeshBuilder();
        foreach (var p in _passengers)
            if (p.Active ? p.Boarding || p.Delay <= 0 : true) AddPassenger(mesh, p);
        UpdateWorld(mesh, dt);
        Renderer.Actors = mesh.Parts.Values.SelectMany(v => v).ToArray();
    }

    private void AddPassenger(MeshBuilder mesh, Passenger p)
    {
        var along = Vector3.Normalize(_route!.At(p.At.X + 1) - _route.At(p.At.X - 1));
        var right = Vector3.Normalize(Vector3.Cross(along, Vector3.Up));
        var feet = _route.At(p.At.X) + right * (p.Side * p.At.Y) + Vector3.Up * p.At.Z;
        var forward = along * p.Heading.X + right * (p.Side * p.Heading.Y);
        forward = forward.LengthSquared() > 0.001f ? Vector3.Normalize(forward) : along;
        var across = Vector3.Cross(forward, Vector3.Up);
        float swing = p.Moving ? MathF.Sin(p.Walk) * 0.25f : 0;

        void Box(float x, float y, float z, float w, float h, float l, Color color) =>
            mesh.AddBox(feet + across * x + Vector3.Up * y + forward * z, across, Vector3.Up, forward,
                        w, h, l, color, Surface.Plaster);

        var skin = new Color(225, 180, 150);
        foreach (int s in new[] { -1, 1 })
        {
            Box(s * 0.11f, 0.42f, s * swing, 0.16f, 0.84f, 0.18f, p.Trousers);
            Box(s * 0.31f, 1.12f, -s * swing * 0.6f, 0.1f, 0.62f, 0.12f, p.Shirt);
        }
        Box(0, 1.16f, 0, 0.48f, 0.66f, 0.26f, p.Shirt);
        Box(0, 1.64f, 0, 0.26f, 0.28f, 0.26f, skin);
        Box(0, 1.8f, -0.02f, 0.28f, 0.08f, 0.29f, p.Trousers);
    }

    private void ApplyLights((Microsoft.Xna.Framework.Graphics.Texture2D, SceneVertex[])[] vehicle)
    {
        Renderer.HeadlightOn = _lights;
        var white = _white ??= White();
        if (!_lights) { Renderer.Glowing = new[] { (white, _worldGlow) }; return; }

        var head = _route!.At(_front);
        var forward = Vector3.Normalize(head - _route.At(_front - 8));
        Renderer.HeadPosition = head + forward * 0.3f + Vector3.Up * 1.8f;
        Renderer.HeadDirection = Vector3.Normalize(forward - Vector3.Up * 0.08f);

        Renderer.Glowing = vehicle.Where(part => _consist!.IsInside(part.Item1))
            .Append((white, _consist!.Lamps(_route, _front))).Append((white, _worldGlow)).ToArray();
    }

    private Microsoft.Xna.Framework.Graphics.Texture2D? _white;

    private Microsoft.Xna.Framework.Graphics.Texture2D White()
    {
        var texture = new Microsoft.Xna.Framework.Graphics.Texture2D(GraphicsDevice, 1, 1);
        texture.SetData(new[] { Color.White });
        return texture;
    }

    // zvuky se počítají v kódu, žádné soubory nejsou potřeba
    private static SoundEffect Tone(float seconds, params float[] frequencies)
    {
        const int rate = 44100;
        int count = (int)(rate * seconds);
        var data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;
            float fade = MathF.Min(1, MathF.Min(t, seconds - t) / 0.03f);
            float value = frequencies.Sum(f => MathF.Sin(MathHelper.TwoPi * f * t)) / frequencies.Length;
            short sample = (short)(value * fade * 12000);
            data[i * 2] = (byte)sample;
            data[i * 2 + 1] = (byte)(sample >> 8);
        }
        return new SoundEffect(data, rate, AudioChannels.Mono);
    }

    private void Beep()
    {
        try { (_beep ??= Tone(0.35f, 1200)).Play(); }
        catch (NoAudioHardwareException) { }
    }
}
