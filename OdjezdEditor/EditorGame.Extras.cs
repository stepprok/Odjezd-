using ImGuiNET;
using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private TrackStyle _style = TrackStyle.Dark;
    private bool _wires, _removeTile;
    private Vector3? _snapMark;
    private MapTile? _hoverTile;

    private List<TrackPath> Connect(Vector3 a, Vector3? startDir, Vector3 b, Vector3 outward, float minRadius)
    {
        var none = new List<TrackPath>();
        bool Ok(TrackPath? p, Vector3 end) => p != null && Vector3.Distance(p.At(p.Length).Position, end) < 0.3f
                                             && (p.Radius is not float r || MathF.Abs(r) >= minRadius - 0.5f);
        if (startDir is not Vector3 t1)
        {
            var back = TrackPath.Create(b, outward, a, 1f);
            return Ok(back, a) ? new() { back! } : none;
        }
        var t2 = -outward;
        var one = TrackPath.Create(a, t1, b, 1f);
        if (Ok(one, b) && Vector3.Dot(one!.At(one.Length).Direction, t2) > 0.999f) return new() { one };

        var v = new Vector3(b.X - a.X, 0, b.Z - a.Z);
        float vt = Vector3.Dot(v, t1 + t2), k = 2 * (1 - Vector3.Dot(t1, t2));
        float d = k > 0.001f ? (-vt + MathF.Sqrt(vt * vt + k * v.LengthSquared())) / k
                             : v.LengthSquared() / (4 * Vector3.Dot(v, t2));
        if (!float.IsFinite(d) || d <= 0) return none;
        var joint = (a + b + (t1 - t2) * d) / 2;
        var first = TrackPath.Create(a, t1, joint, 1f);
        if (!Ok(first, joint)) return none;
        var second = TrackPath.Create(joint, first!.At(first.Length).Direction, b, 1f);
        return Ok(second, b) ? new() { first, second! } : none;
    }

    private void SetSnapMark(Vector3? mark)
    {
        if (_snapMark == mark) return;
        _snapMark = mark;
        RebuildScene();
    }

    private void DrawStylePicker(TrackStyle style, bool wires, Action<TrackStyle, bool> apply)
    {
        ImGui.SeparatorText("Kolej");
        if (ImGui.RadioButton("Tmavá", style == TrackStyle.Dark)) apply(TrackStyle.Dark, wires);
        ImGui.SameLine();
        if (ImGui.RadioButton("Hnědá", style == TrackStyle.Brown)) apply(TrackStyle.Brown, wires);
        ImGui.SameLine();
        if (ImGui.RadioButton("Betonová", style == TrackStyle.Concrete)) apply(TrackStyle.Concrete, wires);
        bool w = wires;
        if (ImGui.Checkbox("Trolejové dráty", ref w)) apply(style, w);
    }

    private bool CanChangeTile(MapTile t)
    {
        bool exists = Map.AllTiles().Contains(t);
        if (!_removeTile)
            return !exists && Map.AllTiles().Any(o => Math.Abs(o.X - t.X) + Math.Abs(o.Z - t.Z) == 1);
        return exists && t != new MapTile(0, 0) && !Map.Segments.Any(s =>
            Terrain.TileAt(s.Start.X, s.Start.Z) == t || Terrain.TileAt(s.End.X, s.End.Z) == t);
    }

    private void HandleTiles(Point screen, bool clicked)
    {
        MapTile? tile = null;
        if (_tool == Tool.Tiles && !ImGui.GetIO().WantCaptureMouse && SceneArea.Contains(screen)
            && GroundPoint(screen, 0) is Vector3 p)
            tile = Terrain.TileAt(p.X, p.Z);
        if (tile != _hoverTile) { _hoverTile = tile; RebuildScene(); }
        if (!clicked || tile == null || !CanChangeTile(tile)) return;
        _history.Push(Snapshot());
        if (_removeTile) Map.Tiles.Remove(tile);
        else Map.Tiles.Add(tile);
        Changed();
    }

    private void AddMarkers(MeshBuilder mesh)
    {
        if (_tool == Tool.Build && _snapMark is Vector3 m)
            mesh.AddBox(m + Vector3.Up * 0.8f, Vector3.Right, Vector3.Up, Vector3.Forward,
                        0.8f, 0.8f, 0.8f, Color.LimeGreen, Surface.Glow);
        if (_tool != Tool.Tiles || _hoverTile is not MapTile t) return;
        var color = CanChangeTile(t) ? (_removeTile ? Color.Red : Color.LimeGreen) : Color.Gray;
        var c = new Vector3(t.X, 0, t.Z) * Terrain.Size + Vector3.Up * 0.5f;
        float h = Terrain.Size / 2;
        foreach (float s in new[] { -h, h })
        {
            mesh.AddBox(c + Vector3.Right * s, Vector3.Right, Vector3.Up, Vector3.Forward, 1, 1, h * 2, color, Surface.Glow);
            mesh.AddBox(c + Vector3.Forward * s, Vector3.Right, Vector3.Up, Vector3.Forward, h * 2, 1, 1, color, Surface.Glow);
        }
    }

    private void DrawTileBar()
    {
        if (_tool != Tool.Tiles) return;
        var area = SceneArea;
        ImGui.SetNextWindowPos(new NVec2(area.Center.X, area.Y + 14), ImGuiCond.Always, new NVec2(0.5f, 0));
        ImGui.Begin("Tily", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        if (ImGui.RadioButton("Přidat", !_removeTile)) _removeTile = false;
        ImGui.SameLine();
        if (ImGui.RadioButton("Odebrat", _removeTile)) _removeTile = true;
        ImGui.TextDisabled("Klikni vedle mapy (200 x 200 m).");
        ImGui.End();
    }
}
