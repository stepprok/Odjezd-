namespace RailwayShared.Data;

public record TrackPoint(float X, float Y, float Z);

public enum TrackKind { Main, Station, Siding }

public enum TrackStyle { Dark, Brown, Concrete }
public record MapTile(int X, int Z);

// Jeden úsek koleje: začátek, směr na začátku a konec. Tvar se z toho dopočítá.
public record TrackSegment(
    TrackPoint Start, float DirX, float DirZ, TrackPoint End, int Tracks = 1,
    int Speed = 80,                       // km/h
    TrackKind Kind = TrackKind.Main,
    float Cant = 0,                       // převýšení (náklon) v mm
    string Station = "", int Number = 1,  // jen nádražní koleje
    int Platform = 0,                     // -1 vlevo, 0 žádné, 1 vpravo
    bool BufferStop = false,              // zarážedlo na konci (vlečky)
    TrackStyle Style = TrackStyle.Dark,
    bool Wires = false);

// Výhybka: místo, kde z koleje odbočuje další.
public record TrackSwitch(TrackPoint Position, float DirX, float DirZ, int Side);

// Objekt z OMSI postavený na mapě. File je cesta ke .sco relativně ke složce OMSI.
public record PlacedObject(string File, float X, float Z, float Height = 0, float Rotation = 0, float Scale = 1);

public class TrackMap
{
    public string Name { get; set; } = "Nová mapa";
    public List<TrackPoint> Points { get; set; } = new();
    public List<TrackSegment> Segments { get; set; } = new();
    public List<TrackSwitch> Switches { get; set; } = new();
    public List<MapTile> Tiles { get; set; } = new();
    public IEnumerable<MapTile> AllTiles() => Tiles.Prepend(new MapTile(0, 0)).Distinct();
    public List<RailStation> Stations { get; set; } = new();
    public List<Signal> Signals { get; set; } = new();
    public List<TestTrain> Trains { get; set; } = new();
    public List<Plant> Plants { get; set; } = new();
    public List<River> Rivers { get; set; } = new();
    public List<Structure> Structures { get; set; } = new();
    public List<PlacedObject> Objects { get; set; } = new();
    public List<Scenario> Scenarios { get; set; } = new();
    public bool Scenery { get; set; }   // bohatá okolní krajina
    public List<TrackPoint> Crossings { get; set; } = new();   // přejezdy
    public bool RandomTrees { get; set; } = true;
    public float TerrainSlope { get; set; } = 0.66f;   // sklon svahů pod tratí
}
