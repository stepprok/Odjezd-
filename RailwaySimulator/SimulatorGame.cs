using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using RailwayShared.Core;
using RailwayShared.Geometry;

namespace RailwaySimulator;

public class SimulatorGame : RailwayGame
{
    private readonly FirstPersonCamera _player = new();

    public SimulatorGame(string? mapPath) : base("Railway Simulator")
    {
        if (mapPath != null) MapPath = mapPath;
        Camera = _player;
        IsMouseVisible = false;
    }

    protected override void LoadContent()
    {
        base.LoadContent();
        Spawn();
    }

    // Hráč začíná 3 m vedle začátku trati a dívá se podél ní.
    private void Spawn()
    {
        var start = new Vector3(0, 0, 10);
        var direction = Vector3.Forward;

        if (Map.Segments.Count > 0)
        {
            var segment = Map.Segments[0];
            start = TrackPath.ToVector(segment.Start);
            direction = new Vector3(segment.DirX, 0, segment.DirZ);
        }
        else if (Map.Points.Count > 1)
        {
            start = TrackPath.ToVector(Map.Points[0]);
            direction = TrackPath.ToVector(Map.Points[1]) - start;
        }

        direction.Y = 0;
        direction = direction.LengthSquared() > 0.001f ? Vector3.Normalize(direction) : Vector3.Forward;
        _player.Place(start + Vector3.Cross(direction, Vector3.Up) * 3f, direction);
    }

    protected override void HandleInput()
    {
        // kurzor zpět doprostřed, aby se dalo otáčet donekonečna
        var size = Window.ClientBounds;
        _player.MouseCenter = new Point(size.Width / 2, size.Height / 2);
        Mouse.SetPosition(_player.MouseCenter.X, _player.MouseCenter.Y);
        _player.MouseCaptured = true;
    }

    protected override void Update(GameTime gameTime)
    {
        // po přepnutí do jiného okna se první pohyb myši ignoruje
        if (!IsActive) _player.MouseCaptured = false;
        base.Update(gameTime);
    }
}
