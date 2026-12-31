using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Geometry;

// Výšková mapa, která se tvaruje podle trati: náspy pod kolejí, zářezy kolem nižších kolejí.
public class Terrain
{
    public const int Cells = 128;
    public const float Size = 200f, Cell = Size / Cells, Ground = -0.1f;
    private const float Flat = 2.8f;   // rovina od osy koleje

    private readonly float[,] _height = new float[Cells + 1, Cells + 1];

    private float _ox, _oz;
    public static MapTile TileAt(float x, float z) =>
        new((int)MathF.Floor((x + Size / 2) / Size), (int)MathF.Floor((z + Size / 2) / Size));

    public Terrain()
    {
        for (int x = 0; x <= Cells; x++)
            for (int z = 0; z <= Cells; z++)
                _height[x, z] = Ground;
    }

    public static Terrain Build(TrackMap map, MapTile tile)
    {
        var samples = new List<Vector3>();
        for (int n = 0; n < map.Points.Count - 1; n++)
        {
            Vector3 a = TrackPath.ToVector(map.Points[n]), b = TrackPath.ToVector(map.Points[n + 1]);
            int count = (int)(Vector3.Distance(a, b) / Cell) + 1;
            for (int i = 0; i <= count; i++) samples.Add(Vector3.Lerp(a, b, (float)i / count));
        }
        foreach (var segment in map.Segments)
            if (TrackPath.FromSegment(segment) is TrackPath path)
            {
                int count = (int)(path.Length / Cell) + 1;
                for (int i = 0; i <= count; i++) samples.Add(path.At(path.Length * i / count).Position);
            }

        var terrain = new Terrain { _ox = tile.X * Size, _oz = tile.Z * Size };
        float slope = MathHelper.Clamp(map.TerrainSlope, 0.2f, 1f);

        // vzorky daleko od tilu na něj nemají vliv
        samples.RemoveAll(p => MathF.Abs(p.X - terrain._ox) > Size / 2 + 60 || MathF.Abs(p.Z - terrain._oz) > Size / 2 + 60);

        // násypy
        foreach (var p in samples)
        {
            float top = p.Y + Ground;
            if (top <= Ground + 0.01f) continue;
            terrain.ForNear(p, Flat + (top - Ground) / slope, (x, z, distance) =>
                terrain._height[x, z] = MathF.Max(terrain._height[x, z],
                                                  top - MathF.Max(0, distance - Flat) * slope));
        }
        // nižší kolej nesmí svah zasypat
        foreach (var p in samples)
            terrain.ForNear(p, 45f, (x, z, distance) =>
                terrain._height[x, z] = MathF.Min(terrain._height[x, z],
                                                  p.Y + Ground + MathF.Max(0, distance - Flat)));
        return terrain;
    }

    private void ForNear(Vector3 p, float radius, Action<int, int, float> action)
    {
        p.X -= _ox; p.Z -= _oz;
        int x0 = Math.Max(0, (int)((p.X - radius + Size / 2) / Cell));
        int x1 = Math.Min(Cells, (int)((p.X + radius + Size / 2) / Cell) + 1);
        int z0 = Math.Max(0, (int)((p.Z - radius + Size / 2) / Cell));
        int z1 = Math.Min(Cells, (int)((p.Z + radius + Size / 2) / Cell) + 1);
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                float dx = x * Cell - Size / 2 - p.X, dz = z * Cell - Size / 2 - p.Z;
                float distance = MathF.Sqrt(dx * dx + dz * dz);
                if (distance <= radius) action(x, z, distance);
            }
    }

    public Vector3 Vertex(int x, int z) => new(_ox + x * Cell - Size / 2, _height[x, z], _oz + z * Cell - Size / 2);

    public Vector3 Normal(int x, int z)
    {
        float dx = _height[Math.Min(x + 1, Cells), z] - _height[Math.Max(x - 1, 0), z];
        float dz = _height[x, Math.Min(z + 1, Cells)] - _height[x, Math.Max(z - 1, 0)];
        return Vector3.Normalize(new Vector3(-dx, 2 * Cell, -dz));
    }

    public float HeightAt(float worldX, float worldZ)
    {
        worldX -= _ox; worldZ -= _oz;
        float fx = MathHelper.Clamp((worldX + Size / 2) / Cell, 0, Cells - 0.001f);
        float fz = MathHelper.Clamp((worldZ + Size / 2) / Cell, 0, Cells - 0.001f);
        int x = (int)fx, z = (int)fz;
        return MathHelper.Lerp(
            MathHelper.Lerp(_height[x, z], _height[x + 1, z], fx - x),
            MathHelper.Lerp(_height[x, z + 1], _height[x + 1, z + 1], fx - x), fz - z);
    }
}
