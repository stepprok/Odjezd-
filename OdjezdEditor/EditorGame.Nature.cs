using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Geometry;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _natureMode;    // 0 po jednom, 1 štětec, 2 guma, 3 řeka
    private int _plantType = 3;
    private bool _forest, _painting;
    private float _brush = 6, _density = 8, _riverWidth = 5;
    private readonly List<Vector3> _paint = new();
    private readonly Random _random = new();

    private void HandleNature(MouseState mouse, bool clicked)
    {
        bool down = _tool == Tool.Nature && mouse.LeftButton == ButtonState.Pressed;
        bool inside = !ImGui.GetIO().WantCaptureMouse && SceneArea.Contains(mouse.Position);

        if (clicked && down && inside) { _painting = true; _paint.Clear(); }
        if (!_painting) return;

        if (down && inside && GroundPoint(mouse.Position, 0) is Vector3 g)
        {
            float gap = _natureMode == 3 ? 3 : _natureMode == 0 ? float.MaxValue : _brush * 0.7f;
            if (_paint.Count == 0 || Vector3.Distance(_paint[^1], g) > gap) { _paint.Add(g); RebuildScene(); }
        }
        if (!down) FinishPaint();
    }

    private void FinishPaint()
    {
        _painting = false;
        if (_paint.Count == 0) return;
        _history.Push(Snapshot());

        if (_natureMode == 3)
        {
            if (_paint.Count > 1) Map.Rivers.Add(new River(_paint.Select(TrackOps.ToPoint).ToList(), _riverWidth));
        }
        else if (_natureMode == 2)
        {
            bool Hit(float x, float z) => _paint.Any(c => Vector2.Distance(new(c.X, c.Z), new(x, z)) < _brush);
            Map.Plants.RemoveAll(p => Hit(p.X, p.Z));
            Map.Rivers.RemoveAll(r => r.Points.Any(p => Hit(p.X, p.Z)));
        }
        else if (_natureMode == 0) AddPlantAt(_paint[0].X, _paint[0].Z, false);
        else
        {
            int count = Math.Max(1, (int)(_density * MathF.PI * _brush * _brush / 100));
            foreach (var center in _paint)
                for (int i = 0; i < count && Map.Plants.Count < 4000; i++)
                {
                    float angle = (float)_random.NextDouble() * MathHelper.TwoPi;
                    float d = MathF.Sqrt((float)_random.NextDouble()) * _brush;
                    AddPlantAt(center.X + MathF.Cos(angle) * d, center.Z + MathF.Sin(angle) * d, true);
                }
        }
        _paint.Clear();
        Changed();
    }

    private void AddPlantAt(float x, float z, bool brush)
    {
        var type = (PlantType)_plantType;
        if (_forest) type = _random.Next(3) == 0 ? PlantType.Listnac : PlantType.Jehlican;

        if (brush)
        {
            // štětec nesází do kolejí ani rostliny na sebe
            foreach (var segment in Map.Segments)
                if (TrackPath.FromSegment(segment) is TrackPath path)
                    for (float s = 0; s <= path.Length; s += 2)
                    {
                        var at = path.At(s).Position;
                        if (Vector2.Distance(new(at.X, at.Z), new(x, z)) < 3.5f) return;
                    }
            float space = type is PlantType.Travicka or PlantType.Kvetiny ? 0.5f : 1.5f;
            if (Map.Plants.Any(p => Vector2.Distance(new(p.X, p.Z), new(x, z)) < space)) return;
        }
        Map.Plants.Add(new Plant(type, x, z, 0.75f + (float)_random.NextDouble() * 0.5f, _random.Next(100000)));
    }

    private void DrawNature()
    {
        if (_tool != Tool.Nature) return;
        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.Begin("Příroda", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        ImGui.RadioButton("Po jednom", ref _natureMode, 0);
        ImGui.RadioButton("Štětec", ref _natureMode, 1);
        ImGui.RadioButton("Guma", ref _natureMode, 2);
        ImGui.RadioButton("Řeka (táhni myší)", ref _natureMode, 3);
        ImGui.PushItemWidth(150);
        if (_natureMode is 1 or 2) ImGui.SliderFloat("Velikost", ref _brush, 1, 20, "%.0f m");
        if (_natureMode == 1) ImGui.SliderFloat("Hustota", ref _density, 1, 50, "%.0f / 100 m2");
        if (_natureMode == 3) ImGui.SliderFloat("Šířka řeky", ref _riverWidth, 2, 20, "%.0f m");
        if (_natureMode < 2)
        {
            string[] names = { "Travička", "Kytičky", "Keř", "Listnatý strom", "Jehličnan", "Kámen", "Skála", "Vodopád" };
            for (int i = 0; i < names.Length; i++)
                if (ImGui.RadioButton(names[i], !_forest && _plantType == i)) { _plantType = i; _forest = false; }
            if (ImGui.RadioButton("Les (mix stromů)", _forest)) _forest = true;
        }
        ImGui.PopItemWidth();
        bool trees = Map.RandomTrees;
        if (ImGui.Checkbox("Automatické stromy", ref trees))
        {
            _history.Push(Snapshot());
            Map.RandomTrees = trees;
            Changed();
        }
        ImGui.End();
    }

    private void AddNatureMarkers(MeshBuilder mesh)
    {
        foreach (var p in _paint)
            mesh.AddBox(p + Vector3.Up * 0.5f, Vector3.Right, Vector3.Up, Vector3.Forward,
                        0.6f, 0.6f, 0.6f, _natureMode == 2 ? Color.Red : Color.DeepSkyBlue, Surface.Glow);
    }
}
