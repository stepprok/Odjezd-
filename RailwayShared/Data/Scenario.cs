namespace RailwayShared.Data;

public class ScenarioStop
{
    public string Station { get; set; } = "";
    public string Track { get; set; } = "";
    public string Arrival { get; set; } = "10:00";
    public string Departure { get; set; } = "10:01";
}

public class Scenario
{
    public string Name { get; set; } = "Os 8801";
    public List<ScenarioStop> Stops { get; set; } = new();
}
