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

    private const float LampStep = 0.3f, LampRadius = 0.095f, HeadWidth = 0.5f, HeadDepth = 0.24f;
    private static readonly Color Black = new(18, 18, 20), Steel = new(165, 168, 170),
                                  Red = new(205, 32, 32), Concrete = new(175, 172, 164);

    // barvy světel shora dolů podle počtu lamp
    private static Color[] Lamps(int count) => count switch
    {
        2 => new[] { Color.Lime, Color.Yellow },
        3 => new[] { Color.Yellow, Color.Lime, Color.Red },
        4 => new[] { Color.Yellow, Color.Lime, Color.Red, Color.White },
        _ => new[] { Color.Yellow, Color.Lime, Color.Red, Color.White, Color.Yellow }
    };

    // které světlo svítí: předvěst ukazuje žlutou místo červené
    private static int Lit(int count, bool occupied) =>
        count == 2 ? (occupied ? 1 : 0) : (occupied ? 2 : 1);

    private static float MastHeight(SignalType type) =>
        type switch { SignalType.Stozarovy => 4f, SignalType.Nizky => 2f, _ => 0.3f };

    private static (Vector3 Foot, Vector3 Right, Vector3 Forward) Frame(Signal s)
    {
        var f = new Vector3(s.DirX, 0, s.DirZ);
        var r = Vector3.Cross(f, Vector3.Up);
        return (TrackPath.ToVector(s.Position) + r * 2.6f, r, f);
    }

    // kulatá čočka; extra = o kolik je předsazená před čelem skříně
    private static void Lens(MeshBuilder mesh, Signal s, int index, Color color, Surface surface, float extra)
    {
        var (foot, _, f) = Frame(s);
        int count = Lamps(s.Lamps).Length;
        float y = MastHeight(s.Type) + 0.1f + (count - index - 0.5f) * LampStep;
        var center = foot + Vector3.Up * y - f * (HeadDepth / 2 + extra);
        Shapes.Tube(mesh, center, center - f * 0.015f, LampRadius, color, surface);
    }

    // svítící světlo za jízdy (překryje to ze statické scény)
    public static void AddLive(MeshBuilder dim, MeshBuilder glow, Signal s, bool occupied)
    {
        var lamps = Lamps(s.Lamps);
        int lit = Lit(lamps.Length, occupied);
        for (int i = 0; i < lamps.Length; i++)
            Lens(i == lit ? glow : dim, s, i, i == lit ? lamps[i] : lamps[i] * 0.12f,
                 i == lit ? Surface.Glow : Surface.Metal, 0.02f);
    }

    private static void AddSignal(MeshBuilder mesh, Signal s, bool occupied)
    {
        var (foot, r, f) = Frame(s);
        Vector3 Up(float y) => foot + Vector3.Up * y;
        void Box(float y, float w, float h, float l, Color c, Surface m, float toViewer = 0, float side = 0) =>
            mesh.AddBox(Up(y) - f * toViewer + r * side, r, Vector3.Up, f, w, h, l, c, m);

        float mast = MastHeight(s.Type);
        var lamps = Lamps(s.Lamps);
        float head = lamps.Length * LampStep + 0.2f;

        // betonový základ a patka stožáru
        Box(0.05f, 0.65f, 0.1f, 0.65f, Concrete, Surface.Plaster);
        Box(0.18f, 0.42f, 0.18f, 0.42f, Steel, Surface.Metal);

        if (s.Type == SignalType.Trpaslici) Box(mast / 2 + 0.15f, 0.2f, mast, 0.2f, Steel, Surface.Metal);
        else
        {
            // spodek šedý, nad ním červené a bílé pruhy, pod skříní zase šedý krček
            float from = mast * 0.25f, to = mast - 0.3f, band = (to - from) / (mast > 3 ? 5 : 3);
            Shapes.Tube(mesh, Up(0.25f), Up(from), 0.095f, Steel, Surface.Metal);
            for (int i = 0; from + i * band < to - 0.01f; i++)
                Shapes.Tube(mesh, Up(from + i * band), Up(from + (i + 1) * band), 0.085f,
                            i % 2 == 0 ? Red : Color.White, Surface.Plaster);
            Shapes.Tube(mesh, Up(to), Up(mast + 0.1f), 0.075f, Steel, Surface.Metal);
            Box(mast - 0.04f, 0.3f, 0.09f, 0.2f, Red, Surface.Plaster);
        }

        // černá skříň se zkosenými konci
        Box(mast + 0.1f + head / 2 - 0.1f, HeadWidth, head - 0.16f, HeadDepth, Black, Surface.Metal);
        foreach (float y in new[] { mast + 0.04f, mast + head - 0.04f })
            Box(y, HeadWidth - 0.12f, 0.08f, HeadDepth, Black, Surface.Metal);

        int lit = Lit(lamps.Length, occupied);
        for (int i = 0; i < lamps.Length; i++)
        {
            float y = mast + 0.1f + (lamps.Length - i - 0.5f) * LampStep;
            Lens(mesh, s, i, i == lit ? lamps[i] : lamps[i] * 0.12f, i == lit ? Surface.Glow : Surface.Metal, 0);
            // stříška nad čočkou
            Box(y + LampRadius + 0.02f, 0.24f, 0.025f, 0.14f, Black, Surface.Metal, HeadDepth / 2 + 0.07f);
            foreach (float side in new[] { -0.115f, 0.115f })
                Box(y + LampRadius - 0.025f, 0.02f, 0.085f, 0.09f, Black, Surface.Metal, HeadDepth / 2 + 0.045f, side);
        }
    }
}
