using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

public partial class EditorGame
{
    private class TrainCamera : OrbitCamera
    {
        public Vector3 Eye, Look;
        public override Vector3 Position => Eye;
        public override Vector3 Target => Look;
        public override Matrix View => Matrix.CreateLookAt(Eye, Look, Vector3.Up);
        public override void Update(GameTime t, KeyboardState k, MouseState m, bool a, bool b) { }
    }

    private Route? _route;            // není null = právě se jede
    private TrainModel? _train;
    private OrbitCamera? _editorCamera;
    private float _front, _speed, _clock, _score, _doors, _over;
    private int _lever, _next, _view;
    private bool _served, _finished;
    private string _message = "";
    private float _orbitYaw, _orbitPitch, _orbitDistance;
    private int _doorSide;
    private MouseState _driveMouse;

    private static float Seconds(string time) => TimeSpan.TryParse(time, out var t) ? (float)t.TotalSeconds : 0;
    private static string Clock(float s) => TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss");

    private void StartDrive()
    {
        var scenario = Map.Scenarios[_scenario];
        var route = Route.Build(Map, scenario, out var error);
        if (route == null) { _status = _scenarioError = error; return; }
        try { _train ??= new TrainModel(GraphicsDevice); }
        catch (Exception ex) { _status = _scenarioError = "Model vlaku: " + ex.Message; return; }

        _scenarioError = "";
        _tool = Tool.Select;
        _selected = _segment = -1;
        RebuildScene();
        _route = route;
        _front = route.Stops[0];
        _speed = _over = 0;
        _lever = -2;
        _next = 0;
        _score = 1000;
        _served = true;
        _finished = false;
        _doors = 0;
        _clock = Seconds(scenario.Stops[0].Departure) - 30;
        _message = "Připrav se na odjezd";
        _editorCamera = Camera;
        Camera = new TrainCamera();
        _view = 0;
        _doorSide = 0;
        _orbitYaw = 1.2f; _orbitPitch = 0.25f; _orbitDistance = 35;
        _driveMouse = Mouse.GetState();
        UpdateDrive(0);
    }

    private void StopDrive()
    {
        _route = null;
        Renderer.Vehicle = null;
        Camera = _editorCamera!;
        _tool = Tool.Scenarios;
        RebuildScene();
    }

    private void UpdateDrive(float dt)
    {
        if (_route == null) return;
        if (WasPressed(Keys.Escape)) { StopDrive(); return; }
        var stops = Map.Scenarios[_scenario].Stops;

        if (!_finished)
        {
            _clock += dt;
            if (WasPressed(Keys.W) || WasPressed(Keys.Up)) _lever = Math.Min(4, _lever + 1);
            if (WasPressed(Keys.S) || WasPressed(Keys.Down)) _lever = Math.Max(-4, _lever - 1);
            if (WasPressed(Keys.Space)) _lever = -4;
            if (WasPressed(Keys.C)) _view = (_view + 1) % 4;
            _doors = MathF.Max(0, _doors - dt);

            int i = _route.IndexAt(_front);
            float grade = (_route.At(_front).Y - _route.At(_front - 10).Y) / 10;
            float force = _lever > 0 ? _lever * 0.23f * (1 - _speed / 45) : _lever * 0.25f;
            if (_doors > 0) force = -1;
            float drag = _speed > 0 ? 0.01f + _speed * 0.0008f : 0;
            _speed = MathF.Max(0, _speed + (force - drag - 9.81f * grade) * dt);
            _front = MathF.Min(_front + _speed * dt, _route.Length);

            float limit = _route.Speeds[i];
            if (_speed * 3.6f > limit + 5) { _over += dt; _score -= 5 * dt; }

            float to = _route.Stops[_next] - _front;
            if (_served)
            {
                // čeká se na odjezd
                if (_next < stops.Count - 1 && _speed > 0.5f)
                {
                    if (_clock < Seconds(stops[_next].Departure)) { _score -= 50; _message = "Odjel jsi před časem!"; }
                    else _message = "Šťastnou cestu";
                    _next++;
                    _served = false;
                }
            }
            else if (MathF.Abs(to) < 15 && _speed < 0.05f)
            {
                _message = "Stojíš. E = otevřít dveře";
                if (WasPressed(Keys.E))
                {
                    float late = MathF.Max(0, _clock - Seconds(stops[_next].Arrival));
                    _score -= MathF.Abs(to) * 2 + MathF.Min(late, 200) * 0.5f;
                    _doors = 8;
                    _doorSide = PlatformSide(stops[_next].Station);
                    _served = true;
                    _message = $"Přesnost {MathF.Abs(to):0.0} m, zpoždění {late:0} s";
                    if (_next == stops.Count - 1) _finished = true;
                }
            }
            else if (to < -15)
            {
                _score -= 150;
                _message = $"Projel jsi {stops[_next].Station}!";
                if (_next == stops.Count - 1) _finished = true; else _next++;
            }
        }

        float open = _doors > 0 ? Math.Clamp(MathF.Min(8 - _doors, _doors) / 1.2f, 0, 1) : 0;
        Renderer.Vehicle = _train!.Build(_route, _front, open, _doorSide);

        var head = _route.At(_front);
        var back = _route.At(_front - TrainModel.Length);
        var f = Vector3.Normalize(head - _route.At(_front - 8));
        var side = Vector3.Cross(f, Vector3.Up);
        var camera = (TrainCamera)Camera;
        var center = (head + back) / 2;
        // pravé tlačítko = volná kamera kolem vlaku, kolečko = vzdálenost
        var mouse = Mouse.GetState();
        if (mouse.RightButton == ButtonState.Pressed)
        {
            _view = 3;
            if (_driveMouse.RightButton == ButtonState.Pressed)
            {
                _orbitYaw -= (mouse.X - _driveMouse.X) * 0.006f;
                _orbitPitch = Math.Clamp(_orbitPitch + (mouse.Y - _driveMouse.Y) * 0.005f, 0.02f, 1.45f);
            }
        }
        _orbitDistance = Math.Clamp(_orbitDistance - (mouse.ScrollWheelValue - _driveMouse.ScrollWheelValue) * 0.02f, 6, 150);
        _driveMouse = mouse;
        var orbit = f * MathF.Cos(_orbitYaw) * MathF.Cos(_orbitPitch) + side * MathF.Sin(_orbitYaw) * MathF.Cos(_orbitPitch)
                    + Vector3.Up * MathF.Sin(_orbitPitch);

        (camera.Eye, camera.Look) = _view switch
        {
            0 => (center - f * 38 + Vector3.Up * 11 + side * 9, center + f * 8 + Vector3.Up * 2),
            1 => (head + f * 0.6f + Vector3.Up * 3f, _route.At(_front + 25) + Vector3.Up * 2.2f),
            3 => (center + Vector3.Up * 2 + orbit * _orbitDistance, center + Vector3.Up * 2),
            _ => (center + side * 28 + Vector3.Up * 6, center + Vector3.Up * 2)
        };
    }

    // strana, na které má stanice u vlaku nástupiště (0 = neznámá, otevřou se obě)
    private int PlatformSide(string name)
    {
        var center = _route!.At(_front - TrainModel.Length / 2);
        var right = Vector3.Cross(Vector3.Normalize(_route.At(_front) - _route.At(_front - 8)), Vector3.Up);
        float best = 8;
        int side = 0;
        foreach (var platform in Map.Stations.Where(s => s.Name == name).SelectMany(s => s.Platforms))
        {
            if (TrackPath.FromSegment(platform.Track) is not TrackPath path) continue;
            for (float s = 0; s <= path.Length; s += 1)
            {
                var (at, dir) = path.At(s);
                var spot = at + Vector3.Cross(dir, Vector3.Up) * (platform.Side * 2.5f);
                float distance = Vector3.Distance(spot, center);
                if (distance < best) { best = distance; side = Vector3.Dot(spot - center, right) < 0 ? -1 : 1; }
            }
        }
        return side;
    }

    private void DrawDriveHud()
    {
        var stops = Map.Scenarios[_scenario].Stops;
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.AlwaysAutoResize |
                                       ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings;
        void Big(string text, NVec4 color, float scale)
        {
            ImGui.SetWindowFontScale(scale);
            ImGui.TextColored(color, text);
            ImGui.SetWindowFontScale(1);
        }

        // jízdní řád vlevo nahoře
        ImGui.SetNextWindowPos(new NVec2(16, 16));
        ImGui.SetNextWindowBgAlpha(0.82f);
        ImGui.Begin("##timetable", flags);
        Big(Map.Scenarios[_scenario].Name, UiTheme.Accent, 1.3f);
        Big(Clock(_clock), new NVec4(1, 1, 1, 1), 1.8f);
        ImGui.Separator();
        for (int i = 0; i < stops.Count; i++)
        {
            var color = i < _next ? UiTheme.Muted : i == _next ? UiTheme.Accent : new NVec4(0.9f, 0.92f, 0.96f, 1);
            ImGui.TextColored(color, $"{(i == _next ? ">" : " ")} {stops[i].Arrival}  {stops[i].Departure}   {stops[i].Station}  {stops[i].Track}");
        }
        ImGui.End();

        // přístroje dole uprostřed
        ImGui.SetNextWindowPos(new NVec2(ScreenWidth / 2f, ScreenHeight - 16), ImGuiCond.Always, new NVec2(0.5f, 1));
        ImGui.SetNextWindowBgAlpha(0.85f);
        ImGui.Begin("##desk", flags);
        float limit = _route!.Speeds[_route.IndexAt(_front)];
        Big($"{_speed * 3.6f:0} km/h", _speed * 3.6f > limit + 5 ? new NVec4(1, 0.3f, 0.25f, 1) : UiTheme.Green, 2.6f);
        ImGui.SameLine(0, 30);
        ImGui.BeginGroup();
        ImGui.Text($"Limit {limit:0} km/h");
        ImGui.Text(_lever > 0 ? $"Výkon {_lever}/4" : _lever < 0 ? $"Brzda {-_lever}/4" : "Výběh");
        ImGui.Text(_served && _next < stops.Count - 1
            ? (_doors > 0 ? "Nástup cestujících..." : _clock >= Seconds(stops[_next].Departure) ? "ODJEZD!" : "Čekej na čas odjezdu")
            : $"{stops[_next].Station}: {MathF.Max(0, _route.Stops[_next] - _front):0} m");
        ImGui.EndGroup();
        ImGui.ProgressBar((_lever + 4) / 8f, new NVec2(360, 8), "");
        ImGui.TextColored(UiTheme.Blue, _message);
        ImGui.TextDisabled("W/S páka | Space brzda | E dveře | C kamera | pravé tl. + kolečko volná kamera | Esc konec");
        ImGui.TextDisabled("Model: Kartoffelphantom, CC BY 3.0, upraveno");
        ImGui.End();

        if (!_finished) return;
        ImGui.SetNextWindowPos(new NVec2(ScreenWidth / 2f, ScreenHeight / 2f), ImGuiCond.Always, new NVec2(0.5f, 0.5f));
        ImGui.Begin("##result", flags);
        int stars = _score > 850 ? 3 : _score > 600 ? 2 : _score > 300 ? 1 : 0;
        Big("Jízda dokončena", UiTheme.Accent, 2f);
        Big($"Hvězdy: {stars} / 3", UiTheme.Green, 1.6f);
        ImGui.Text($"Body: {MathF.Max(0, _score):0}    Překročená rychlost: {_over:0} s");
        if (ImGui.Button("Jet znovu", new NVec2(140, 36))) { StopDrive(); StartDrive(); }
        ImGui.SameLine();
        if (_route != null && ImGui.Button("Zpět do editoru", new NVec2(160, 36))) StopDrive();
        ImGui.End();
    }
}
