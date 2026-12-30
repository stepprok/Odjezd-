using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _station = -1;
    private bool _newStop, _pen, _placing;
    private PlatformKind _platformKind = PlatformKind.Nastupiste;
    private readonly List<TrackPoint> _stroke = new();

    private RailStation? Current => _station >= 0 && _station < Map.Stations.Count ? Map.Stations[_station] : null;

    private void HandleStations(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Stations) { _pen = _placing = false; _stroke.Clear(); return; }
        bool inside = !ImGui.GetIO().WantCaptureMouse && SceneArea.Contains(mouse.Position);

        if (_pen)
        {
            if (mouse.LeftButton == ButtonState.Pressed)
            {
                if ((clicked && inside || _stroke.Count > 0) && GroundPoint(mouse.Position, 0) is Vector3 g
                    && (_stroke.Count == 0 || Vector3.Distance(TrackPath.ToVector(_stroke[^1]), g) > 2))
                {
                    _stroke.Add(TrackOps.ToPoint(g));
                    RebuildScene();
                }
            }
            else if (_stroke.Count > 0) FinishArea();
            return;
        }

        if (!_placing || !clicked || !inside || Current is not RailStation station) return;
        var picked = PickTrack(mouse.Position);
        if (picked == null) { _status = "Klikni na kolej"; return; }
        var (index, s) = picked.Value;
        var segment = Map.Segments[index];
        var (at, dir) = TrackPath.FromSegment(segment)!.At(s);
        if (GroundPoint(mouse.Position, at.Y) is not Vector3 hit) return;
        int side = Vector3.Dot(hit - at, Vector3.Cross(dir, Vector3.Up)) < 0 ? -1 : 1;

        _history.Push(Snapshot());
        station.Platforms.RemoveAll(p => p.Track.Start == segment.Start && p.Track.End == segment.End && p.Side == side);
        station.Platforms.Add(new PlatformPiece(segment, side, _platformKind));
        Changed();
    }

    private void FinishArea()
    {
        var area = _stroke.ToList();
        _stroke.Clear();
        _pen = false;

        bool Inside(Vector3 p)
        {
            bool result = false;
            for (int i = 0, j = area.Count - 1; i < area.Count; j = i++)
                if (area[i].Z > p.Z != area[j].Z > p.Z &&
                    p.X < (area[j].X - area[i].X) * (p.Z - area[i].Z) / (area[j].Z - area[i].Z) + area[i].X)
                    result = !result;
            return result;
        }

        var station = new RailStation { Stop = _newStop, Area = area, Name = _newStop ? "Nová zastávka" : "Nové nádraží" };
        var found = new List<int>();
        for (int i = 0; i < Map.Segments.Count; i++)
            if (TrackPath.FromSegment(Map.Segments[i]) is TrackPath path)
                for (float s = 0; s <= path.Length; s += 1)
                    if (Inside(path.At(s).Position)) { found.Add(i); break; }

        if (found.Count == 0) { _status = "V oblasti není žádná kolej"; RebuildScene(); return; }

        _history.Push(Snapshot());
        foreach (int i in found)
        {
            var seg = Map.Segments[i];
            station.Tracks.Add(new StationTrack(seg.Start, seg.End, $"1/{station.Tracks.Count + 1}"));
            Map.Segments[i] = seg with { Kind = TrackKind.Station, Station = station.Name, Platform = 0 };
        }
        Map.Stations.Add(station);
        _station = Map.Stations.Count - 1;
        _status = $"Nalezeno kolejí: {found.Count}";
        Changed();
    }

    private static Vector3 Center(RailStation s) =>
        s.Area.Aggregate(Vector3.Zero, (sum, p) => sum + TrackPath.ToVector(p)) / Math.Max(1, s.Area.Count);

    private void DrawStations()
    {
        if (_tool != Tool.Stations) return;
        var view = SceneArea;
        ImGui.SetNextWindowPos(new NVec2(view.X + 14, view.Y + 14), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new NVec2(320, 100), new NVec2(320, MathF.Max(100, view.Height - 28)));
        ImGui.Begin("Stanice", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        if (ImGui.RadioButton("Nádraží", !_newStop)) _newStop = false;
        ImGui.SameLine();
        if (ImGui.RadioButton("Zastávka", _newStop)) _newStop = true;
        if (ImGui.Button(_pen ? "Kresli: drž levé tlačítko..." : "Označit oblast perem")) { _pen = true; _placing = false; }

        ImGui.SeparatorText("Moje stanice");
        for (int i = 0; i < Map.Stations.Count; i++)
        {
            ImGui.PushID(i);
            if (ImGui.Button("Teleport")) { _station = i; Camera.LookAt(Center(Map.Stations[i])); }
            ImGui.SameLine();
            if (ImGui.Selectable($"{Map.Stations[i].Name} ({(Map.Stations[i].Stop ? "zastávka" : "nádraží")})", _station == i))
                _station = i;
            ImGui.PopID();
        }

        if (Current is RailStation station)
        {
            ImGui.SeparatorText("Upravit");
            string name = station.Name;
            bool edited = ImGui.InputText("Název", ref name, 60);
            if (ImGui.IsItemActivated()) _history.Push(Snapshot());
            if (edited) station.Name = name;
            if (ImGui.IsItemDeactivatedAfterEdit()) Changed();

            for (int i = 0; i < station.Tracks.Count; i++)
            {
                string track = station.Tracks[i].Name;
                edited = ImGui.InputText($"Kolej##{i}", ref track, 10);
                if (ImGui.IsItemActivated()) _history.Push(Snapshot());
                if (edited) station.Tracks[i] = station.Tracks[i] with { Name = track };
                if (ImGui.IsItemDeactivatedAfterEdit()) Changed();
            }

            ImGui.SeparatorText("Nástupiště");
            string[] names = { "Perón (úrovňový)", "Nástupiště", "S červenou střechou", "S ocelovou střechou", "Dřevěné" };
            for (int i = 0; i < names.Length; i++)
                if (ImGui.RadioButton(names[i], (int)_platformKind == i)) _platformKind = (PlatformKind)i;
            ImGui.Checkbox("Stavět (klikni na kraj koleje)", ref _placing);

            if (ImGui.Button("Smazat poslední nástupiště") && station.Platforms.Count > 0)
            {
                _history.Push(Snapshot());
                station.Platforms.RemoveAt(station.Platforms.Count - 1);
                Changed();
            }
            if (ImGui.Button("Smazat stanici"))
            {
                _history.Push(Snapshot());
                Map.Stations.RemoveAt(_station);
                _station = -1;
                Changed();
            }
        }
        ImGui.End();
        DrawStationLabels();
    }

    private void DrawStationLabels()
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        var draw = ImGui.GetBackgroundDrawList();

        void Label(Vector3 at, string text)
        {
            var p = view.Project(at, projection, Camera.View, Matrix.Identity);
            if (p.Z is >= 0 and <= 1 && SceneArea.Contains((int)p.X, (int)p.Y))
                draw.AddText(new NVec2(p.X, p.Y), 0xFFFFFFFF, text);
        }

        foreach (var station in Map.Stations)
        {
            Label(Center(station) + Vector3.Up * 6, station.Name);
            foreach (var t in station.Tracks)
                Label((TrackPath.ToVector(t.Start) + TrackPath.ToVector(t.End)) / 2 + Vector3.Up, t.Name);
        }
    }

    private void AddStationMarkers(MeshBuilder mesh)
    {
        foreach (var p in _stroke)
            mesh.AddBox(TrackPath.ToVector(p) + Vector3.Up, Vector3.Right, Vector3.Up, Vector3.Forward,
                        0.6f, 0.6f, 0.6f, Color.Magenta, Surface.Glow);
    }
}
