using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public enum VehicleKind { Arriva848, Brejlovec, Ampz, B, Bmz }

// Jedno vozidlo (jednotka, lokomotiva nebo vagón). Souvisle za sebe je skládá Consist.
public class TrainModel
{
    public const float UnitLength = 38.7f;   // jednotka 848 (i protijedoucí vlaky)

    internal record Part(float Center, float Half, int Texture, float[] Data);
    // Outward: 1 = vpravo po směru jízdy, -1 = vlevo
    internal record Door(float Car, float Span, float Z0, float Z1, float Outward, float Low, float High, float X,
                         Texture2D Texture, Vector2 UvMin, Vector2 UvMax);
    internal record Lamp(float End, float Center, float Half, float Z, float X, float Y);

    private readonly List<Part> _parts;
    private readonly Texture2D[] _textures;
    private readonly List<Door> _doors;
    private readonly List<Lamp> _lamps;
    private readonly Texture2D _inside;

    public VehicleKind Kind { get; }
    public float Length { get; }
    public int Seats { get; }
    public float[] DoorPositions { get; }   // vzdálenost dveří od středu vozidla
    public Texture2D Inside => _inside;     // vnitřek za dveřmi, při rozsvícení svítí

    private TrainModel(VehicleKind kind, float length, int seats, float[] doorPositions, List<Part> parts,
                       Texture2D[] textures, Texture2D inside, List<Door> doors, List<Lamp> lamps)
    {
        Kind = kind; Length = length; Seats = seats; DoorPositions = doorPositions;
        _parts = parts; _textures = textures; _inside = inside; _doors = doors; _lamps = lamps;
    }

    public static TrainModel Create(GraphicsDevice device, VehicleKind kind)
    {
        var inside = VehicleBuilder.Solid(device, new Color(150, 115, 75));
        if (kind == VehicleKind.Arriva848) return Arriva(device, inside);
        var v = VehicleBuilder.Build(device, kind, inside);
        return new TrainModel(kind, v.Length, v.Seats, v.DoorPositions, v.Parts, v.Textures, inside, v.Doors, v.Lamps);
    }

    private static TrainModel Arriva(GraphicsDevice device, Texture2D inside)
    {
        string Asset(string name) => ProjectPaths.Resolve("data/train/" + name);
        var textures = new[] { Texture2D.FromFile(device, Asset("textura.png")), Texture2D.FromFile(device, Asset("kola.png")) };
        var parts = new List<Part>();
        using var reader = new BinaryReader(File.OpenRead(Asset("arriva848.bin")));
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            float center = reader.ReadSingle(), half = reader.ReadSingle();
            int texture = reader.ReadInt32();
            var data = new float[reader.ReadInt32() * 8];
            for (int j = 0; j < data.Length; j++) data[j] = reader.ReadSingle();
            parts.Add(new Part(center, half, texture, data));
        }

        Door D(float car, float z0, float z1, float outward, float low, float high, float u0, float u1, float v0, float v1) =>
            new(car, 6, z0, z1, outward, low, high, 1.58f, textures[0], new Vector2(u0, v0) / 1024, new Vector2(u1, v1) / 1024);
        var doors = new List<Door>
        {
            D(-10.83f, -11.03f, -12.628f, 1, 0.651f, 3.041f, 553, 654, 57, 208),
            D(-10.83f, -12.662f, -11.063f, -1, 0.585f, 2.975f, 366, 467, 285, 436),
            D(10.83f, 11.03f, 12.628f, -1, 0.651f, 3.041f, 553, 654, 57, 208),
            D(10.83f, 12.662f, 11.063f, 1, 0.585f, 2.975f, 366, 467, 285, 436)
        };

        // světla přesně tam, kde jsou namalovaná v textuře (změřeno z modelu)
        var lamps = new List<Lamp>();
        foreach (var (end, x) in new[] { (1f, 0.62f), (-1f, 0.41f) })
        {
            var part = parts.First(p => p.Texture == 0 && MathF.Abs(p.Center - end * 10.827f) < 0.1f);
            lamps.Add(new Lamp(end, part.Center, part.Half, end * 18.92f, x, 1.54f));
        }
        return new TrainModel(VehicleKind.Arriva848, UnitLength, 110, new[] { -11.85f, 11.85f },
                              parts, textures, inside, doors, lamps);
    }

    private (Vector3 Origin, Vector3 F, Vector3 R, Vector3 U) Basis(Route route, float front, float center, float span)
    {
        float middle = front - Length / 2 + center;
        var a = route.At(middle - span);
        var b = route.At(middle + span);
        var f = Vector3.Normalize(b - a);
        var r = Vector3.Normalize(Vector3.Cross(f, Vector3.Up));
        var u = Vector3.Cross(r, f);
        return ((a + b) / 2 + u * 0.28f, f, r, u);
    }

    // end: 1 = bílá světla vpředu, -1 = červená vzadu
    public SceneVertex[] Lamps(Route route, float front, int end)
    {
        var result = new List<SceneVertex>();
        foreach (var lamp in _lamps.Where(l => l.End == end))
        {
            var (origin, f, r, u) = Basis(route, front, lamp.Center, lamp.Half * 0.7f);
            var color = end > 0 ? new Color(255, 250, 225) : new Color(255, 25, 15);
            foreach (float side in new[] { -1f, 1f })
            {
                var normal = Vector3.Normalize(-r * (side * 0.05f) + u * 0.08f + f * lamp.End);
                var across = Vector3.Normalize(Vector3.Cross(normal, u));
                var up = Vector3.Cross(across, normal);
                var center = origin - r * (side * lamp.X) + u * lamp.Y + f * (lamp.Z - lamp.Center) + normal * 0.025f;
                SceneVertex V(Vector3 p) => new() { Position = p, Normal = normal, Tangent = across, Bitangent = up, Color = color };
                Vector3 Rim(int i) => center + (across * MathF.Cos(i * MathHelper.TwoPi / 12) + up * MathF.Sin(i * MathHelper.TwoPi / 12)) * 0.075f;
                for (int i = 0; i < 12; i++) result.AddRange(new[] { V(center), V(Rim(i)), V(Rim(i + 1)) });
            }
        }
        return result.ToArray();
    }

    // model ve vlastních souřadnicích (pro náhled v menu); shift = posun podél soupravy
    public IEnumerable<(Texture2D Texture, VertexPositionNormalTexture[] Vertices)> Preview(float shift) => _parts.Select(part =>
    {
        var d = part.Data;
        var vertices = new VertexPositionNormalTexture[d.Length / 8];
        for (int i = 0; i < vertices.Length; i++)
        {
            int k = i * 8;
            // x se zrcadlí stejně jako ve hře, ať jdou přečíst nápisy
            vertices[i] = new(new Vector3(-d[k], d[k + 1], d[k + 2] + shift), new Vector3(-d[k + 3], d[k + 4], d[k + 5]),
                              new Vector2(d[k + 6], d[k + 7]));
        }
        return (_textures[part.Texture], vertices);
    });

    // front = vzdálenost čela vozidla na trase
    // open: 0 = zavřeno, 1 = otevřeno; side: -1 vlevo, 1 vpravo, 0 obě strany
    public (Texture2D, SceneVertex[])[] Build(Route route, float front, float open = 0, int side = 0)
    {
        var result = Body(route, front).ToList();
        if (open > 0) AddDoors(result, route, front, open, side);
        return result.ToArray();
    }

    private void AddDoors(List<(Texture2D, SceneVertex[])> result, Route route, float front, float open, int side)
    {
        foreach (var door in _doors)
        {
            var (origin, f, r, u) = Basis(route, front, door.Car, door.Span);
            float outward = door.Outward;
            if (side != 0 && outward != side) continue;

            SceneVertex[] Quad(float za, float zb, float x, float ua, float ub)
            {
                SceneVertex V(float z, float y, float tu, float tv) => new()
                {
                    Position = origin + r * (outward * x) + u * y + f * (z - door.Car),
                    Normal = r * outward, Tangent = f, Bitangent = u,
                    Uv = new Vector2(tu, tv), Color = Color.White
                };
                var p = V(za, door.High, ua, door.UvMin.Y); var q = V(zb, door.High, ub, door.UvMin.Y);
                var s = V(zb, door.Low, ub, door.UvMax.Y); var t = V(za, door.Low, ua, door.UvMax.Y);
                return new[] { p, q, s, p, s, t };
            }

            float z0 = door.Z0, z1 = door.Z1, u0 = door.UvMin.X, u1 = door.UvMax.X;
            float zm = (z0 + z1) / 2, um = (u0 + u1) / 2, slide = (zm - z0) * open * 0.92f;
            result.Add((_inside, Quad(z0, z1, door.X - 0.05f, u0, u1)));
            result.Add((door.Texture, Quad(z0 - slide, zm - slide, door.X, u0, um)));
            result.Add((door.Texture, Quad(zm + slide, z1 + slide, door.X, um, u1)));
        }
    }

    private IEnumerable<(Texture2D, SceneVertex[])> Body(Route route, float front) => _parts.Select(part =>
    {
        var (origin, f, r, u) = Basis(route, front, part.Center, part.Half * 0.7f);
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
