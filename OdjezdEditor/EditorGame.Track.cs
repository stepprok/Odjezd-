using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace OdjezdEditor;

public partial class EditorGame
{
    private const float MaxGrade = 0.04f; // 40 ‰

    private enum BuildMode { Track, Switch }
    private enum CantMode { Auto, Manual, Off }

    private bool _traffic;                 // otevřená záložka Doprava
    private BuildMode _mode = BuildMode.Track;
    private CantMode _cantMode = CantMode.Auto;
    private int _manualCant = 60;
    private int _tracks = 1;
    private float _spacing = 4.5f;
    private int _side = 1;                 // další koleje vpravo (1) / vlevo (-1)
    private int _buildSpeed = 80;
    private float _switchRadius = 190;
    private int _segment = -1;             // vybraný úsek
    private bool _labels = true;

    private Vector3? _start;       // začátek stavěného úseku
    private Vector3? _startDir;    // směr, na který se navazuje
    private int _host = -1;        // úsek, ze kterého odbočuje výhybka
    private float _height;
    private Point _lastMouse;
    private readonly List<TrackPath> _plan = new();
    private string _planError = "";
    private int _planSide = 1;

    private bool HasSegment => _segment >= 0 && _segment < Map.Segments.Count;

    private void CancelBuild()
    {
        _start = null;
        _startDir = null;
        _host = -1;
        _segment = -1;
        _plan.Clear();
        _planError = "";
        _height = 0;
    }

    private float CantFor(TrackPath path, int speed) => path.Radius is null ? 0 : _cantMode switch
    {
        CantMode.Auto => TrackOps.AutoCant(speed, path.Radius),
        CantMode.Manual => _manualCant,
        _ => 0
    };

    private int SwitchSpeed => _switchRadius < 250 ? 40 : _switchRadius < 400 ? 50 : 60;

    private MeshBuilder BuildPreview()
    {
        var mesh = new MeshBuilder();
        foreach (var path in _plan)
        {
            bool bad = path.MaxGrade > MaxGrade;
            var style = TrackOps.ToSegment(path, _buildSpeed, TrackKind.Main, _mode == BuildMode.Switch ? 0 : CantFor(path, _buildSpeed));
            TestScene.AddPath(mesh, path, style, bad ? Color.Red : Color.DeepSkyBlue);
        }
        return mesh;
    }

    private void AddSelection(MeshBuilder mesh)
    {
        if (!HasSegment) return;
        var segment = Map.Segments[_segment];
        if (TrackPath.FromSegment(segment) is TrackPath path)
            TestScene.AddPath(mesh, path, segment, Color.Gold);
    }

    // ---------- ovládání myší ----------

    private void HandleBuild(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Build)
        {
            SetSnapMark(null);
            if (_start != null) { CancelBuild(); RebuildScene(); }
            return;
        }

        if (WasPressed(Keys.Q))
        {
            bool dirty = _start != null || _segment >= 0;
            if (_tool == Tool.Build && _start == null) _tool = Tool.Select;
            if (dirty) { CancelBuild(); RebuildScene(); }
            return;
        }

        bool heightChanged = false;
        if (!_traffic && WasPressed(Keys.R)) { _height = MathF.Min(_height + 0.5f, 40); heightChanged = true; }
        if (!_traffic && WasPressed(Keys.F)) { _height = MathF.Max(_height - 0.5f, 0); heightChanged = true; }

        if (ImGui.GetIO().WantCaptureMouse || !SceneArea.Contains(mouse.Position)) return;

        if (_traffic)
        {
            if (!clicked) return;
            _segment = PickTrack(mouse.Position) is var (index, _) ? index : -1;
            _selected = -1;
            RebuildScene();
            return;
        }

        if (_mode == BuildMode.Track) BuildTrack(mouse, clicked, heightChanged);
        else BuildSwitch(mouse, clicked);
    }

    private void BuildTrack(MouseState mouse, bool clicked, bool heightChanged)
    {
        // přichycení na konec existující koleje
        var snap = FindEnd(mouse.Position);
        SetSnapMark(snap?.Item1);

        if (_start == null)
        {
            if (!clicked) return;
            if (snap is var (position, direction))
            {
                _start = position;
                _startDir = direction;
                _height = position.Y;
            }
            else if (GroundPoint(mouse.Position, 0) is Vector3 ground)
            {
                _start = ground + Vector3.Up * _height;
            }
            _segment = -1;
            _status = "Klikni na konec úseku. R/F = výš/níž, Q = konec";
            return;
        }

        if (mouse.Position != _lastMouse || heightChanged || clicked)
        {
            _lastMouse = mouse.Position;
            Vector3? target = snap is var (end, _) && Vector3.Distance(end, _start.Value) > 5
                ? end
                : GroundPoint(mouse.Position, _height);

            _plan.Clear();
            float minRadius = TrackPath.MinRadius + (_tracks - 1) * _spacing;
            var main = new List<TrackPath>();
            if (snap is var (e, outward) && Vector3.Distance(e, _start.Value) > 5)
                main = Connect(_start.Value, _startDir, e, outward, minRadius);
            else if (target is Vector3 point && TrackPath.Create(_start.Value, _startDir, point, minRadius) is TrackPath single)
                main.Add(single);

            for (int t = 0; t < _tracks; t++)
                foreach (var part in main)
                    if (TrackOps.Parallel(part, t * _spacing * _side) is TrackPath track)
                        _plan.Add(track);
            RebuildScene();
        }

        if (!clicked || _plan.Count == 0) return;
        if (_plan.Any(p => p.MaxGrade > MaxGrade))
        {
            _status = "Moc strmé, udělej delší úsek nebo menší výšku";
            return;
        }

        _history.Push(Snapshot());
        foreach (var path in _plan)
            Map.Segments.Add(TrackOps.ToSegment(path, _buildSpeed, TrackKind.Main, CantFor(path, _buildSpeed))
                             with { Style = _style, Wires = _wires });

        // hlavní kolej je prvních 1 nebo 2 dílů plánu
        var endPart = _plan[Math.Max(0, _plan.Count / _tracks - 1)];
        var (last, lastDirection) = endPart.At(endPart.Length);
        bool connected = snap is var (snapped, _) && Vector3.Distance(snapped, last) < 0.5f;
        _status = connected ? "Koleje spojeny" : "Úsek postaven";
        _start = connected ? null : last;
        _startDir = connected ? null : lastDirection;
        _height = last.Y;
        _plan.Clear();
        Changed();
    }

    private void BuildSwitch(MouseState mouse, bool clicked)
    {
        if (_start == null)
        {
            if (!clicked) return;
            var hit = PickTrack(mouse.Position);
            if (hit == null)
            {
                _status = "Klikni na existující kolej";
                return;
            }
            var (index, s) = hit.Value;
            var (position, direction) = TrackPath.FromSegment(Map.Segments[index])!.At(s);
            _host = index;
            _start = position;
            _startDir = direction;
            _height = position.Y;
            _status = "Klikni vedle (odbočka) nebo na sousední kolej (spojka). Q = zrušit";
            return;
        }

        if (mouse.Position != _lastMouse || clicked)
        {
            _lastMouse = mouse.Position;
            PlanSwitch(mouse.Position);
            RebuildScene();
        }

        if (!clicked) return;
        if (_plan.Count == 0)
        {
            if (_planError != "") _status = _planError;
            return;
        }

        _history.Push(Snapshot());
        foreach (var path in _plan)
            Map.Segments.Add(TrackOps.ToSegment(path, SwitchSpeed, TrackKind.Main, 0)
                             with { Style = _style, Wires = _wires });

        var (first, firstDirection) = _plan[0].At(0);
        Map.Switches.Add(new TrackSwitch(TrackOps.ToPoint(first), firstDirection.X, firstDirection.Z, _planSide));
        if (_plan.Count == 2) // spojka má výhybku na obou koncích
        {
            var (end, endDirection) = _plan[1].At(_plan[1].Length);
            Map.Switches.Add(new TrackSwitch(TrackOps.ToPoint(end), -endDirection.X, -endDirection.Z, _planSide));
        }
        _status = _plan.Count == 2 ? "Kolejová spojka postavena" : "Výhybka postavena";
        CancelBuild();
        Changed();
    }

    private void PlanSwitch(Point screen)
    {
        _plan.Clear();
        _planError = "";
        var start = _start!.Value;
        var tangent = _startDir!.Value;
        float radius = _switchRadius;

        var pick = PickTrack(screen);
        if (pick is var (index, s) && index != _host)
        {
            // spojka: dva protisměrné oblouky na sousední kolej
            var other = TrackPath.FromSegment(Map.Segments[index])!;
            var clickedPoint = other.At(s).Position;
            var across = Vector3.Cross(tangent, Vector3.Up);
            float offset = Vector3.Dot(clickedPoint - start, across);
            float along = Vector3.Dot(clickedPoint - start, tangent);
            if (MathF.Abs(offset) is > 1.5f and < 30f)
            {
                var forward = along < 0 ? -tangent : tangent;
                var right = Vector3.Cross(forward, Vector3.Up);
                float d = Vector3.Dot(clickedPoint - start, right);
                float length = MathF.Sqrt(4 * radius * MathF.Abs(d) - d * d);
                var end = start + forward * length + right * d;

                bool fits = false;
                for (float x = 0; x <= other.Length; x += 0.5f)
                {
                    var (p, direction) = other.At(x);
                    if (Vector3.Distance(p, end) < 1f && MathF.Abs(Vector3.Dot(direction, forward)) > 0.995f)
                    {
                        fits = true;
                        end = p;
                        break;
                    }
                }

                var middle = (start + end) / 2;
                if (fits && TrackPath.Create(start, forward, middle, 1f) is TrackPath one)
                {
                    var (joint, jointDirection) = one.At(one.Length);
                    if (TrackPath.Create(joint, jointDirection, end, 1f) is TrackPath two)
                    {
                        _plan.Add(one);
                        _plan.Add(two);
                        _planSide = MathF.Sign(d);
                        return;
                    }
                }
                _planError = $"Spojka potřebuje {length:0} m rovnoběžné koleje ve stejné výšce";
                return;
            }
        }

        if (GroundPoint(screen, start.Y) is not Vector3 target) return;
        var ahead = Vector3.Dot(target - start, tangent) < 0 ? -tangent : tangent;
        var sideways = Vector3.Cross(ahead, Vector3.Up);
        int side = Vector3.Dot(target - start, sideways) < 0 ? -1 : 1;
        float arc = MathHelper.Clamp(Vector3.Dot(target - start, ahead), 12, radius * 0.6f);
        float angle = arc / radius;
        var finish = start + ahead * (radius * MathF.Sin(angle)) + sideways * (side * radius * (1 - MathF.Cos(angle)));
        if (TrackPath.Create(start, ahead, finish, 1f) is TrackPath branch)
        {
            _plan.Add(branch);
            _planSide = side;
        }
    }

    // Nejbližší místo na koleji do 18 pixelů od myši.
    private (int, float)? PickTrack(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        (int, float)? best = null;
        float bestDistance = 18;

        for (int i = 0; i < Map.Segments.Count; i++)
        {
            if (TrackPath.FromSegment(Map.Segments[i]) is not TrackPath path) continue;
            for (float s = 0; s <= path.Length; s += 0.5f)
            {
                var p = view.Project(path.At(s).Position, projection, Camera.View, Matrix.Identity);
                float distance = Vector2.Distance(new Vector2(p.X, p.Y), screen.ToVector2());
                if (p.Z is >= 0 and <= 1 && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = (i, s);
                }
            }
        }
        return best;
    }

    // Nejbližší konec koleje do 20 pixelů od myši; směr míří ven z koleje.
    private (Vector3, Vector3)? FindEnd(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        (Vector3, Vector3)? best = null;
        float bestDistance = 35;

        foreach (var segment in Map.Segments)
        {
            if (TrackPath.FromSegment(segment) is not TrackPath path) continue;
            var a = path.At(0);
            var b = path.At(path.Length);

            foreach (var (position, direction) in new[] { (a.Position, -a.Direction), (b.Position, b.Direction) })
            {
                var s = view.Project(position, projection, Camera.View, Matrix.Identity);
                float distance = Vector2.Distance(new Vector2(s.X, s.Y), screen.ToVector2());
                if (s.Z is >= 0 and <= 1 && distance < bestDistance)
                {
                    bestDistance = distance;
                    best = (position, direction);
                }
            }
        }

        return best;
    }

    // Kde paprsek z myši protne vodorovnou rovinu v dané výšce.
    private Vector3? GroundPoint(Point screen, float height)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        var near = view.Unproject(new Vector3(screen.X, screen.Y, 0), projection, Camera.View, Matrix.Identity);
        var far = view.Unproject(new Vector3(screen.X, screen.Y, 1), projection, Camera.View, Matrix.Identity);
        var direction = far - near;
        if (MathF.Abs(direction.Y) < 0.0001f) return null;

        float t = (height - near.Y) / direction.Y;
        return t < 0 ? null : near + direction * t;
    }

    private void DeleteSegment()
    {
        _history.Push(Snapshot());
        Map.Segments.RemoveAt(_segment);
        CancelBuild();
        TrackOps.PruneSwitches(Map);
        Changed();
    }

    // ---------- panel Koleje ----------

    private void DrawBuildPanel()
    {
        if (_tool != Tool.Build) return;

        var area = SceneArea;
        ImGui.SetNextWindowPos(new NVec2(area.X + 14, area.Y + 14), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new NVec2(340, 100), new NVec2(340, MathF.Max(100, area.Height - 28)));
        ImGui.SetNextWindowBgAlpha(0.90f);
        ImGui.Begin("Koleje", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                              ImGuiWindowFlags.NoSavedSettings);

        // stav před úpravou, aby šla vrátit přes Undo
        if (!ImGui.IsAnyItemActive()) _before = Snapshot();

        if (ImGui.BeginTabBar("##tracktabs"))
        {
            if (ImGui.BeginTabItem("Stavba"))
            {
                SwitchTab(false);
                DrawBuildTab();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Doprava"))
            {
                SwitchTab(true);
                DrawTrafficTab();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        ImGui.End();
    }

    private void SwitchTab(bool traffic)
    {
        if (_traffic == traffic) return;
        _traffic = traffic;
        CancelBuild();
        RebuildScene();
    }

    private void DrawBuildTab()
    {
        if (ImGui.RadioButton("Kolej", _mode == BuildMode.Track) && _mode != BuildMode.Track)
        {
            _mode = BuildMode.Track;
            CancelBuild();
            RebuildScene();
        }
        ImGui.SameLine();
        if (ImGui.RadioButton("Výhybka / spojka", _mode == BuildMode.Switch) && _mode != BuildMode.Switch)
        {
            _mode = BuildMode.Switch;
            CancelBuild();
            RebuildScene();
        }
        ImGui.Separator();
        ImGui.PushItemWidth(170);
        DrawStylePicker(_style, _wires, (s, w) => { _style = s; _wires = w; });

        if (_mode == BuildMode.Switch)
        {
            if (ImGui.RadioButton("R 190", _switchRadius == 190)) _switchRadius = 190;
            ImGui.SameLine();
            if (ImGui.RadioButton("R 300", _switchRadius == 300)) _switchRadius = 300;
            ImGui.SameLine();
            if (ImGui.RadioButton("R 500", _switchRadius == 500)) _switchRadius = 500;
            ImGui.TextDisabled($"Rychlost do odbočky {SwitchSpeed} km/h");
            ImGui.TextDisabled("1. klik na kolej\n2. klik vedle = odbočka\n2. klik na sousední kolej = spojka");
        }
        else
        {
            ImGui.SliderInt("Počet kolejí", ref _tracks, 1, 6);
            if (_tracks > 1)
            {
                ImGui.SliderFloat("Osová vzdálenost", ref _spacing, 4f, 8f, "%.1f m");
                if (ImGui.RadioButton("Přidávat vpravo", _side == 1)) _side = 1;
                ImGui.SameLine();
                if (ImGui.RadioButton("vlevo", _side == -1)) _side = -1;
            }
            ImGui.SliderInt("Rychlost", ref _buildSpeed, 10, 200, "%d km/h");

            ImGui.SeparatorText("Kopec");
            ImGui.SliderFloat("Výška konce", ref _height, 0, 40, "%.1f m (R/F)");
            float slope = Map.TerrainSlope;
            if (ImGui.SliderFloat("Strmost svahu", ref slope, 0.25f, 1f, "%.2f"))
            {
                Map.TerrainSlope = slope;
                Changed();
            }
            if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);

            ImGui.SeparatorText("Náklon v zatáčce");
            if (ImGui.RadioButton("Automaticky", _cantMode == CantMode.Auto)) _cantMode = CantMode.Auto;
            ImGui.SameLine();
            if (ImGui.RadioButton("Ručně", _cantMode == CantMode.Manual)) _cantMode = CantMode.Manual;
            ImGui.SameLine();
            if (ImGui.RadioButton("Bez", _cantMode == CantMode.Off)) _cantMode = CantMode.Off;
            if (_cantMode == CantMode.Manual) ImGui.SliderInt("Převýšení", ref _manualCant, 0, 150, "%d mm");

            if (_plan.Count > 0)
            {
                var path = _plan[0];
                ImGui.Separator();
                ImGui.TextColored(UiTheme.Accent, $"Délka {path.Length:0} m, sklon {path.MaxGrade * 1000:0} ‰");
                if (path.Radius is float r)
                    ImGui.Text($"Poloměr {MathF.Abs(r):0} m, náklon {CantFor(path, _buildSpeed):0} mm");
                float cant = CantFor(path, _buildSpeed);
                if (_buildSpeed > TrackOps.MaxSpeed(path.Radius, cant))
                    ImGui.TextColored(UiTheme.Accent, $"Pozor, oblouk snese jen {TrackOps.MaxSpeed(path.Radius, cant)} km/h");
            }
        }

        ImGui.PopItemWidth();
        ImGui.Separator();
        ImGui.BeginDisabled(Map.Segments.Count == 0);
        if (ImGui.Button("Smazat poslední úsek"))
        {
            _history.Push(Snapshot());
            CancelBuild();
            Map.Segments.RemoveAt(Map.Segments.Count - 1);
            TrackOps.PruneSwitches(Map);
            Changed();
        }
        ImGui.EndDisabled();
    }

    private void DrawTrafficTab()
    {
        ImGui.Checkbox("Popisky kolejí", ref _labels);
        if (!HasSegment)
        {
            ImGui.TextDisabled("Klikni na kolej ve 3D okně.");
            return;
        }

        var segment = Map.Segments[_segment];
        var path = TrackPath.FromSegment(segment);
        if (path == null) return;

        ImGui.Separator();
        ImGui.TextColored(UiTheme.Accent, $"Úsek {_segment + 1}, {path.Length:0} m");
        ImGui.PushItemWidth(170);

        // Rychlost
        int speed = segment.Speed;
        if (ImGui.SliderInt("Rychlost", ref speed, 10, 200, "%d km/h")) Replace(segment with { Speed = speed });
        if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);

        segment = Map.Segments[_segment];
        if (path.Radius is float radius)
        {
            ImGui.Text($"Poloměr {MathF.Abs(radius):0} m, max {TrackOps.MaxSpeed(radius, segment.Cant)} km/h");
            int cant = (int)segment.Cant;
            if (ImGui.SliderInt("Náklon", ref cant, 0, 150, "%d mm")) Replace(segment with { Cant = cant });
            if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);
        }

        if (ImGui.Button("Rychlost na celou navazující kolej")) SpreadSpeed();

        // Typ koleje
        ImGui.SeparatorText("Typ koleje");
        segment = Map.Segments[_segment];
        if (ImGui.RadioButton("Traťová", segment.Kind == TrackKind.Main))
            SetKind(segment with { Kind = TrackKind.Main, Platform = 0, BufferStop = false });
        ImGui.SameLine();
        if (ImGui.RadioButton("Nádražní", segment.Kind == TrackKind.Station))
            SetKind(segment with { Kind = TrackKind.Station, BufferStop = false });
        ImGui.SameLine();
        if (ImGui.RadioButton("Vlečka / odstavná", segment.Kind == TrackKind.Siding))
            SetKind(segment with { Kind = TrackKind.Siding, Platform = 0, Speed = Math.Min(segment.Speed, 40) });

        segment = Map.Segments[_segment];
        if (segment.Kind == TrackKind.Station)
        {
            string station = segment.Station ?? "";
            if (ImGui.InputText("Stanice", ref station, 60)) Replace(segment with { Station = station });
            if (ImGui.IsItemDeactivatedAfterEdit()) _history.Push(_before);

            segment = Map.Segments[_segment];
            int number = segment.Number;
            if (ImGui.InputInt("Číslo koleje", ref number))
                SetKind(segment with { Number = Math.Clamp(number, 1, 99) });

            segment = Map.Segments[_segment];
            ImGui.Text("Nástupiště");
            if (ImGui.RadioButton("vlevo", segment.Platform == -1)) SetKind(segment with { Platform = -1 });
            ImGui.SameLine();
            if (ImGui.RadioButton("žádné", segment.Platform == 0)) SetKind(segment with { Platform = 0 });
            ImGui.SameLine();
            if (ImGui.RadioButton("vpravo", segment.Platform == 1)) SetKind(segment with { Platform = 1 });
        }
        else if (segment.Kind == TrackKind.Siding)
        {
            bool stop = segment.BufferStop;
            if (ImGui.Checkbox("Zarážedlo na konci", ref stop)) SetKind(segment with { BufferStop = stop });
        }

        ImGui.PopItemWidth();
        ImGui.Separator();
        if (ImGui.Button("Smazat úsek (Del)")) DeleteSegment();
    }

    private void Replace(TrackSegment segment)
    {
        Map.Segments[_segment] = segment;
        Changed();
    }

    // jednorázová volba: rovnou uloží krok pro Undo
    private void SetKind(TrackSegment segment)
    {
        if (segment == Map.Segments[_segment]) return;
        _history.Push(Snapshot());
        Replace(segment);
    }

    private void SpreadSpeed()
    {
        _history.Push(Snapshot());
        int speed = Map.Segments[_segment].Speed;
        var queue = new Queue<int>();
        var seen = new HashSet<int> { _segment };
        queue.Enqueue(_segment);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            for (int i = 0; i < Map.Segments.Count; i++)
                if (!seen.Contains(i) && TrackOps.Touches(Map.Segments[current], Map.Segments[i]))
                {
                    seen.Add(i);
                    queue.Enqueue(i);
                }
        }
        foreach (int i in seen) Map.Segments[i] = Map.Segments[i] with { Speed = speed };
        _status = $"Rychlost {speed} km/h nastavena na {seen.Count} úsecích";
        Changed();
    }

    // Štítky nad kolejemi: rychlost, stanice, vlečka.
    private void DrawTrackLabels()
    {
        if (_tool != Tool.Build || !_traffic || !_labels) return;

        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        var draw = ImGui.GetBackgroundDrawList();

        foreach (var segment in Map.Segments)
        {
            if (TrackPath.FromSegment(segment) is not TrackPath path) continue;
            var p = view.Project(path.At(path.Length / 2).Position + Vector3.Up * 1.5f,
                                 projection, Camera.View, Matrix.Identity);
            if (p.Z is < 0 or > 1 || !SceneArea.Contains((int)p.X, (int)p.Y)) continue;

            var (text, color) = segment.Kind switch
            {
                TrackKind.Station => ($"{segment.Station} kolej {segment.Number} | {segment.Speed} km/h", UiTheme.Blue),
                TrackKind.Siding => ($"vlečka | {segment.Speed} km/h", new NVec4(0.85f, 0.6f, 0.45f, 1)),
                _ => ($"{segment.Speed} km/h", UiTheme.Green)
            };
            var size = ImGui.CalcTextSize(text);
            var at = new NVec2(p.X - size.X / 2, p.Y - size.Y / 2);
            draw.AddRectFilled(at - new NVec2(7, 4), at + size + new NVec2(7, 4),
                               ImGui.GetColorU32(new NVec4(0.04f, 0.05f, 0.08f, 0.82f)), 8);
            draw.AddText(at, ImGui.GetColorU32(color), text);
        }
    }
}
