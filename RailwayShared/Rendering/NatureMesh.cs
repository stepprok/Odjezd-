using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class NatureMesh
{
    private static readonly Color Water = new(45, 115, 175);

    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        foreach (var river in map.Rivers)
            for (int i = 0; i + 1 < river.Points.Count; i++)
            {
                var a = TrackPath.ToVector(river.Points[i]);
                var b = TrackPath.ToVector(river.Points[i + 1]);
                var f = Vector3.Normalize(b - a);
                var r = Vector3.Cross(f, Vector3.Up);
                var mid = (a + b) / 2;
                float length = Vector3.Distance(a, b) + river.Width * 0.4f, wave = i % 3 * 0.002f;
                mesh.AddBox(mid + Vector3.Up * (-0.1f + wave), r, Vector3.Up, f, river.Width + 1.4f, 0.04f, length,
                            new Color(170, 150, 110), Surface.Gravel);
                mesh.AddBox(mid + Vector3.Up * (-0.06f + wave), r, Vector3.Up, f, river.Width, 0.04f, length,
                            Water, Surface.Metal);
            }

        foreach (var plant in map.Plants) AddPlant(mesh, plant);
    }

    private static void AddPlant(MeshBuilder mesh, Plant p)
    {
        var random = new Random(p.Seed);
        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
        var root = new Vector3(p.X, TestScene.HeightAt(p.X, p.Z), p.Z);
        float k = p.Scale;

        void Box(Vector3 at, float w, float h, float l, Color c, Surface s) =>
            mesh.AddBox(root + at * k, Vector3.Right, Vector3.Up, Vector3.Forward, w * k, h * k, l * k, c, s);
        void Blob(Vector3 at, Vector3 size, Color c, Surface s) =>
            mesh.AddBlob(root + at * k, size * k, c, s, p.Seed % 100);
        var green = new Color((int)Next(75, 120), (int)Next(125, 165), 50);
        var stone = new Color(135, 132, 125);

        switch (p.Type)
        {
            case PlantType.Travicka:
            case PlantType.Kvetiny:
                Color[] petals = { Color.Red, Color.Yellow, Color.White, Color.Violet };
                for (int i = 0; i < 7; i++)
                {
                    var at = new Vector3(Next(-0.4f, 0.4f), 0, Next(-0.4f, 0.4f));
                    float h = Next(0.2f, 0.5f);
                    Box(at + Vector3.Up * h / 2, 0.04f, h, 0.04f, green, Surface.Leaves);
                    if (p.Type == PlantType.Kvetiny)
                        Box(at + Vector3.Up * h, 0.13f, 0.08f, 0.13f, petals[p.Seed % 4], Surface.Plaster);
                }
                break;
            case PlantType.Ker:
                Blob(new(0, 0.5f, 0), new(0.8f, 0.6f, 0.8f), green, Surface.Leaves);
                break;
            case PlantType.Listnac:
                Box(new(0, 1.4f, 0), 0.35f, 2.8f, 0.35f, new Color(128, 96, 70), Surface.Bark);
                Blob(new(0, 3.5f, 0), new(1.7f, 1.5f, 1.7f), green, Surface.Leaves);
                break;
            case PlantType.Jehlican:
                Box(new(0, 0.8f, 0), 0.3f, 1.6f, 0.3f, new Color(105, 75, 55), Surface.Bark);
                for (int i = 0; i < 4; i++)
                    Blob(new(0, 1.6f + i * 0.9f, 0), new(1.5f - i * 0.33f, 0.6f, 1.5f - i * 0.33f),
                         new Color(45, 95, 55), Surface.Leaves);
                break;
            case PlantType.Kamen:
                Blob(new(0, 0.2f, 0), new(Next(0.4f, 0.8f), 0.4f, Next(0.4f, 0.8f)), stone, Surface.Plaster);
                break;
            case PlantType.Skala:
                for (int i = 0; i < 4; i++)
                    Blob(new(Next(-2, 2), Next(0.5f, 2.5f), Next(-2, 2)), new(2, Next(1.8f, 3.5f), 2), stone, Surface.Plaster);
                break;
            case PlantType.Vodopad:
                for (int i = -1; i <= 1; i++)
                    Blob(new(i * 2.2f, 2, -1), new(1.8f, 3, 1.5f), stone, Surface.Plaster);
                Box(new(0, 2.4f, 0.8f), 1.6f, 4.8f, 0.15f, Water, Surface.Metal);
                Box(new(0, 0.03f, 2.4f), 4, 0.06f, 3, Water, Surface.Metal);
                for (int i = 0; i < 6; i++)
                    Blob(new(Next(-1, 1), 0.15f, Next(0.9f, 1.6f)), new(0.35f, 0.25f, 0.35f), Color.White, Surface.Plaster);
                break;
        }
    }
}
