namespace RailwayShared.Data;

public enum SignalType { Stozarovy, Nizky, Trpaslici }
// Dir = směr jízdy vlaku kolem signálu (světla se dívají proti němu).
public record Signal(TrackPoint Position, float DirX, float DirZ, SignalType Type, int Lamps = 5);
public record TestTrain(TrackPoint Position, float DirX, float DirZ);
