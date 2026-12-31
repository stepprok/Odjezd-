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

    public bool IsInside(Texture2D texture) => Vehicles.Any(v => v.Inside == texture);

    public (Texture2D Texture, VertexPositionNormalTexture[] Vertices)[] Preview() =>
        Placed().SelectMany(p => p.Vehicle.Preview(Length / 2 - p.Offset - p.Vehicle.Length / 2)).ToArray();
}
