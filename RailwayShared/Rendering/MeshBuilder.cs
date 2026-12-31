using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

public enum Surface { Ground, Gravel, Wood, Metal, Plaster, Roof, Leaves, Bark, Glow, Water }

public struct SceneVertex : IVertexType
{
    public Vector3 Position, Normal, Tangent, Bitangent;
    public Vector2 Uv;
    public Color Color;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
        new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
        new VertexElement(24, VertexElementFormat.Vector3, VertexElementUsage.Tangent, 0),
        new VertexElement(36, VertexElementFormat.Vector3, VertexElementUsage.Binormal, 0),
        new VertexElement(48, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(56, VertexElementFormat.Color, VertexElementUsage.Color, 0));

    VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

// Trojúhelníky rozdělené podle materiálu.
public class MeshBuilder
{
    private readonly Dictionary<Surface, List<SceneVertex>> _parts = new();

    private MeshBuilder? _detail;

    // OMSI objekty mají vlastní textury, staví je až renderer
    public List<ObjectInstance> Objects { get; } = new();

    public IReadOnlyDictionary<Surface, List<SceneVertex>> Parts => _parts;

    // drobnosti, které se kreslí jen zblízka
    public MeshBuilder Detail => _detail ??= new MeshBuilder();
    public bool HasDetail => _detail != null;

    public MeshBuilder Append(MeshBuilder other)
    {
        foreach (var (surface, vertices) in other._parts)
            PartOf(surface).AddRange(vertices);
        if (other._detail != null) Detail.Append(other._detail);
        Objects.AddRange(other.Objects);
        return this;
    }

    public void AddBox(Vector3 center, Vector3 right, Vector3 up, Vector3 forward,
                       float width, float height, float length, Color color, Surface surface)
    {
        var r = right * width / 2;
        var u = up * height / 2;
        var f = forward * length / 2;

        Vector3 a = center - r - u - f, b = center + r - u - f;
        Vector3 c = center + r + u - f, d = center - r + u - f;
        Vector3 e = center - r - u + f, g = center + r - u + f;
        Vector3 h = center + r + u + f, i = center - r + u + f;

        AddQuad(surface, d, c, h, i, up, right, forward, color);        // vršek
        AddQuad(surface, a, b, g, e, -up, right, forward, color);       // spodek
        AddQuad(surface, a, b, c, d, -forward, right, -up, color);
        AddQuad(surface, e, g, h, i, forward, right, -up, color);
        AddQuad(surface, a, e, i, d, -right, forward, -up, color);
        AddQuad(surface, b, g, h, c, right, forward, -up, color);
    }

    // Nepravidelný elipsoid (koruny stromů).
    public void AddBlob(Vector3 center, Vector3 size, Color color, Surface surface, int seed)
    {
        const int rings = 5, sides = 7;
        Vector3 Direction(int y, int x)
        {
            float v = MathF.PI * y / rings, a = MathHelper.TwoPi * (x % sides) / sides;
            return new Vector3(MathF.Sin(v) * MathF.Cos(a), MathF.Cos(v), MathF.Sin(v) * MathF.Sin(a));
        }
        Vector3 Position(Vector3 n)
        {
            float bump = 1 + 0.22f * MathF.Sin(n.X * 7 + seed) * MathF.Sin(n.Y * 6 + seed * 2)
                           + 0.16f * MathF.Sin(n.Z * 11 + seed * 3);
            return center + n * size * bump;
        }

        for (int y = 0; y < rings; y++)
            for (int x = 0; x < sides; x++)
            {
                Vector3 a = Direction(y, x), b = Direction(y, x + 1), c = Direction(y + 1, x + 1), d = Direction(y + 1, x);
                foreach (var tri in new[] { (a, b, c), (a, c, d) })
                {
                    var face = tri.Item1 + tri.Item2 + tri.Item3;
                    var axis = MathF.Abs(face.Y) > MathF.Max(MathF.Abs(face.X), MathF.Abs(face.Z)) ? Vector3.Right
                             : MathF.Abs(face.X) > MathF.Abs(face.Z) ? Vector3.Forward : Vector3.Right;
                    var other = axis == Vector3.Right && MathF.Abs(face.Y) > MathF.Abs(face.Z) ? Vector3.Forward : Vector3.Down;
                    foreach (var n in new[] { tri.Item1, tri.Item2, tri.Item3 })
                        Add(surface, Position(n), n, axis, other, color);
                }
            }
    }

    public void AddVertex(Surface surface, SceneVertex vertex) => PartOf(surface).Add(vertex);

    public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color color, Surface surface)
    {
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        var tangent = Vector3.Normalize(b - a);
        var bitangent = Vector3.Cross(normal, tangent);
        foreach (var p in new[] { a, b, c }) Add(surface, p, normal, tangent, bitangent, color);
    }

    // Čtyřúhelník s danou normálou; tangent určuje směr textury.
    public void AddFace(Surface surface, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                        Vector3 normal, Vector3 tangent, Color color) =>
        AddQuad(surface, a, b, c, d, normal, tangent, Vector3.Cross(normal, tangent), color);

    // Vrchol terénu s vlastní normálou.
    public void AddTerrain(Vector3 p, Vector3 normal, Color color) =>
        Add(Surface.Ground, p, normal, Vector3.Right, Vector3.Backward, color);

    private void AddQuad(Surface surface, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                         Vector3 normal, Vector3 tangent, Vector3 bitangent, Color color)
    {
        foreach (var p in new[] { a, b, c, a, c, d })
            Add(surface, p, normal, tangent, bitangent, color);
    }

    private void Add(Surface surface, Vector3 p, Vector3 n, Vector3 t, Vector3 b, Color color)
    {
        float tile = surface switch
        {
            Surface.Ground => 5f, Surface.Gravel => 2.2f, Surface.Wood => 1.2f, Surface.Metal => 1f,
            Surface.Plaster => 3f, Surface.Roof => 2f, Surface.Leaves => 1.6f, _ => 1.5f
        };
        PartOf(surface).Add(new SceneVertex
        {
            Position = p, Normal = n, Tangent = t, Bitangent = b,
            Uv = new Vector2(Vector3.Dot(p, t), Vector3.Dot(p, b)) / tile,
            Color = color
        });
    }

    private List<SceneVertex> PartOf(Surface surface)
    {
        if (!_parts.TryGetValue(surface, out var list)) _parts[surface] = list = new();
        return list;
    }
}
