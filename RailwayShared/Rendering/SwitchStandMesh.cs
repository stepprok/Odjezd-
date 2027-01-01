using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

// Výměnové návěstidlo se závažím: stojan, páka s koulí a černá lucerna s bílým pruhem.
public static class SwitchStandMesh
{
    private static readonly Color Black = new(24, 24, 26), Iron = new(68, 58, 52),
                                  White = new(232, 230, 222), Rust = new(112, 82, 62);

    public static void Add(MeshBuilder mesh, TrackSwitch sw)
    {
        var f = new Vector3(sw.DirX, 0, sw.DirZ);
        var r = Vector3.Cross(f, Vector3.Up);
        var foot = TrackPath.ToVector(sw.Position) - r * (sw.Side * 2.2f);
        Vector3 P(float side, float up, float ahead) => foot + r * side + Vector3.Up * up + f * ahead;
        void Box(Vector3 at, float w, float h, float l, Color c, Surface s = Surface.Metal) =>
            mesh.AddBox(at, r, Vector3.Up, f, w, h, l, c, s);

        // prodloužený pražec, deska a litinový stojan
        Box(P(sw.Side * 0.35f, 0.06f, 0), 1.3f, 0.12f, 0.26f, new Color(95, 72, 55), Surface.Wood);
        Box(P(0, 0.14f, 0), 0.42f, 0.04f, 0.34f, Iron);
        Box(P(0, 0.24f, 0), 0.22f, 0.18f, 0.18f, Iron);
        Shapes.Tube(mesh, P(0, 0.3f, 0), P(0, 0.46f, 0), 0.07f, Iron, Surface.Metal);

        // táhlo k jazykům výhybky
        Shapes.Tube(mesh, P(0, 0.16f, 0), P(sw.Side * 1.4f, 0.16f, 0), 0.025f, Iron, Surface.Metal);

        // páka se závažím, koule napůl bílá
        var weight = P(0, 0.34f, -0.72f);
        Shapes.Tube(mesh, P(0, 0.36f, 0), weight, 0.035f, Iron, Surface.Metal);
        Shapes.Ball(mesh, weight, 0.17f, White, Rust, Surface.Plaster);

        // svislá tyč, malá deska a lucerna
        Shapes.Tube(mesh, P(0, 0.4f, 0), P(0, 1.08f, 0), 0.032f, Black, Surface.Metal);
        Box(P(0, 0.72f, 0), 0.3f, 0.2f, 0.03f, Black);
        Shapes.Tube(mesh, P(0, 1.02f, 0), P(0, 1.1f, 0), 0.07f, Iron, Surface.Metal);
        Box(P(0, 1.32f, 0), 0.44f, 0.44f, 0.3f, Black);
        Box(P(0, 1.56f, 0), 0.34f, 0.05f, 0.24f, Black);

        // rukojeť nahoře
        foreach (float side in new[] { -0.09f, 0.09f })
            Shapes.Tube(mesh, P(side, 1.56f, 0), P(side, 1.72f, 0), 0.012f, Black, Surface.Metal);
        Shapes.Tube(mesh, P(-0.09f, 1.72f, 0), P(0.09f, 1.72f, 0), 0.012f, Black, Surface.Metal);

        // bílý šikmý pruh na obou čelech míří na stranu odbočky
        var along = Vector3.Normalize(r * sw.Side + Vector3.Up);
        var across = Vector3.Normalize(Vector3.Cross(along, f));
        foreach (float face in new[] { -1f, 1f })
            mesh.AddBox(P(0, 1.32f, face * 0.153f), across, along, f, 0.12f, 0.4f, 0.008f, White, Surface.Plaster);
    }
}
