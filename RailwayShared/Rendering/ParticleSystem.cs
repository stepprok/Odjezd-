using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RailwayShared.Rendering;

// Kouř z komína a poletující pyl kolem kamery.
public class ParticleSystem
{
    private struct Particle
    {
        public Vector3 Position, Velocity;
        public float Age, Life, Size, Growth;
        public Color Color;
    }

    private const int MaxParticles = 900;
    private readonly List<Particle> _particles = new();
    private readonly VertexPositionColorTexture[] _vertices = new VertexPositionColorTexture[MaxParticles * 6];
    private readonly Random _random = new(7);
    private float _smoke, _dust;

    private float Next(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    public void Update(float dt, Vector3 focus)
    {
        dt = MathF.Min(dt, 0.1f);
        for (int i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            p.Position += p.Velocity * dt;
            p.Size += p.Growth * dt;
            if (p.Age >= p.Life) _particles.RemoveAt(i);
            else _particles[i] = p;
        }

        for (_smoke += dt * 14; _smoke >= 1; _smoke--)
            Spawn(TestScene.ChimneyTop, new Vector3(Next(0.2f, 0.7f), Next(0.9f, 1.4f), Next(-0.25f, 0.25f)),
                  Next(4, 6), 0.25f, 0.4f, new Color(150, 150, 158, 90));

        for (_dust += dt * 70; _dust >= 1; _dust--)
            Spawn(focus + new Vector3(Next(-18, 18), Next(0.2f, 6), Next(-18, 18)),
                  new Vector3(Next(-0.1f, 0.3f), Next(-0.08f, 0.12f), Next(-0.2f, 0.2f)),
                  Next(4, 8), Next(0.015f, 0.04f), 0, new Color(255, 228, 160, 190));
    }

    private void Spawn(Vector3 position, Vector3 velocity, float life, float size, float growth, Color color)
    {
        if (_particles.Count < MaxParticles)
            _particles.Add(new Particle
            {
                Position = position, Velocity = velocity, Life = life, Size = size, Growth = growth, Color = color
            });
    }

    public void Draw(GraphicsDevice device, Effect effect, Matrix view)
    {
        var inverse = Matrix.Invert(view);
        int count = 0;
        foreach (var p in _particles)
        {
            float t = p.Age / p.Life;
            float fade = MathF.Min(1, MathF.Min(t * 6, (1 - t) * 2));
            // barva bez přednásobení, mění se jen alfa
            var color = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(p.Color.A * fade));
            var r = inverse.Right * p.Size;
            var u = inverse.Up * p.Size;
            var a = new VertexPositionColorTexture(p.Position - r + u, color, new Vector2(0, 0));
            var b = new VertexPositionColorTexture(p.Position + r + u, color, new Vector2(1, 0));
            var c = new VertexPositionColorTexture(p.Position + r - u, color, new Vector2(1, 1));
            var d = new VertexPositionColorTexture(p.Position - r - u, color, new Vector2(0, 1));
            _vertices[count++] = a; _vertices[count++] = b; _vertices[count++] = c;
            _vertices[count++] = a; _vertices[count++] = c; _vertices[count++] = d;
        }
        if (count == 0) return;

        foreach (var pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, 0, count / 3);
        }
    }
}
