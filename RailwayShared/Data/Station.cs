namespace RailwayShared.Data;

public enum PlatformKind { Peron, Nastupiste, CervenaStrecha, OcelovaStrecha, Drevene }
public record PlatformPiece(TrackSegment Track, int Side, PlatformKind Kind);
public record StationTrack(TrackPoint Start, TrackPoint End, string Name);

public class RailStation
{
    public string Name { get; set; } = "Nová stanice";
    public bool Stop { get; set; }   // false = nádraží, true = zastávka
    public List<TrackPoint> Area { get; set; } = new();
    public List<StationTrack> Tracks { get; set; } = new();
    public List<PlatformPiece> Platforms { get; set; } = new();
}
