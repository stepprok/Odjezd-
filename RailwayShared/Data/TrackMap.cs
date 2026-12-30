namespace RailwayShared.Data;

public record TrackPoint(float X, float Y, float Z);

public enum TrackKind { Main, Station, Siding }

// Jeden úsek koleje: začátek, směr na začátku a konec. Tvar se z toho dopočítá.
public record TrackSegment(
    TrackPoint Start, float DirX, float DirZ, TrackPoint End, int Tracks = 1,
    int Speed = 80,                       // km/h
    TrackKind Kind = TrackKind.Main,
    float Cant = 0,                       // převýšení (náklon) v mm
    string Station = "", int Number = 1,  // jen nádražní koleje
    int Platform = 0,                     // -1 vlevo, 0 žádné, 1 vpravo
    bool BufferStop = false);             // zarážedlo na konci (vlečky)

// Výhybka: místo, kde z koleje odbočuje další.
public record TrackSwitch(TrackPoint Position, float DirX, float DirZ, int Side);

public class TrackMap
{
    public string Name { get; set; } = "Nová mapa";
    public List<TrackPoint> Points { get; set; } = new();
    public List<TrackSegment> Segments { get; set; } = new();
    public List<TrackSwitch> Switches { get; set; } = new();
    public float TerrainSlope { get; set; } = 0.66f;   // sklon svahů pod tratí
}
