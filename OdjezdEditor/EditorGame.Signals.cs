using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Data;
using RailwayShared.Geometry;
using NVec2 = System.Numerics.Vector2;

namespace OdjezdEditor;

public partial class EditorGame
{
    private int _signalMode;   // 0 signál, 1 vlak, 2 mazání
    private SignalType _signalType = SignalType.Stozarovy;
    private int _signalLamps = 5;

    private void HandleSignals(MouseState mouse, bool clicked)
    {
        if (_tool != Tool.Signals || !clicked || ImGui.GetIO().WantCaptureMouse
            || !SceneArea.Contains(mouse.Position)) return;

        var picked = PickTrack(mouse.Position);
        if (picked == null) { _status = "Klikni na kolej"; return; }
        var (index, s) = picked.Value;
        var (at, dir) = TrackPath.FromSegment(Map.Segments[index])!.At(s);
        if (GroundPoint(mouse.Position, at.Y) is not Vector3 hit) return;
        var point = TrackOps.ToPoint(at);

        bool Near(TrackPoint p, float d) => Vector3.Distance(TrackPath.ToVector(p), at) < d;

        _history.Push(Snapshot());
        if (_signalMode == 2)
        {
            Map.Signals.RemoveAll(x => Near(x.Position, 3));
            Map.Trains.RemoveAll(x => Near(x.Position, 5));
        }
        else if (_signalMode == 1) Map.Trains.Add(new TestTrain(point, dir.X, dir.Z));
        else
        {
            // signál stojí na té straně, kam klikneš, a platí pro vlak, který ho má po pravé ruce
            if (Vector3.Dot(hit - at, Vector3.Cross(dir, Vector3.Up)) < 0) dir = -dir;
            Map.Signals.Add(new Signal(point, dir.X, dir.Z, _signalType, _signalLamps));
        }
        Changed();
    }

    private void DrawSignals()
    {
        if (_tool != Tool.Signals) return;
        ImGui.SetNextWindowPos(new NVec2(SceneArea.X + 14, SceneArea.Y + 14), ImGuiCond.Always);
        ImGui.Begin("Signály", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        ImGui.RadioButton("Postavit signál", ref _signalMode, 0);
        ImGui.RadioButton("Postavit testovací vlak", ref _signalMode, 1);
        ImGui.RadioButton("Smazat", ref _signalMode, 2);
        if (_signalMode == 0)
        {
            ImGui.SeparatorText("Typ");
            if (ImGui.RadioButton("Stožárový", _signalType == SignalType.Stozarovy)) _signalType = SignalType.Stozarovy;
            if (ImGui.RadioButton("Nízký", _signalType == SignalType.Nizky)) _signalType = SignalType.Nizky;
            if (ImGui.RadioButton("Trpasličí", _signalType == SignalType.Trpaslici)) _signalType = SignalType.Trpaslici;
            ImGui.SeparatorText("Světla");
            ImGui.RadioButton("2 - předvěst", ref _signalLamps, 2);
            ImGui.RadioButton("3 - žlutá, zelená, červená", ref _signalLamps, 3);
            ImGui.RadioButton("4 - + bílá", ref _signalLamps, 4);
            ImGui.RadioButton("5 - + spodní žlutá", ref _signalLamps, 5);
            ImGui.TextDisabled("Klikni kousek vedle koleje.");
        }
        ImGui.End();
    }
}
