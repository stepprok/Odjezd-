using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

// Souprava: vozidla spojená za sebou, první je vpředu.
public class Consist
{
    public IReadOnlyList<TrainModel> Vehicles { get; }
    public float Length { get; }
    public int Seats { get; }

    public Consist(IEnumerable<TrainModel> vehicles)
    {
        Vehicles = vehicles.ToList();
        Length = Vehicles.Sum(v => v.Length);
        Seats = Vehicles.Sum(v => v.Seats);
    }

    // čím víc vagónů za lokomotivou, tím pomalejší rozjezd
    public float Traction => Vehicles[0].Kind == VehicleKind.Brejlovec ? 1f / (1 + 0.12f * (Vehicles.Count - 1)) : 1f;

    // vozidlo a o kolik je jeho čelo za čelem soupravy
    private IEnumerable<(TrainModel Vehicle, float Offset)> Placed()
    {
        float offset = 0;
        foreach (var vehicle in Vehicles)
        {
            yield return (vehicle, offset);
            offset += vehicle.Length;
        }
    }

    public (Texture2D, SceneVertex[])[] Build(Route route, float front, float open = 0, int side = 0) =>
        Placed().SelectMany(p => p.Vehicle.Build(route, front - p.Offset, open, side)).ToArray();

    // vzdálenosti dveří od čela soupravy
    public IEnumerable<float> Doors() =>
        Placed().SelectMany(p => p.Vehicle.DoorPositions.Select(d => p.Offset + p.Vehicle.Length / 2 - d));

    public SceneVertex[] Lamps(Route route, float front)
    {
        var last = Placed().Last();
        return Vehicles[0].Lamps(route, front, 1)
            .Concat(last.Vehicle.Lamps(route, front - last.Offset, -1)).ToArray();
    }

    // tmavý pruh na koleji pod vozidlem; na koncích se vytrácí
    public static IEnumerable<VertexPositionColorTexture> Contact(Route route, float front, float length)
    {
        const float Width = 3.4f, Height = 0.14f, Strength = 0.6f;
        int count = Math.Max(3, (int)MathF.Ceiling(length / 2.5f));
        VertexPositionColorTexture V(int i, int side)
        {
            float s = front - length * i / count;
            var along = Vector3.Normalize(route.At(s + 1) - route.At(s - 1));
            var right = Vector3.Normalize(Vector3.Cross(along, Vector3.Up));
            float alpha = i == 0 || i == count ? 0 : Strength;
            return new(route.At(s) + right * (side * Width / 2) + Vector3.Up * Height,
                       new Color(0, 0, 0) { A = (byte)(alpha * 255) }, new Vector2((side + 1) / 2f, 0));
        }
        for (int i = 0; i < count; i++)
        {
            yield return V(i, -1); yield return V(i, 1); yield return V(i + 1, 1);
            yield return V(i, -1); yield return V(i + 1, 1); yield return V(i + 1, -1);
        }
    }

    public IEnumerable<VertexPositionColorTexture> Contact(Route route, float front) =>
        Placed().SelectMany(p => Contact(route, front - p.Offset, p.Vehicle.Length));

    public bool IsInside(Texture2D texture) => Vehicles.Any(v => v.Inside == texture);

    public (Texture2D Texture, VertexPositionNormalTexture[] Vertices)[] Preview() =>
        Placed().SelectMany(p => p.Vehicle.Preview(Length / 2 - p.Offset - p.Vehicle.Length / 2)).ToArray();
}
