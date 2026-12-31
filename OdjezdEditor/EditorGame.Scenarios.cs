using ImGuiNET;
using RailwayShared.Data;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _scenario = -1;
    private string _scenarioError = "";

    private void CreateScenario()
    {
        _history.Push(Snapshot());
        var scenario = new Scenario { Name = $"Os {8801 + Map.Scenarios.Count * 2}" };
        int minute = 10 * 60;
        float previous = float.NaN;
        foreach (var station in Map.Stations.Where(s => s.Tracks.Count > 0).OrderBy(s => Center(s).X))
        {
            var main = station.Tracks.FirstOrDefault(t => t.Start.Z == 40 && t.End.Z == 40) ?? station.Tracks[0];
            float x = Center(station).X;
            if (!float.IsNaN(previous)) minute += Math.Max(2, (int)MathF.Ceiling((x - previous) / 800) + 1);
            previous = x;
            scenario.Stops.Add(new ScenarioStop
            {
                Station = station.Name, Track = main.Name,
                Arrival = $"{minute / 60:00}:{minute % 60:00}",
                Departure = $"{(minute + 1) / 60:00}:{(minute + 1) % 60:00}"
            });
            minute++;
        }
        Map.Scenarios.Add(scenario);
        _scenario = Map.Scenarios.Count - 1;
        Changed();
    }

    private void Field(string label, string value, Action<string> set, float width)
    {
        ImGui.SetNextItemWidth(width);
        bool edited = ImGui.InputText(label, ref value, 40);
        if (ImGui.IsItemActivated()) _history.Push(Snapshot());
        if (edited) set(value);
        if (ImGui.IsItemDeactivatedAfterEdit()) Changed();
    }

    private void DrawScenarios()
    {
        if (_tool != Tool.Scenarios) return;
        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new NVec2(520, 100), new NVec2(520, MathF.Max(100, SceneArea.Height - 28)));
        ImGui.Begin("Scénáře", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        for (int i = 0; i < Map.Scenarios.Count; i++)
            if (ImGui.Selectable($"{Map.Scenarios[i].Name}##s{i}", _scenario == i)) _scenario = i;
        if (ImGui.Button("+ Nový ze všech stanic")) CreateScenario();

        if (_scenario >= 0 && _scenario < Map.Scenarios.Count)
        {
            var scenario = Map.Scenarios[_scenario];
            ImGui.SeparatorText("Jízdní řád (příjezd, odjezd)");
            Field("Název", scenario.Name, v => scenario.Name = v, 200);

            for (int i = 0; i < scenario.Stops.Count; i++)
            {
                var stop = scenario.Stops[i];
                ImGui.PushID(i);
                ImGui.SetNextItemWidth(180);
                if (ImGui.BeginCombo("##station", stop.Station))
                {
                    foreach (var s in Map.Stations)
                        if (ImGui.Selectable(s.Name)) { _history.Push(Snapshot()); stop.Station = s.Name; stop.Track = s.Tracks.FirstOrDefault()?.Name ?? ""; Changed(); }
                    ImGui.EndCombo();
                }
                ImGui.SameLine();
                ImGui.SetNextItemWidth(70);
                if (ImGui.BeginCombo("##track", stop.Track))
                {
                    foreach (var t in Map.Stations.FirstOrDefault(s => s.Name == stop.Station)?.Tracks ?? new())
                        if (ImGui.Selectable(t.Name)) { _history.Push(Snapshot()); stop.Track = t.Name; Changed(); }
                    ImGui.EndCombo();
                }
                ImGui.SameLine();
                Field("##arr", stop.Arrival, v => stop.Arrival = v, 60);
                ImGui.SameLine();
                Field("##dep", stop.Departure, v => stop.Departure = v, 60);
                ImGui.SameLine();
                bool remove = ImGui.SmallButton("X");
                ImGui.PopID();
                if (remove) { _history.Push(Snapshot()); scenario.Stops.RemoveAt(i); Changed(); break; }
            }

            if (ImGui.Button("+ Zastávka") && Map.Stations.Count > 0)
            {
                _history.Push(Snapshot());
                scenario.Stops.Add(new ScenarioStop { Station = Map.Stations[0].Name, Track = Map.Stations[0].Tracks.FirstOrDefault()?.Name ?? "" });
                Changed();
            }
            ImGui.SameLine();
            if (ImGui.Button("Uložit")) Save();
            ImGui.SameLine();
            if (ImGui.Button("Smazat scénář"))
            {
                _history.Push(Snapshot());
                Map.Scenarios.RemoveAt(_scenario);
                _scenario = -1;
                Changed();
            }
            else if (ImGui.Button("JET!", new NVec2(-1, 40))) StartDriveWithLoading();
            if (_scenarioError != "") ImGui.TextColored(UiTheme.Accent, _scenarioError);
        }
        ImGui.End();
    }
}
