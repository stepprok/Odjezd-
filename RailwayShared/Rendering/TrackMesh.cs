using Microsoft.Xna.Framework;

namespace RailwayShared.Rendering;

// Kolej: štěrkové lože, kolejnice se skutečným profilem, pražce a upevnění.
internal static class TrackMesh
{
    public const float Gauge = 1.435f;
    public const float SleeperSpacing = 0.6f;

    // souřadný systém koleje v jednom místě (se sklonem i náklonem)
    public record struct Frame(Vector3 Position, Vector3 Right, Vector3 Up, Vector3 Forward)
    {
        public Vector3 At(float x, float y) => Position + Right * x + Up * y;
    }

    // profily se zadávají zleva přes vršek doprava (x napříč, y nad niveletou)
    private static readonly Vector2[] Rail =
    {
        new(-0.062f, 0.122f), new(-0.062f, 0.134f), new(-0.012f, 0.150f), new(-0.012f, 0.232f), new(-0.036f, 0.243f),
        new(-0.036f, 0.270f), new(-0.026f, 0.280f), new(0.026f, 0.280f), new(0.036f, 0.270f), new(0.036f, 0.243f),
        new(0.012f, 0.232f), new(0.012f, 0.150f), new(0.062f, 0.134f), new(0.062f, 0.122f)
    };
    private static readonly Vector2[] Ballast =
    {
        new(-2.35f, -0.20f), new(-1.65f, 0.025f), new(1.65f, 0.025f), new(2.35f, -0.20f)
    };

    private static readonly Color Steel = new(215, 212, 208), Rust = new(122, 84, 64), Plate = new(78, 62, 54);

    private static void Loft(MeshBuilder mesh, Frame a, Frame b, Vector2[] profile, float offset,
                             Func<int, (Color, Surface)> look)
    {
        for (int i = 0; i + 1 < profile.Length; i++)
        {
            Vector2 p = profile[i], q = profile[i + 1];
            var normal = Vector3.Normalize(a.Right * -(q.Y - p.Y) + a.Up * (q.X - p.X));
            var (color, surface) = look(i);
            mesh.AddFace(surface, a.At(offset + p.X, p.Y), a.At(offset + q.X, q.Y),
                         b.At(offset + q.X, q.Y), b.At(offset + p.X, p.Y), normal, a.Forward, color);
        }
    }

    // úsek lože a obou kolejnic mezi dvěma místy
    public static void Run(MeshBuilder mesh, Frame a, Frame b, Color ballast, Color? tint)
    {
        Loft(mesh, a, b, Ballast, 0, _ => tint is Color t ? (t, Surface.Glow) : (ballast, Surface.Gravel));
        foreach (float side in new[] { -1f, 1f })
            Loft(mesh, a, b, Rail, side * Gauge / 2, i =>
                tint is Color t ? (t, Surface.Glow)
                : i is >= 5 and <= 7 ? (Steel, Surface.Metal)     // ojetá hlava kolejnice
                : (Rust, Surface.Plaster));
    }

    public static void Sleeper(MeshBuilder mesh, Frame f, Color color, Surface surface)
    {
        mesh.AddBox(f.At(0, 0.072f), f.Right, f.Up, f.Forward, 2.6f, 0.098f, 0.26f, color, surface);

        // podkladnice pod patou kolejnice
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * Gauge / 2;
            Vector3 P(float dx, float dy, float dz) => f.At(x + dx, dy) + f.Forward * dz;
            var detail = mesh.Detail;
            detail.AddFace(Surface.Plaster, P(-0.11f, 0.134f, -0.08f), P(0.11f, 0.134f, -0.08f),
                           P(0.11f, 0.134f, 0.08f), P(-0.11f, 0.134f, 0.08f), f.Up, f.Forward, Plate);
            foreach (float end in new[] { -1f, 1f })
                detail.AddFace(Surface.Plaster, P(end * 0.11f, 0.12f, -0.08f), P(end * 0.11f, 0.134f, -0.08f),
                               P(end * 0.11f, 0.134f, 0.08f), P(end * 0.11f, 0.12f, 0.08f), f.Right * end, f.Forward, Plate);
        }
    }
}
