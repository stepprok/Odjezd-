using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _structureMode;   // 0 budka, 1 budova, 2 cedule, 3 mazání
    private float _structureAngle;
    private string _signText = "Šulibrk";

    private void HandleStructures(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Structures || !clicked || ImGui.GetIO().WantCaptureMouse
            || !SceneArea.Contains(mouse.Position) || GroundPoint(mouse.Position, 0) is not Vector3 g) return;

        _history.Push(Snapshot());
        if (_structureMode == 3)
            Map.Structures.RemoveAll(s => Vector2.Distance(new Vector2(s.X, s.Z), new Vector2(g.X, g.Z)) < 6);
        else
        {
            var (sin, cos) = MathF.SinCos(MathHelper.ToRadians(_structureAngle));
            Map.Structures.Add(new Structure((StructureType)_structureMode, g.X, g.Z, sin, -cos, _signText));
        }
        Changed();
    }

    private void DrawStructures()
    {
        if (_tool != Tool.Structures) return;
        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.Begin("Stavby", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        ImGui.RadioButton("Budka", ref _structureMode, 0);
        ImGui.RadioButton("Nádražní budova", ref _structureMode, 1);
        ImGui.RadioButton("Cedule", ref _structureMode, 2);
        ImGui.RadioButton("Smazat", ref _structureMode, 3);
        ImGui.PushItemWidth(160);
        ImGui.SliderFloat("Otočení", ref _structureAngle, 0, 360, "%.0f°");
        ImGui.InputText("Text", ref _signText, 24);
        ImGui.PopItemWidth();
        ImGui.End();
    }
}
