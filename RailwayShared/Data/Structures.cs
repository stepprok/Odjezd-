namespace RailwayShared.Data;

public enum StructureType { Budka, Budova, Cedule }
// Dir = kam se stavba dívá čelem
public record Structure(StructureType Type, float X, float Z, float DirX, float DirZ, string Text);
