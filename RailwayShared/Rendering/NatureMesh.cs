using Microsoft.Xna.Framework;
using RailwayShared.Data;
using RailwayShared.Geometry;

namespace RailwayShared.Rendering;

public static class NatureMesh
{
    private static readonly Color Water = new(128, 0, 0);   // pro shader: střed toku

    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        foreach (var river in map.Rivers) AddRiver(mesh, river);

        // drobná vegetace se kreslí jen zblízka
        foreach (var plant in map.Plants) AddPlant(plant.Type <= PlantType.Ker ? mesh.Detail : mesh, plant);
    }

    // hladké koryto: body tahu proložené křivkou (Catmull-Rom)
    private static void AddRiver(MeshBuilder mesh, River river)
    {
        var p = river.Points.Select(TrackPath.ToVector).ToList();
        if (p.Count < 2) return;
        var line = new List<Vector3>();
        for (int i = 0; i + 1 < p.Count; i++)
        {
            Vector3 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Count - 1, i + 2)];
            int steps = Math.Max(2, (int)(Vector3.Distance(b, c) / 2));
            for (int k = 0; k < steps; k++) line.Add(Vector3.CatmullRom(a, b, c, d, (float)k / steps));
        }
        line.Add(p[^1]);

        var random = new Random(line.Count);
        Vector3 Flow(int i) => Vector3.Normalize(line[Math.Min(i + 1, line.Count - 1)] - line[Math.Max(i - 1, 0)]);
        // šířka se lehce mění, ať břehy nejsou jako podle pravítka
        float Half(int i) => river.Width / 2 * (1 + 0.12f * MathF.Sin(i * 0.23f) + 0.07f * MathF.Sin(i * 0.61f));

        void Strip(Surface surface, int i, float from, float to, float y, Color left, Color right)
        {
            SceneVertex V(int n, float side, Color color)
            {
                var flow = Flow(n);
                var across = Vector3.Cross(flow, Vector3.Up);
                var at = line[n] + across * (Half(n) * MathF.Sign(side) + side - MathF.Sign(side));
                at.Y = y;
                return new SceneVertex
                {
                    Position = at, Normal = Vector3.Up, Tangent = flow, Bitangent = across,
                    Uv = new Vector2(at.X, at.Z) / 2.2f, Color = color
                };
            }
            var a = V(i, from, left); var b = V(i, to, right); var c = V(i + 1, to, right); var d = V(i + 1, from, left);
            foreach (var v in new[] { a, b, c, a, c, d }) mesh.AddVertex(surface, v);
        }

        var sand = new Color(178, 160, 118);
        var grass = new Color(110, 125, 65);
        for (int i = 0; i + 1 < line.Count; i++)
        {
            // side: ±1 = hrana vody, větší číslo = o tolik metrů minus 1 dál na břeh
            Strip(Surface.Water, i, -1, 1, -0.055f, new Color(0, 0, 0), new Color(255, 0, 0));
            Strip(Surface.Gravel, i, -2.4f, -0.999f, -0.075f, grass, sand);
            Strip(Surface.Gravel, i, 0.999f, 2.4f, -0.075f, sand, grass);

            if (i % 3 != 0) continue;
            var side = Vector3.Cross(Flow(i), Vector3.Up) * (random.Next(2) == 0 ? -1 : 1);
            var shore = line[i] + side * (Half(i) + 0.3f + (float)random.NextDouble() * 0.8f);
            if (random.Next(3) == 0)
                mesh.Detail.AddBlob(shore, new Vector3(0.5f, 0.3f, 0.45f), new Color(135, 132, 125), Surface.Plaster, i);
            else
                for (int k = 0; k < 6; k++)   // rákos
                {
                    var at = shore + new Vector3((float)random.NextDouble() - 0.5f, 0, (float)random.NextDouble() - 0.5f);
                    float h = 0.6f + (float)random.NextDouble() * 0.7f;
                    mesh.Detail.AddBox(at + Vector3.Up * h / 2, Vector3.Right, Vector3.Up, Vector3.Forward,
                                       0.05f, h, 0.05f, new Color(105, 140, 55), Surface.Leaves);
                }
        }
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
        var darkGreen = new Color((int)Next(40, 70), (int)Next(90, 120), 40);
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
                // keř z několika menších blobů – méně „mlhový“
                Blob(new(0, 0.45f, 0), new(0.7f, 0.5f, 0.7f), green, Surface.Leaves);
                Blob(new(0.25f, 0.55f, 0.15f), new(0.45f, 0.4f, 0.45f), darkGreen, Surface.Leaves);
                Blob(new(-0.2f, 0.5f, -0.2f), new(0.4f, 0.35f, 0.4f), green, Surface.Leaves);
                break;
            case PlantType.Listnac:
                // kmen
                Box(new(0, 1.5f, 0), 0.32f, 3.0f, 0.32f, new Color(118, 88, 62), Surface.Bark);
                // pár větví
                Box(new(0.4f, 2.6f, 0), 0.9f, 0.12f, 0.12f, new Color(110, 80, 55), Surface.Bark);
                Box(new(-0.35f, 3.1f, 0.2f), 0.7f, 0.1f, 0.1f, new Color(110, 80, 55), Surface.Bark);
                // koruna z několika překrývajících se blobů (lépe drží tvar i při fogu)
                Blob(new(0, 3.6f, 0), new(1.5f, 1.3f, 1.5f), green, Surface.Leaves);
                Blob(new(0.55f, 4.2f, 0.3f), new(1.0f, 0.9f, 1.0f), darkGreen, Surface.Leaves);
                Blob(new(-0.45f, 4.0f, -0.25f), new(0.95f, 0.85f, 0.95f), green, Surface.Leaves);
                Blob(new(0.1f, 4.7f, 0), new(0.8f, 0.7f, 0.8f), green, Surface.Leaves);
                break;
            case PlantType.Jehlican:
                Box(new(0, 0.9f, 0), 0.28f, 1.8f, 0.28f, new Color(95, 70, 50), Surface.Bark);
                for (int i = 0; i < 5; i++)
                {
                    float y = 1.5f + i * 0.85f;
                    float r = 1.45f - i * 0.26f;
                    Blob(new(0, y, 0), new(r, 0.55f, r),
                         new Color(40 + i * 3, 90 + i * 2, 50), Surface.Leaves);
                }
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
                Box(new(0, 2.4f, 0.8f), 1.6f, 4.8f, 0.15f, Water, Surface.Water);
                Box(new(0, 0.03f, 2.4f), 4, 0.06f, 3, Water, Surface.Water);
                for (int i = 0; i < 6; i++)
                    Blob(new(Next(-1, 1), 0.15f, Next(0.9f, 1.6f)), new(0.35f, 0.25f, 0.35f), Color.White, Surface.Plaster);
                break;
        }
    }
}
