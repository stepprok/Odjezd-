using Microsoft.Xna.Framework;

namespace RailwayShared.Rendering;

// Kulaté tvary složené z trojúhelníků (trubky, čočky, koule).
public static class Shapes
{
    private const int Sides = 12;

    // válec z bodu a do bodu b
    public static void Tube(MeshBuilder mesh, Vector3 a, Vector3 b, float radius, Color color, Surface surface)
    {
        var axis = Vector3.Normalize(b - a);
        var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) > 0.9f ? Vector3.Right : Vector3.Up));
        var v = Vector3.Cross(axis, u);
        for (int i = 0; i < Sides; i++)
        {
            float from = MathHelper.TwoPi * i / Sides, to = MathHelper.TwoPi * (i + 1) / Sides;
            var p = (u * MathF.Cos(from) + v * MathF.Sin(from)) * radius;
            var q = (u * MathF.Cos(to) + v * MathF.Sin(to)) * radius;
            mesh.AddTriangle(a + p, a + q, b + q, color, surface);
            mesh.AddTriangle(a + p, b + q, b + p, color, surface);
            mesh.AddTriangle(a, a + q, a + p, color, surface);
            mesh.AddTriangle(b, b + p, b + q, color, surface);
        }
    }

    // koule se dvěma barvami (horní a dolní polovina)
    public static void Ball(MeshBuilder mesh, Vector3 center, float radius, Color top, Color bottom, Surface surface)
    {
        const int rings = 8;
        Vector3 At(int ring, int side)
        {
            float v = MathF.PI * ring / rings, a = MathHelper.TwoPi * side / Sides;
            return center + new Vector3(MathF.Sin(v) * MathF.Cos(a), MathF.Cos(v), MathF.Sin(v) * MathF.Sin(a)) * radius;
        }
        for (int y = 0; y < rings; y++)
            for (int x = 0; x < Sides; x++)
            {
                var color = y < rings / 2 ? top : bottom;
                if (y > 0) mesh.AddTriangle(At(y, x), At(y, x + 1), At(y + 1, x + 1), color, surface);
                if (y < rings - 1) mesh.AddTriangle(At(y, x), At(y + 1, x + 1), At(y + 1, x), color, surface);
            }
    }
}
