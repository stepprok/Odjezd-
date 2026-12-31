namespace RailwayShared.Data;

// Výška stožáru
public enum SignalType { Stozarovy, Nizky, Trpaslici }

// Počet hlavních světel (2 / 3 / 4)
public enum SignalLamps { Two = 2, Three = 3, Four = 4 }

// Dir = směr jízdy vlaku kolem signálu (světla se dívají proti němu).
public record Signal(TrackPoint Position, float DirX, float DirZ, SignalType Type, SignalLamps Lamps = SignalLamps.Four);
public record TestTrain(TrackPoint Position, float DirX, float DirZ);
