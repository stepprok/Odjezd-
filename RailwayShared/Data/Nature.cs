namespace RailwayShared.Data;

public enum PlantType { Travicka, Kvetiny, Ker, Listnac, Jehlican, Kamen, Skala, Vodopad }
public record Plant(PlantType Type, float X, float Z, float Scale, int Seed);
public record River(List<TrackPoint> Points, float Width);
