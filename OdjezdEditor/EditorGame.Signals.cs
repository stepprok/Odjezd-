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
    private SignalLamps _signalLamps = SignalLamps.Four;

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
            ImGui.SeparatorText("Výška");
            if (ImGui.RadioButton("Stožárový", _signalType == SignalType.Stozarovy)) _signalType = SignalType.Stozarovy;
            if (ImGui.RadioButton("Nízký", _signalType == SignalType.Nizky)) _signalType = SignalType.Nizky;
            if (ImGui.RadioButton("Trpasličí", _signalType == SignalType.Trpaslici)) _signalType = SignalType.Trpaslici;

            ImGui.SeparatorText("Počet světel");
            if (ImGui.RadioButton("2 lampy (Z+Č)", _signalLamps == SignalLamps.Two)) _signalLamps = SignalLamps.Two;
            if (ImGui.RadioButton("3 lampy (Z+Č+B)", _signalLamps == SignalLamps.Three)) _signalLamps = SignalLamps.Three;
            if (ImGui.RadioButton("4 lampy (Ž+Z+Č+B)", _signalLamps == SignalLamps.Four)) _signalLamps = SignalLamps.Four;

            ImGui.TextDisabled("Klikni kousek vedle koleje.");
        }
        ImGui.End();
    }
}
