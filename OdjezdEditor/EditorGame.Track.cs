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
    private const float MaxGrade = 0.04f; // 40 ‰

    private Vector3? _start;       // začátek stavěného úseku
    private Vector3? _startDir;    // směr, na který se navazuje
    private TrackPath? _previewPath;
    private Vector3 _lastTarget;
    private float _height;
    private int _tracks = 1;

    private void CancelBuild()
    {
        _start = null;
        _startDir = null;
        _previewPath = null;
        _height = 0;
    }

    private MeshBuilder BuildPreview()
    {
        var mesh = new MeshBuilder();
        if (_previewPath == null) return mesh;
        var color = _previewPath.MaxGrade > MaxGrade ? Color.Red : Color.DeepSkyBlue;
        TestScene.AddPath(mesh, _previewPath, _tracks, color);
        return mesh;
    }

    private void HandleBuild(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Build || WasPressed(Keys.Q))
        {
            if (_start != null) { CancelBuild(); RebuildScene(); }
            if (_tool == Tool.Build) _tool = Tool.Select;
            return;
        }

        bool heightChanged = false;
        if (WasPressed(Keys.R)) { _height = MathF.Min(_height + 0.5f, 40); heightChanged = true; }
        if (WasPressed(Keys.F)) { _height = MathF.Max(_height - 0.5f, 0); heightChanged = true; }

        if (ImGui.GetIO().WantCaptureMouse || !SceneArea.Contains(mouse.Position)) return;

        // přichycení na konec existující koleje
        var snap = FindEnd(mouse.Position);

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
            _status = "Klikni na konec úseku. R/F = výš/níž, Q = konec";
            return;
        }

        Vector3? target = snap is var (end, _) && Vector3.Distance(end, _start.Value) > 5
            ? end
            : GroundPoint(mouse.Position, _height);
        if (target is not Vector3 point) return;

        if (point != _lastTarget || heightChanged || clicked)
        {
            _lastTarget = point;
            _previewPath = TrackPath.Create(_start.Value, _startDir, point);
            RebuildScene();
        }

        if (!clicked || _previewPath == null) return;
        if (_previewPath.MaxGrade > MaxGrade)
        {
            _status = "Moc strmé, udělej delší úsek nebo menší výšku";
            return;
        }

        var path = _previewPath;
        var (last, lastDir) = path.At(path.Length);
        var (first, firstDir) = path.At(0);

        _history.Push(Snapshot());
        Map.Segments.Add(new TrackSegment(ToPoint(first), firstDir.X, firstDir.Z, ToPoint(last), _tracks));

        _start = last;
        _startDir = lastDir;
        _height = last.Y;
        _previewPath = null;
        _status = $"Postaveno {path.Length:0} m";
        Changed();
    }

    private static TrackPoint ToPoint(Vector3 v) => new(v.X, v.Y, v.Z);

    // Nejbližší konec koleje do 20 pixelů od myši; směr míří ven z koleje.
    private (Vector3, Vector3)? FindEnd(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        (Vector3, Vector3)? best = null;
        float bestDistance = 20;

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

    private void DrawBuildPanel()
    {
        if (_tool != Tool.Build) return;

        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.86f);
        ImGui.Begin("Stavba trati", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove |
                                    ImGuiWindowFlags.NoSavedSettings);
        if (ImGui.RadioButton("1 kolej", _tracks == 1)) _tracks = 1;
        ImGui.SameLine();
        if (ImGui.RadioButton("2 koleje", _tracks == 2)) _tracks = 2;

        ImGui.TextColored(UiTheme.Accent, "Nový úsek");
        ImGui.Text($"Výška konce: {_height:0.0} m (R/F)");
        if (_previewPath != null)
            ImGui.Text($"Délka {_previewPath.Length:0} m, sklon {_previewPath.MaxGrade * 1000:0} ‰" +
                       (_previewPath.Radius is float r ? $", poloměr {MathF.Abs(r):0} m" : ""));

        ImGui.BeginDisabled(Map.Segments.Count == 0);
        if (ImGui.Button("Smazat poslední úsek"))
        {
            _history.Push(Snapshot());
            CancelBuild();
            Map.Segments.RemoveAt(Map.Segments.Count - 1);
            Changed();
        }
        ImGui.EndDisabled();
        ImGui.End();
    }
}