namespace RailwayShared.Data;

public record TrackPoint(float X, float Y, float Z);

// Jeden úsek koleje: začátek, směr na začátku a konec. Tvar se z toho dopočítá.
public record TrackSegment(TrackPoint Start, float DirX, float DirZ, TrackPoint End, int Tracks = 1);

public class TrackMap
{
    public string Name { get; set; } = "Nová mapa";
    public List<TrackPoint> Points { get; set; } = new();
    public List<TrackSegment> Segments { get; set; } = new();
}