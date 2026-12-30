using var game = new RailwaySimulator.SimulatorGame(args.Length > 0 ? args[0] : null);
game.Run();