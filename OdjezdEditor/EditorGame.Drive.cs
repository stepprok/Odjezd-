using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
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
    private float _front, _speed, _clock, _score, _doorOpen, _over, _lever, _force;
    private int _next, _view;
    private bool _served, _finished, _doorsWanted, _lights, _leverLock;
    private Vector3 _cameraOffset;
    private string _message = "";
    private SignalAspect _signalAspect = SignalAspect.Green;
    private float _signalDistance = -1;
    private bool _spad;   // projetí návěsti Stůj
    private float _orbitYaw, _orbitPitch, _orbitDistance;
    private int _doorSide;
    private MouseState _driveMouse;

    private static float Seconds(string time) => TimeSpan.TryParse(time, out var t) ? (float)t.TotalSeconds : 0;
    private static string Clock(float s) => TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss");

    private void StartDrive()
    {
        var scenario = Map.Scenarios[_scenario];
        Consist consist;
        try
        {
            _train = Model(VehicleKind.Arriva848);   // protijedoucí vlaky
            consist = MakeConsist();
        }
        catch (Exception ex) { _status = _scenarioError = "Model vlaku: " + ex.Message; return; }
        var route = Route.Build(Map, scenario, out var error, consist.Length);
        if (route == null) { _status = _scenarioError = error; return; }
        _consist = consist;

        _scenarioError = "";
        _screen = MenuScreen.None;
        _tool = Tool.Select;
        _selected = _segment = -1;
        RebuildScene();
        _route = route;
        _front = route.Stops[0];
        _speed = _over = 0;
        _lever = -0.5f;
        _force = 0;
        _doorsWanted = _lights = _leverLock = false;
        _next = 0;
        _score = 1000;
        _served = true;
        _finished = false;
        _doorOpen = 0;
        _clock = Seconds(scenario.Stops[0].Departure) - 30;
        _message = "Připrav se na odjezd";
        _signalAspect = SignalAspect.Green;
        _signalDistance = -1;
        _spad = false;
        _editorCamera = Camera;
        Camera = new TrainCamera();
        _view = 0;
        _doorSide = 0;
        _orbitYaw = 1.2f; _orbitPitch = 0.25f; _orbitDistance = MathF.Max(35, consist.Length * 0.7f);
        _driveMouse = Mouse.GetState();
        SpawnPassengers();
        StartWorld();
        Renderer.Culling = true;
        StartSounds();
        UpdateDrive(0);
    }

    private void StopDrive()
    {
        _route = null;
        StopSounds();
        Renderer.Vehicle = null;
        Renderer.Contact = null;
        Renderer.Actors = null;
        Renderer.Glowing = null;
        Renderer.HeadlightOn = false;
        Camera = _editorCamera!;
        _tool = Tool.Scenarios;
        if (_fromMenu) _screen = MenuScreen.Scenarios;
        RebuildScene();
        if (_fromMenu) Camera = _menuCamera;
    }

    private void UpdateDrive(float dt)
    {
        if (_route == null) return;
        if (WasPressed(Keys.Escape)) { StopDrive(); return; }
        var stops = Map.Scenarios[_scenario].Stops;

        var keys = Keyboard.GetState();
        if (WasPressed(Keys.C)) _view = (_view + 1) % 4;
        if (WasPressed(Keys.L)) _lights = !_lights;
        if (WasPressed(Keys.E)) ToggleDoors(stops.Count);
        // dveře se otevírají a zavírají 1,5 s
        _doorOpen = Math.Clamp(_doorOpen + (_doorsWanted ? dt : -dt) / 1.5f, 0, 1);
        UpdatePassengers(dt);
        UpdateSounds(dt);

        if (!_finished)
        {
            _clock += dt;
            // držením W/S se páka plynule posouvá, na nule se zarazí
            int push = (keys.IsKeyDown(Keys.W) || keys.IsKeyDown(Keys.Up) ? 1 : 0)
                     - (keys.IsKeyDown(Keys.S) || keys.IsKeyDown(Keys.Down) ? 1 : 0);
            if (push == 0) _leverLock = false;
            else if (!_leverLock)
            {
                float moved = Math.Clamp(_lever + push * 0.9f * dt, -1, 1);
                if (_lever * moved < 0) { moved = 0; _leverLock = true; }
                _lever = moved;
            }
            if (WasPressed(Keys.X)) _lever = 0;
            if (keys.IsKeyDown(Keys.Space)) _lever = -1;

            int i = _route.IndexAt(_front);
            float grade = (_route.At(_front).Y - _route.At(_front - 10).Y) / 10;
            float target = _lever > 0 ? _lever * 0.92f * _consist!.Traction * (1 - _speed / 45) : _lever;
            _force = MathHelper.Lerp(_force, target, 1 - MathF.Exp(-3 * dt));   // náběh motoru a brzd
            float force = _doorOpen > 0 || _doorsWanted ? -1 : _force;
            float drag = _speed > 0 ? 0.01f + _speed * 0.0008f : 0;
            _speed = MathF.Max(0, _speed + (force - drag - 9.81f * grade) * dt);
            _front = MathF.Min(_front + _speed * dt, _route.Length);

            float limit = _route.Speeds[i];
            if (_speed * 3.6f > limit + 5) { _over += dt; _score -= 5 * dt; }

            UpdateSignalState(dt);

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
            }
            else if (to < -15)
            {
                _score -= 150;
                _message = $"Projel jsi {stops[_next].Station}!";
                if (_next == stops.Count - 1) _finished = true; else _next++;
            }
        }

        var vehicle = _consist!.Build(_route, _front, _doorOpen, _doorSide);
        Renderer.Vehicle = vehicle.Concat(OtherVehicles()).ToArray();
        Renderer.Contact = _consist.Contact(_route, _front).Concat(OtherContacts()).ToArray();
        ApplyLights(vehicle);

        var head = _route.At(_front);
        var back = _route.At(_front - _consist.Length);
        float far = MathF.Max(1, _consist.Length / 55);   // delší souprava = kamera dál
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
        _orbitDistance = Math.Clamp(_orbitDistance - (mouse.ScrollWheelValue - _driveMouse.ScrollWheelValue) * 0.02f, 6, 260);
        _driveMouse = mouse;
        var orbit = f * MathF.Cos(_orbitYaw) * MathF.Cos(_orbitPitch) + side * MathF.Sin(_orbitYaw) * MathF.Cos(_orbitPitch)
                    + Vector3.Up * MathF.Sin(_orbitPitch);

        var (eye, look) = _view switch
        {
            0 => (center - f * (38 * far) + Vector3.Up * (11 * far) + side * (9 * far), center + f * 8 + Vector3.Up * 2),
            1 => (head + f * 0.6f + Vector3.Up * 3f, _route.At(_front + 25) + Vector3.Up * 2.2f),
            3 => (center + Vector3.Up * 2 + orbit * _orbitDistance, center + Vector3.Up * 2),
            _ => (center + side * (28 * far) + Vector3.Up * (6 * far), center + Vector3.Up * 2)
        };
        // plynulý přechod mezi vnějšími pohledy
        var offset = eye - center;
        _cameraOffset = dt <= 0 || _view is 1 or 3 ? offset : Vector3.Lerp(_cameraOffset, offset, 1 - MathF.Exp(-5 * dt));
        camera.Eye = _view == 1 ? eye : center + _cameraOffset;
        camera.Look = look;
    }

    private void ToggleDoors(int stopCount)
    {
        var stops = Map.Scenarios[_scenario].Stops;
        if (_doorsWanted)
        {
            if (DoorwayBusy) { _message = "Počkej, ještě nastupují a vystupují"; return; }
            _doorsWanted = false;
            Beep();
            int left = Waiting(_next);
            _message = _served && left > 0 ? $"Na nástupišti zůstalo lidí: {left}" : "Dveře se zavírají";
            return;
        }
        if (_speed > 0.05f) { _message = "Nejdřív zastav"; return; }

        float to = _route!.Stops[_next] - _front;
        if (!_served && MathF.Abs(to) < 15)
        {
            float late = MathF.Max(0, _clock - Seconds(stops[_next].Arrival));
            _score -= MathF.Abs(to) * 2 + MathF.Min(late, 200) * 0.5f;
            _served = true;
            _message = $"Přesnost {MathF.Abs(to):0.0} m, zpoždění {late:0} s";
            if (_next == stopCount - 1) _finished = true;
        }
        else _message = "Dveře otevřené. E = zavřít";
        _doorSide = PlatformAt(stops[_next].Station, _front).Side;
        _doorsWanted = true;
        Beep();
    }

    // strana, na které má stanice u vlaku nástupiště (0 = neznámá, otevřou se obě)
    private (int Side, float Height) PlatformAt(string name, float front) =>
        PlatformNear(name, front - _consist!.Length / 2, 8);

    // nástupiště u místa s na trase (reach = jak daleko od něj smí být)
    private (int Side, float Height) PlatformNear(string name, float s0, float reach)
    {
        var center = _route!.At(s0);
        var right = Vector3.Cross(Vector3.Normalize(_route.At(s0 + 4) - _route.At(s0 - 4)), Vector3.Up);
        float best = reach, height = 0;
        int side = 0;
        foreach (var platform in Map.Stations.Where(s => s.Name == name).SelectMany(s => s.Platforms))
        {
            if (TrackPath.FromSegment(platform.Track) is not TrackPath path) continue;
            for (float s = 0; s <= path.Length; s += 1)
            {
                var (at, dir) = path.At(s);
                var spot = at + Vector3.Cross(dir, Vector3.Up) * (platform.Side * 2.5f);
                float distance = Vector3.Distance(spot, center);
                if (distance >= best) continue;
                best = distance;
                side = Vector3.Dot(spot - center, right) < 0 ? -1 : 1;
                // stejné výšky jako ve StationMesh
                height = platform.Kind switch { PlatformKind.Peron => 0.25f, PlatformKind.Drevene => 0.55f, _ => 0.75f };
            }
        }
        return (side, height);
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
        if (_signalDistance >= 0)
        {
            var (label, col) = _signalAspect switch
            {
                SignalAspect.Red => ("STŮJ", new NVec4(1f, 0.25f, 0.2f, 1)),
                SignalAspect.Yellow => ("VÝSTRAHA", new NVec4(1f, 0.85f, 0.15f, 1)),
                _ => ("VOLNO", UiTheme.Green)
            };
            ImGui.TextColored(col, $"Návěst: {label}  ({_signalDistance:0} m)");
        }
        else ImGui.TextDisabled("Návěst: —");
        ImGui.Text(_lever > 0.005f ? $"Výkon {_lever * 100:0} %" : _lever < -0.005f ? $"Brzda {-_lever * 100:0} %" : "Výběh");
        ImGui.Text(_served && _next < stops.Count - 1
            ? (_doorsWanted ? (DoorwayBusy ? "Nástup cestujících..." : "Hotovo, zavři dveře (E)") : _clock >= Seconds(stops[_next].Departure) ? "ODJEZD!" : "Čekej na čas odjezdu")
            : $"{stops[_next].Station}: {MathF.Max(0, _route.Stops[_next] - _front):0} m");
        ImGui.EndGroup();
        ImGui.TextColored(UiTheme.Green, $"Ve vlaku: {_aboard} cestujících (sedadel {_consist!.Seats})");
        ImGui.ProgressBar((_lever + 1) / 2, new NVec2(360, 8), "");
        float remaining = _route.Stops[_next] - _front;
        if (!_served && remaining > 0 && remaining < _speed * _speed / 1.2f + 40 && _speed > 3)
            ImGui.TextColored(new NVec4(1, 0.75f, 0.2f, 1), "Začni brzdit!");
        ImGui.TextColored(UiTheme.Blue, _message);
        ImGui.TextDisabled("Drž W/S páka | X výběh | Space brzda | E dveře | L světla | H/J houkačka | C kamera | Esc konec");
        ImGui.TextDisabled("Model: Kartoffelphantom, CC BY 3.0, upraveno");
        ImGui.End();

        if (!_finished || (_doorsWanted && (_doorOpen < 1 || DoorwayBusy))) return;
        ImGui.SetNextWindowPos(new NVec2(ScreenWidth / 2f, ScreenHeight / 2f), ImGuiCond.Always, new NVec2(0.5f, 0.5f));
        ImGui.Begin("##result", flags);
        int stars = _score > 850 ? 3 : _score > 600 ? 2 : _score > 300 ? 1 : 0;
        Big("Jízda dokončena", UiTheme.Accent, 2f);
        Big($"Hvězdy: {stars} / 3", UiTheme.Green, 1.6f);
        ImGui.Text($"Body: {MathF.Max(0, _score):0}    Překročená rychlost: {_over:0} s");
        if (_spad) ImGui.TextColored(new NVec4(1, 0.3f, 0.25f, 1), "Projel jsi návěst Stůj!");
        ImGui.Text($"Celkem přepraveno cestujících: {_carried}");
        if (ImGui.Button("Jet znovu", new NVec2(140, 36))) { StopDrive(); StartDriveWithLoading(); }
        ImGui.SameLine();
        if (_route != null && ImGui.Button(_fromMenu ? "Zpět do menu" : "Zpět do editoru", new NVec2(160, 36))) StopDrive();
        ImGui.End();
    }

    private void UpdateSignalState(float dt)
    {
        if (_route == null) return;
        var head = _route.At(_front);
        var behind = _route.At(MathF.Max(0, _front - 8));
        var forward = head - behind;
        forward.Y = 0;
        if (forward.LengthSquared() < 0.01f) forward = Vector3.UnitX;
        else forward = Vector3.Normalize(forward);

        var bodies = _others
            .Select(o => (Head: o.Route.At(o.Front), Tail: o.Route.At(MathF.Max(0, o.Front - TrainModel.UnitLength))))
            .Append((Head: head, Tail: _route.At(MathF.Max(0, _front - _consist!.Length))))
            .ToList();
        var occupied = SignalLogic.OccupiedBy(Map, bodies);

        var next = SignalLogic.NextSignal(Map, head, forward);
        if (next == null)
        {
            _signalDistance = -1;
            _signalAspect = SignalAspect.Green;
            return;
        }

        var (signal, distance, index) = next.Value;
        var aspect = SignalLogic.Aspect(Map, index, occupied);
        if (_signalDistance >= 0 && distance > _signalDistance + 15 && _signalAspect == SignalAspect.Red && _speed > 0.5f)
        {
            if (!_spad)
            {
                _spad = true;
                _score -= 400;
                _message = "PROJETÍ NÁVĚSTI STŮJ!";
                _sounds?.HornShort.Play(0.8f, -0.3f, 0);
            }
        }
        _signalDistance = distance;
        _signalAspect = aspect;

        if (aspect == SignalAspect.Red && distance < 250 && _speed > 2)
            _message = distance < 80 ? "STŮJ – zastav!" : "Červená návěst – brzni!";
        else if (aspect == SignalAspect.Yellow && distance < 400 && _speed > 8)
            _message = "Výstraha – další je Stůj";
    }

}
