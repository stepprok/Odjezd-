using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public class TrainModel
{
    public const float Length = 38.7f;
    private record Part(float Center, float Half, int Texture, float[] Data);
    private readonly List<Part> _parts = new();
    private readonly Texture2D[] _textures;
    private readonly Texture2D _inside;

    public TrainModel(GraphicsDevice device)
    {
        string Asset(string name) => ProjectPaths.Resolve("data/train/" + name);
        _textures = new[] { Texture2D.FromFile(device, Asset("textura.png")), Texture2D.FromFile(device, Asset("kola.png")) };
        _inside = new Texture2D(device, 1, 1);
        _inside.SetData(new[] { new Color(150, 115, 75) });
        using var reader = new BinaryReader(File.OpenRead(Asset("arriva848.bin")));
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            float center = reader.ReadSingle(), half = reader.ReadSingle();
            int texture = reader.ReadInt32();
            var data = new float[reader.ReadInt32() * 8];
            for (int j = 0; j < data.Length; j++) data[j] = reader.ReadSingle();
            _parts.Add(new Part(center, half, texture, data));
        }
    }

    // front = vzdálenost čela vlaku na trase
    // open: 0 = zavřeno, 1 = otevřeno; side: -1 vlevo, 1 vpravo, 0 obě strany
    public (Texture2D, SceneVertex[])[] Build(Route route, float front, float open = 0, int side = 0)
    {
        var result = Body(route, front).ToList();
        if (open > 0) AddDoors(result, route, front, open, side);
        return result.ToArray();
    }

    private void AddDoors(List<(Texture2D, SceneVertex[])> result, Route route, float front, float open, int side)
    {
        // z na vlaku odpovídající levému a pravému okraji dveří v textuře, výška a výřez textury
        foreach (var (car, z0, z1, hand, low, high, u0, u1, v0, v1) in new[]
        {
            (-10.83f, -11.03f, -12.628f, -1f, 0.651f, 3.041f, 553f, 654f, 57f, 208f),
            (-10.83f, -12.662f, -11.063f, 1f, 0.585f, 2.975f, 366f, 467f, 285f, 436f),
            (10.83f, 11.03f, 12.628f, 1f, 0.651f, 3.041f, 553f, 654f, 57f, 208f),
            (10.83f, 12.662f, 11.063f, -1f, 0.585f, 2.975f, 366f, 467f, 285f, 436f)
        })
        {
            float middle = front - Length / 2 + car;
            var a = route.At(middle - 6);
            var b = route.At(middle + 6);
            var f = Vector3.Normalize(b - a);
            var r = Vector3.Normalize(Vector3.Cross(f, Vector3.Up));
            var u = Vector3.Cross(r, f);
            var origin = (a + b) / 2 + u * 0.28f;
            float outward = -hand;   // model je kvůli nápisům zrcadlený
            if (side != 0 && outward != side) continue;

            SceneVertex[] Quad(float za, float zb, float x, float ua, float ub)
            {
                SceneVertex V(float z, float y, float tu, float tv) => new()
                {
                    Position = origin + r * (outward * x) + u * y + f * (z - car),
                    Normal = r * outward, Tangent = f, Bitangent = u,
                    Uv = new Vector2(tu / 1024, tv / 1024), Color = Color.White
                };
                var p = V(za, high, ua, v0); var q = V(zb, high, ub, v0);
                var s = V(zb, low, ub, v1); var t = V(za, low, ua, v1);
                return new[] { p, q, s, p, s, t };
            }

            float zm = (z0 + z1) / 2, um = (u0 + u1) / 2, slide = (zm - z0) * open * 0.92f;
            result.Add((_inside, Quad(z0, z1, 1.53f, u0, u1)));
            result.Add((_textures[0], Quad(z0 - slide, zm - slide, 1.58f, u0, um)));
            result.Add((_textures[0], Quad(zm + slide, z1 + slide, 1.58f, um, u1)));
        }
    }

    private IEnumerable<(Texture2D, SceneVertex[])> Body(Route route, float front) => _parts.Select(part =>
    {
        float middle = front - Length / 2 + part.Center;
        var a = route.At(middle - part.Half * 0.7f);
        var b = route.At(middle + part.Half * 0.7f);
        var f = Vector3.Normalize(b - a);
        var r = Vector3.Normalize(Vector3.Cross(f, Vector3.Up));
        var u = Vector3.Cross(r, f);
        var origin = (a + b) / 2 + u * 0.28f;
        var d = part.Data;
        var vertices = new SceneVertex[d.Length / 8];
        for (int i = 0; i < vertices.Length; i++)
        {
            int k = i * 8;
            vertices[i] = new SceneVertex
            {
                Position = origin - r * d[k] + u * d[k + 1] + f * (d[k + 2] - part.Center),
                Normal = -r * d[k + 3] + u * d[k + 4] + f * d[k + 5],
                Tangent = f, Bitangent = u,
                Uv = new Vector2(d[k + 6], d[k + 7]),
                Color = Color.White
            };
        }
        return (_textures[part.Texture], vertices);
    });
}
