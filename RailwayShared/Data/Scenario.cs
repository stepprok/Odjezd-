namespace RailwayShared.Data;

public class ScenarioStop
{
    public string Station { get; set; } = "";
    public string Track { get; set; } = "";
    public string Arrival { get; set; } = "10:00";
    public string Departure { get; set; } = "10:01";
}

// protijedoucí vlak: čeká ve stanici Station a po tvém příjezdu odjede do To
public class Meeting
{
    public string Name { get; set; } = "";
    public string Station { get; set; } = "";
    public string Track { get; set; } = "";
    public string To { get; set; } = "";
    public string ToTrack { get; set; } = "";
}

public class Scenario
{
    public List<Meeting> Meetings { get; set; } = new();
    public string Name { get; set; } = "Os 8801";
    public List<ScenarioStop> Stops { get; set; } = new();
}
