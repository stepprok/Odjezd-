using ImGuiNET;
using RailwayShared.Rendering;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

// Skládání soupravy: jednotku 848 lze zdvojit, za lokomotivu se připojují vagóny.
public partial class EditorGame
{
    private const int MaxCoaches = 6;

    private readonly Dictionary<VehicleKind, TrainModel> _models = new();
    private readonly List<VehicleKind> _coaches = new() { VehicleKind.Bmz, VehicleKind.B, VehicleKind.Ampz };
    private bool _doubleUnit;
    private Consist? _consist;   // souprava, se kterou právě jedeš

    private TrainModel Model(VehicleKind kind)
    {
        if (!_models.TryGetValue(kind, out var model))
            _models[kind] = model = TrainModel.Create(GraphicsDevice, kind);
        return model;
    }

    private Consist MakeConsist()
    {
        var kinds = new List<VehicleKind>();
        if (_pickedTrain == 1) { kinds.Add(VehicleKind.Brejlovec); kinds.AddRange(_coaches); }
        else
        {
            kinds.Add(VehicleKind.Arriva848);
            if (_doubleUnit) kinds.Add(VehicleKind.Arriva848);
        }
        return new Consist(kinds.Select(Model));
    }

    private static string CoachName(VehicleKind kind) => kind switch
    {
        VehicleKind.Ampz => "Ampz (1. třída)",
        VehicleKind.B => "B (2. třída, starší)",
        _ => "Bmz (2. třída, klimatizace)"
    };

    private void DrawConsistEditor()
    {
        if (_pickedTrain == 0)
        {
            if (ImGui.Checkbox("Zdvojit (2 x 848)", ref _doubleUnit)) _previewModel = null;
            return;
        }

        ImGui.Text($"Vagóny ({_coaches.Count}/{MaxCoaches}):");
        for (int i = 0; i < _coaches.Count; i++)
        {
            ImGui.PushID(i);
            if (ImGui.SmallButton("X")) { _coaches.RemoveAt(i); _previewModel = null; ImGui.PopID(); break; }
            ImGui.SameLine();
            ImGui.Text($"{i + 1}. {CoachName(_coaches[i])}");
            ImGui.PopID();
        }
        if (_coaches.Count >= MaxCoaches) return;
        foreach (var kind in new[] { VehicleKind.Ampz, VehicleKind.B, VehicleKind.Bmz })
            if (ImGui.Button($"+ Připojit {CoachName(kind)}", new NVec2(250, 0))) { _coaches.Add(kind); _previewModel = null; }
    }
}
