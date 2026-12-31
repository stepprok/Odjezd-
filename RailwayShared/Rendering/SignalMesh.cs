using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class SignalMesh
{
    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        var occupied = SignalLogic.Occupied(map);
        for (int i = 0; i < map.Signals.Count; i++)
            AddSignal(mesh, map.Signals[i], occupied[i]);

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

        void Box(float y, float w, float h, float l, Color c, Surface m, float back = 0, float side = 0) =>
            mesh.AddBox(foot + Vector3.Up * y - f * back + r * side, r, Vector3.Up, f, w, h, l, c, m);

        // výška stožáru
        float mast = s.Type switch
        {
            SignalType.Stozarovy => 4.2f,
            SignalType.Nizky => 2.1f,
            _ => 0.35f
        };

        // základna
        Box(0.08f, 0.55f, 0.16f, 0.55f, new Color(55, 55, 58), Surface.Metal);

        // pruhovaný stožár (červená / bílá) – u trpaslíka jen krátký
        if (s.Type != SignalType.Trpaslici)
        {
            int stripes = (int)(mast / 0.45f);
            for (int i = 0; i < stripes; i++)
            {
                bool white = i % 2 == 0;
                Box(i * 0.45f + 0.225f, 0.14f, 0.45f, 0.14f,
                    white ? Color.White : new Color(190, 25, 25), Surface.Plaster);
            }
            // horní čepička stožáru
            Box(mast + 0.05f, 0.18f, 0.12f, 0.18f, new Color(40, 40, 42), Surface.Metal);
        }
        else
        {
            Box(0.2f, 0.22f, 0.35f, 0.22f, new Color(45, 45, 48), Surface.Metal);
        }

        // skříň návěstidla
        int lamps = (int)(s.Lamps == 0 ? SignalLamps.Four : s.Lamps);
        float headH = 0.28f + lamps * 0.34f;
        float headY = mast + headH * 0.5f + 0.15f;

        // tělo skříně (černé)
        Box(headY, 0.48f, headH, 0.28f, new Color(18, 18, 20), Surface.Metal);

        // stříška / clona nahoře
        Box(mast + headH + 0.28f, 0.56f, 0.08f, 0.38f, new Color(25, 25, 28), Surface.Metal, 0.05f);

        // boční stínidla (malé „křídla“)
        Box(headY, 0.06f, headH * 0.85f, 0.22f, new Color(22, 22, 24), Surface.Metal, 0.02f, 0.28f);
        Box(headY, 0.06f, headH * 0.85f, 0.22f, new Color(22, 22, 24), Surface.Metal, 0.02f, -0.28f);

        // pořadí světel shora dolů podle počtu lamp (české uspořádání)
        // 4: žlutá, zelená, červená, bílá
        // 3: zelená, červená, bílá  (nebo žlutá/zelená/červená)
        // 2: zelená, červená
        Color[] order = lamps switch
        {
            2 => new[] { Color.Lime, Color.Red },
            3 => new[] { Color.Lime, Color.Red, Color.White },
            _ => new[] { Color.Yellow, Color.Lime, Color.Red, Color.White }
        };

        // která lampa svítí
        int lit = occupied ? Array.IndexOf(order, Color.Red) : Array.IndexOf(order, Color.Lime);
        if (lit < 0) lit = occupied ? 1 : 0;

        for (int i = 0; i < order.Length; i++)
        {
            float ly = mast + headH - 0.22f - i * 0.34f;
            // čočka / lampa
            Box(ly, 0.26f, 0.26f, 0.08f,
                i == lit ? order[i] : order[i] * 0.12f,
                i == lit ? Surface.Glow : Surface.Metal, 0.18f);
            // jemný rámeček kolem lampy
            Box(ly, 0.30f, 0.30f, 0.04f, new Color(12, 12, 14), Surface.Metal, 0.14f);
        }
    }
}
