using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Geometry;

// Oblouk (nebo rovinka) navazující na zadaný směr, s plynulým stoupáním.
public class TrackPath
{
    public const float MinRadius = 40f;
    private const float Ease = 0.2f; // část délky, kde se sklon rozjíždí a končí

    private Vector3 _start, _forward, _right;
    private float _rise;

    public float Length { get; private set; }
    public float? Radius { get; private set; } // kladný = doprava, null = rovinka
    public float MaxGrade => MathF.Abs(_rise) / (1 - Ease) / Length;

    public static TrackPath? Create(Vector3 start, Vector3? direction, Vector3 target, float minRadius = MinRadius)
    {
        var flat = new Vector3(target.X - start.X, 0, target.Z - start.Z);
        if (flat.Length() < 2f) return null;

        var forward = Vector3.Normalize(direction ?? flat);
        var right = Vector3.Cross(forward, Vector3.Up);
        float a = Vector3.Dot(flat, forward), b = Vector3.Dot(flat, right);

        float length;
        float? radius = null;
        if (MathF.Abs(b) < 0.3f)
        {
            if (a < 2f) return null;
            length = a;
        }
        else
        {
            float r = (a * a + b * b) / (2 * b);
            if (MathF.Abs(r) < minRadius) r = minRadius * MathF.Sign(r);
            length = MathF.Min(r * 2 * MathF.Atan2(b, a), MathF.Abs(r) * MathF.PI);
            radius = r;
        }

        return new TrackPath
        {
            _start = start,
            _forward = forward,
            _right = right,
            _rise = target.Y - start.Y,
            Radius = radius,
            Length = MathF.Min(length, 1000f)
        };
    }

    public static TrackPath? FromSegment(TrackSegment s) =>
        Create(ToVector(s.Start), new Vector3(s.DirX, 0, s.DirZ), ToVector(s.End), 1f);

    public static Vector3 ToVector(TrackPoint p) => new(p.X, p.Y, p.Z);

    // Poloha a vodorovný směr ve vzdálenosti s od začátku.
    public (Vector3 Position, Vector3 Direction) At(float s)
    {
        var up = Vector3.Up * _rise * Profile(s / Length);
        if (Radius is not float r)
            return (_start + _forward * s + up, _forward);

        float f = s / r;
        var position = _start + _forward * (r * MathF.Sin(f)) + _right * (r * (1 - MathF.Cos(f))) + up;
        return (position, _forward * MathF.Cos(f) + _right * MathF.Sin(f));
    }

    public float Grade(float s)
    {
        float u = MathHelper.Clamp(s / Length, 0, 1);
        float k = 1 / (1 - Ease);
        if (u < Ease) k *= u / Ease;
        else if (u > 1 - Ease) k *= (1 - u) / Ease;
        return _rise * k / Length;
    }

    private static float Profile(float u)
    {
        u = MathHelper.Clamp(u, 0, 1);
        float k = 1 / (1 - Ease);
        if (u < Ease) return k * u * u / (2 * Ease);
        if (u > 1 - Ease) return 1 - k * (1 - u) * (1 - u) / (2 * Ease);
        return k * (u - Ease / 2);
    }
}