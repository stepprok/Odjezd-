using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class SignalMesh
{
    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        var occupied = SignalLogic.Occupied(map);
        for (int i = 0; i < map.Signals.Count; i++) AddSignal(mesh, map.Signals[i], occupied[i]);

        foreach (var train in map.Trains)
        {
            var f = new Vector3(train.DirX, 0, train.DirZ);
            var r = Vector3.Cross(f, Vector3.Up);
            var at = TrackPath.ToVector(train.Position);
            mesh.AddBox(at + Vector3.Up * 2f, r, Vector3.Up, f, 2.8f, 2.6f, 10, new Color(200, 30, 30), Surface.Plaster);
            mesh.AddBox(at + Vector3.Up * 0.55f, r, Vector3.Up, f, 2f, 0.5f, 8, new Color(40, 40, 45), Surface.Metal);
        }
    }

    private static void AddSignal(MeshBuilder mesh, Signal s, bool occupied)
    {
        var f = new Vector3(s.DirX, 0, s.DirZ);
        var r = Vector3.Cross(f, Vector3.Up);
        var foot = TrackPath.ToVector(s.Position) + r * 2.6f;
        void Box(float y, float w, float h, float l, Color c, Surface m, float back = 0) =>
            mesh.AddBox(foot + Vector3.Up * y - f * back, r, Vector3.Up, f, w, h, l, c, m);

        float mast = s.Type switch { SignalType.Stozarovy => 4f, SignalType.Nizky => 2f, _ => 0.3f };
        // pruhovaný stožár
        for (int i = 0; i * 0.5f < mast; i++)
            Box(i * 0.5f + 0.25f, 0.16f, 0.5f, 0.16f, i % 2 == 0 ? Color.White : new Color(200, 30, 30), Surface.Plaster);
        Box(0.1f, 0.5f, 0.2f, 0.5f, Color.Gray, Surface.Metal);
        Box(mast + 0.9f, 0.55f, 1.8f, 0.25f, new Color(20, 20, 22), Surface.Metal);

        // shora: žlutá, zelená, červená, bílá, žlutá
        Color[] lamps = { Color.Yellow, Color.Lime, Color.Red, Color.White, Color.Yellow };
        int lit = occupied ? 2 : 1;
        for (int i = 0; i < lamps.Length; i++)
            Box(mast + 1.55f - i * 0.32f, 0.22f, 0.22f, 0.06f,
                i == lit ? lamps[i] : lamps[i] * 0.15f, i == lit ? Surface.Glow : Surface.Metal, 0.15f);
    }
}
