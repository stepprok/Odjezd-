using System.Diagnostics;
using System.Text.Json;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Core;
using RailwayShared.Data;
using RailwayShared.Rendering;

namespace OdjezdEditor;

public partial class EditorGame : RailwayGame
{
    private enum Tool { Select, AddPoint, Build }

    private readonly History _history = new();
    private ImGuiRenderer _ui = null!;
    private MouseState _previousMouse;
    private Tool _tool = Tool.Select;
    private int _selected = -1;
    private string _saved = "";
    private bool _dirty;
    private bool _unnamed;
    private MeshBuilder? _mapMesh;
    private string _status = "Připraveno";

    public EditorGame() : base("Odjezd! Editor") { }

    protected override bool DefaultShortcuts => false;
    protected override bool CameraKeyboardEnabled => !ImGui.GetIO().WantTextInput;
    protected override bool CameraMouseEnabled => !ImGui.GetIO().WantCaptureMouse;

    protected override void Initialize()
    {
        Graphics.PreferredBackBufferWidth = Math.Max(Settings.WindowWidth, 1280);
        Graphics.PreferredBackBufferHeight = Math.Max(Settings.WindowHeight, 720);
        Graphics.ApplyChanges();
        base.Initialize();
    }

    protected override void LoadContent()
    {
        _ui = new ImGuiRenderer(this);
        base.LoadContent();
        _saved = Snapshot();
    }

    protected override MeshBuilder BuildScene()
    {
        // trať a stromy se přepočítají jen po změně mapy, ne při každém pohybu náhledu
        _mapMesh ??= base.BuildScene();
        var scene = new MeshBuilder().Append(_mapMesh).Append(BuildPreview());
        AddSelection(scene);
        if (_selected < 0 || _selected >= Map.Points.Count) return scene;

        var p = Map.Points[_selected];
        scene.AddBox(new Vector3(p.X, p.Y + 1f, p.Z), Vector3.Right, Vector3.Up, Vector3.Forward,
                     0.5f, 1.5f, 0.5f, Color.Yellow, Surface.Glow);
        return scene;
    }

    protected override void HandleInput()
    {
        var mouse = Mouse.GetState();
        bool clicked = mouse.LeftButton == ButtonState.Pressed && _previousMouse.LeftButton == ButtonState.Released;
        _previousMouse = mouse;

        var io = ImGui.GetIO();
        if (ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId)) return;

        if (clicked && _tool != Tool.Build && !io.WantCaptureMouse && SceneArea.Contains(mouse.Position))
        {
            if (_tool == Tool.AddPoint) AddPointAt(mouse.Position);
            else SelectAt(mouse.Position);
        }

        if (io.WantTextInput) return;
        HandleBuild(mouse, clicked);

        bool ctrl = CurrentKeys.IsKeyDown(Keys.LeftControl) || CurrentKeys.IsKeyDown(Keys.RightControl);
        bool shift = CurrentKeys.IsKeyDown(Keys.LeftShift) || CurrentKeys.IsKeyDown(Keys.RightShift);

        if (ctrl && WasPressed(Keys.N)) Guard(NewProject);
        if (ctrl && WasPressed(Keys.O)) Guard(() => _popup = "Open project");
        if (ctrl && WasPressed(Keys.S)) { if (shift) OpenSaveAs(); else Save(); }
        if (ctrl && WasPressed(Keys.Z)) Undo();
        if (ctrl && WasPressed(Keys.Y)) Redo();
        if (WasPressed(Keys.Delete)) DeleteSelected();
        if (WasPressed(Keys.F5)) PlayRoute();
    }

    // ---------- úpravy mapy ----------

    private string Snapshot() => JsonSerializer.Serialize(Map);

    private void Changed()
    {
        _dirty = Snapshot() != _saved;
        _mapMesh = null;
        RebuildScene();
        Window.Title = $"Odjezd! Editor - {Map.Name}{(_dirty ? " *" : "")}";
    }

    private void Restore(string state)
    {
        CancelBuild();
        Map = JsonSerializer.Deserialize<TrackMap>(state)!;
        _selected = Math.Min(_selected, Map.Points.Count - 1);
        Changed();
    }

    private void Undo() { if (_history.CanUndo) Restore(_history.Undo(Snapshot())); }

    private void Redo() { if (_history.CanRedo) Restore(_history.Redo(Snapshot())); }

    private void AddPoint(TrackPoint point)
    {
        _history.Push(Snapshot());
        Map.Points.Add(point);
        _selected = Map.Points.Count - 1;
        Changed();
    }

    private void AppendPoint()
    {
        var last = Map.Points.Count > 0 ? Map.Points[^1] : new TrackPoint(0, 0, 0);
        AddPoint(last with { Z = last.Z - 10 });
    }

    private void DeleteSelected()
    {
        if (HasSegment) { DeleteSegment(); return; }
        if (_selected < 0 || _selected >= Map.Points.Count) return;
        _history.Push(Snapshot());
        Map.Points.RemoveAt(_selected);
        _selected = -1;
        Changed();
    }

    private void AddPointAt(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        var near = view.Unproject(new Vector3(screen.X, screen.Y, 0), projection, Camera.View, Matrix.Identity);
        var far = view.Unproject(new Vector3(screen.X, screen.Y, 1), projection, Camera.View, Matrix.Identity);
        var direction = far - near;
        if (MathF.Abs(direction.Y) < 0.0001f) return;

        float t = -near.Y / direction.Y;
        if (t < 0) return;

        var hit = near + direction * t;
        AddPoint(new TrackPoint(hit.X, 0, hit.Z));
    }

    private void SelectAt(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        float best = 20f;
        _selected = -1;

        for (int i = 0; i < Map.Points.Count; i++)
        {
            var p = Map.Points[i];
            var s = view.Project(new Vector3(p.X, p.Y, p.Z), projection, Camera.View, Matrix.Identity);
            float distance = Vector2.Distance(new Vector2(s.X, s.Y), screen.ToVector2());
            if (s.Z is >= 0 and <= 1 && distance < best)
            {
                best = distance;
                _selected = i;
            }
        }

        RebuildScene();
    }

    // ---------- projekt ----------

    private void ResetState()
    {
        CancelBuild();
        _history.Clear();
        _selected = -1;
        _saved = Snapshot();
        Changed();
    }

    private void NewProject()
    {
        Map = new TrackMap();
        _unnamed = true;
        ResetState();
        _status = "Nový projekt";
    }

    private void Open(string path)
    {
        var previous = MapPath;
        MapPath = path;
        if (!LoadMap())
        {
            MapPath = previous;
            _status = "Soubor se nepodařilo otevřít";
            return;
        }
        _unnamed = false;
        ResetState();
        _status = $"Otevřeno: {Path.GetFileName(path)}";
    }

    private bool Save()
    {
        if (_unnamed)
        {
            OpenSaveAs();
            return false;
        }
        return SaveTo(MapPath);
    }

    private bool SaveTo(string path)
    {
        try
        {
            JsonStore.Save(path, Map);
            MapPath = path;
            _unnamed = false;
            _saved = Snapshot();
            Changed();
            _status = $"Uloženo: {Path.GetFileName(path)}";
            return true;
        }
        catch (Exception ex)
        {
            _status = $"Chyba ukládání: {ex.Message}";
            return false;
        }
    }

    private void PlayRoute()
    {
        if (!Save()) return;

        var dll = ProjectPaths.Resolve("RailwaySimulator/bin/Debug/net9.0/RailwaySimulator.dll");
        if (!File.Exists(dll))
        {
            _status = "Simulátor není sestavený, spusť dotnet build";
            return;
        }

        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add(MapPath);
        try
        {
            Process.Start(start);
            _status = "Simulátor spuštěn";
        }
        catch (Exception ex)
        {
            _status = $"Simulátor nejde spustit: {ex.Message}";
        }
    }
}