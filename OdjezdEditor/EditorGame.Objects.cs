using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Omsi;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _objectMode;                 // 0 stavět, 1 upravit, 2 mazat
    private string _objectFile = "";
    private string _objectSearch = "";
    private string? _omsiFolder;
    private float _objectAngle, _objectLift, _objectScale = 1;
    private bool _objectRandomAngle;
    private int _objectSelected = -1;
    private bool _objectDragging;
    private Vector3 _objectDragTo;

    // průsečík paprsku myši se zvlněným terénem
    private Vector3? TerrainPoint(Point screen)
    {
        var view = new Viewport(SceneArea);
        var projection = Camera.Projection(view.AspectRatio);
        var near = view.Unproject(new Vector3(screen.X, screen.Y, 0), projection, Camera.View, Matrix.Identity);
        var far = view.Unproject(new Vector3(screen.X, screen.Y, 1), projection, Camera.View, Matrix.Identity);
        var direction = Vector3.Normalize(far - near);

        var previous = near;
        for (float t = 1; t < 1500; t += 1)
        {
            var p = near + direction * t;
            if (p.Y <= TestScene.HeightAt(p.X, p.Z))
            {
                for (int k = 0; k < 10; k++)
                {
                    var middle = (previous + p) / 2;
                    if (middle.Y <= TestScene.HeightAt(middle.X, middle.Z)) p = middle; else previous = middle;
                }
                return p;
            }
            previous = p;
        }
        return null;
    }

    private int ObjectAt(Vector3 point)
    {
        int best = -1;
        float distance = 8;
        for (int i = 0; i < Map.Objects.Count; i++)
        {
            float d = Vector2.Distance(new(Map.Objects[i].X, Map.Objects[i].Z), new(point.X, point.Z));
            if (d < distance) { distance = d; best = i; }
        }
        return best;
    }

    private void HandleObjects(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Objects) { _objectDragging = false; return; }
        bool inside = !ImGui.GetIO().WantCaptureMouse && SceneArea.Contains(mouse.Position);

        if (_objectDragging)
        {
            if (inside && TerrainPoint(mouse.Position) is Vector3 to
                && Vector3.Distance(to, _objectDragTo) > 0.3f) { _objectDragTo = to; RebuildScene(); }
            if (mouse.LeftButton == ButtonState.Pressed) return;

            _objectDragging = false;
            if (_objectSelected < 0 || _objectSelected >= Map.Objects.Count) return;
            var moved = Map.Objects[_objectSelected];
            if (Vector2.Distance(new(moved.X, moved.Z), new(_objectDragTo.X, _objectDragTo.Z)) < 0.5f) return;
            _history.Push(Snapshot());
            Map.Objects[_objectSelected] = moved with { X = _objectDragTo.X, Z = _objectDragTo.Z };
            Changed();
            return;
        }

        if (!clicked || !inside || TerrainPoint(mouse.Position) is not Vector3 g) return;

        if (_objectMode == 0)
        {
            if (_objectFile.Length == 0) { _status = "Nejdřív vyber objekt v seznamu"; return; }
            _history.Push(Snapshot());
            float angle = _objectRandomAngle ? (float)_random.NextDouble() * 360 : _objectAngle;
            Map.Objects.Add(new PlacedObject(_objectFile, g.X, g.Z, _objectLift, angle, _objectScale));
            _objectSelected = Map.Objects.Count - 1;
            Changed();
        }
        else if (_objectMode == 2) DeleteObject(ObjectAt(g));
        else
        {
            _objectSelected = ObjectAt(g);
            if (_objectSelected >= 0)
            {
                var o = Map.Objects[_objectSelected];
                _objectDragging = true;
                _objectDragTo = new Vector3(o.X, TestScene.HeightAt(o.X, o.Z), o.Z);
            }
            RebuildScene();
        }
    }


    private void DeleteObject(int index)
    {
        if (index < 0 || index >= Map.Objects.Count) return;
        _history.Push(Snapshot());
        Map.Objects.RemoveAt(index);
        _objectSelected = -1;
        _objectDragging = false;
        Changed();
    }

    private void AddObjectMarkers(MeshBuilder mesh)
    {
        if (_tool != Tool.Objects) return;
        for (int i = 0; i < Map.Objects.Count; i++)
        {
            var o = Map.Objects[i];
            bool selected = i == _objectSelected;
            var at = selected && _objectDragging ? _objectDragTo : new Vector3(o.X, TestScene.HeightAt(o.X, o.Z), o.Z);
            mesh.AddBox(at + Vector3.Up * (selected ? 1.5f : 0.25f), Vector3.Right, Vector3.Up, Vector3.Forward,
                        0.4f, selected ? 3f : 0.5f, 0.4f, selected ? Color.Yellow : Color.DeepSkyBlue, Surface.Glow);
        }
    }

    private void DrawObjects()
    {
        if (_tool != Tool.Objects) return;
        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new NVec2(380, Math.Min(620, SceneArea.Height - 28)), ImGuiCond.Always);
        ImGui.Begin("Objekty (OMSI 2)", ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);

        _omsiFolder ??= OmsiLibrary.Folder;
        ImGui.Text("Složka s OMSI 2 / objekty");
        ImGui.PushItemWidth(-1);
        ImGui.InputText("##folder", ref _omsiFolder, 512);
        ImGui.PopItemWidth();
        if (ImGui.Button("Načíst složku"))
        {
            try
            {
                OmsiLibrary.SetFolder(_omsiFolder);
                _omsiFolder = OmsiLibrary.Folder;
                Changed();
                _status = $"Nalezeno objektů: {OmsiLibrary.Files.Count}";
            }
            catch (Exception ex) { _status = $"Složka nejde nastavit: {ex.Message}"; }
        }

        ImGui.Separator();
        ImGui.RadioButton("Stavět", ref _objectMode, 0); ImGui.SameLine();
        ImGui.RadioButton("Upravit / přesunout", ref _objectMode, 1); ImGui.SameLine();
        ImGui.RadioButton("Smazat", ref _objectMode, 2);

        if (_objectMode == 0)
        {
            ImGui.PushItemWidth(180);
            ImGui.SliderFloat("Otočení", ref _objectAngle, 0, 360, "%.0f°");
            ImGui.Checkbox("Náhodné otočení", ref _objectRandomAngle);
            ImGui.SliderFloat("Výška nad zemí", ref _objectLift, -5, 15, "%.1f m");
            ImGui.SliderFloat("Měřítko", ref _objectScale, 0.25f, 4, "%.2f");
            ImGui.InputText("Hledat", ref _objectSearch, 100);
            ImGui.PopItemWidth();
            DrawObjectList();
        }
        else if (_objectMode == 1) DrawObjectSettings();
        else ImGui.TextWrapped("Klikni na objekt, který chceš smazat.");

        ImGui.End();
    }

    private void DrawObjectList()
    {
        var files = OmsiLibrary.Files;
        ImGui.BeginChild("##files", new NVec2(0, Math.Max(80, ImGui.GetContentRegionAvail().Y - 90)));
        if (files.Count == 0)
            ImGui.TextWrapped("Žádné .sco soubory. Zadej cestu ke složce OMSI 2, nebo dej objekty do data/scenery.");
        int shown = 0;
        foreach (var file in files)
        {
            if (!file.Contains(_objectSearch, StringComparison.OrdinalIgnoreCase)) continue;
            if (++shown > 400) { ImGui.TextDisabled("… upřesni hledání"); break; }
            if (ImGui.Selectable(file, file == _objectFile)) _objectFile = file;
        }
        ImGui.EndChild();
        if (_objectFile.Length > 0) DrawModelInfo(_objectFile);
    }

    private void DrawModelInfo(string file)
    {
        var model = OmsiLibrary.Load(GraphicsDevice, file);
        ImGui.Separator();
        ImGui.TextWrapped($"{model.Name}  ({model.Parts.Sum(p => p.Vertices.Length) / 3} trojúhelníků)");
        foreach (var warning in model.Warnings.Take(3))
            ImGui.TextColored(UiTheme.Accent, warning);
    }

    private void DrawObjectSettings()
    {
        if (_objectSelected < 0 || _objectSelected >= Map.Objects.Count)
        {
            ImGui.TextWrapped("Klikni na objekt. Tažením myší ho přesuneš, Del ho smaže.");
            return;
        }

        var o = Map.Objects[_objectSelected];
        float angle = o.Rotation, lift = o.Height, scale = o.Scale;
        ImGui.PushItemWidth(180);
        Edit(ImGui.SliderFloat("Otočení", ref angle, 0, 360, "%.0f°"), o with { Rotation = angle });
        Edit(ImGui.SliderFloat("Výška nad zemí", ref lift, -5, 15, "%.1f m"), o with { Height = lift });
        Edit(ImGui.SliderFloat("Měřítko", ref scale, 0.25f, 4, "%.2f"), o with { Scale = scale });
        ImGui.PopItemWidth();
        DrawModelInfo(o.File);

        // změna se ukáže po puštění posuvníku
        void Edit(bool changed, PlacedObject value)
        {
            if (ImGui.IsItemActivated()) _history.Push(Snapshot());
            if (changed) Map.Objects[_objectSelected] = value;
            if (ImGui.IsItemDeactivatedAfterEdit()) Changed();
        }
    }
}
