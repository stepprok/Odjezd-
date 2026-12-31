using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Omsi;

namespace RailwayShared.Rendering;

public record ObjectInstance(string File, Vector3 Position, float Rotation, float Scale);

// Postavené OMSI objekty: sloučené podle textury a čtverce 200 x 200 m.
public class ObjectLayer
{
    public record Batch(Texture2D? Texture, float Cutoff, VertexBuffer Buffer, BoundingBox Box);

    private readonly GraphicsDevice _device;
    private List<ObjectInstance> _instances = new();
    private int _version = -1;

    public List<Batch> Batches { get; } = new();

    public ObjectLayer(GraphicsDevice device) => _device = device;

    public void Update(List<ObjectInstance> instances)
    {
        // buffery se staví jen při změně objektů
        if (_version == OmsiLibrary.Version && _instances.SequenceEqual(instances)) return;
        _version = OmsiLibrary.Version;
        _instances = instances.ToList();
        foreach (var batch in Batches) batch.Buffer.Dispose();
        Batches.Clear();

        var groups = new Dictionary<(Texture2D?, float, int, int), List<SceneVertex>>();
        foreach (var instance in _instances)
        {
            var model = OmsiLibrary.Load(_device, instance.File);
            var rotation = Matrix.CreateRotationY(MathHelper.ToRadians(instance.Rotation));
            var world = Matrix.CreateScale(instance.Scale) * rotation * Matrix.CreateTranslation(instance.Position);
            int cx = (int)MathF.Floor(instance.Position.X / 200), cz = (int)MathF.Floor(instance.Position.Z / 200);

            foreach (var part in model.Parts)
            {
                var key = (part.Texture, part.Cutoff, cx, cz);
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new();
                foreach (var source in part.Vertices)
                {
                    var v = source;
                    v.Position = Vector3.Transform(v.Position, world);
                    v.Normal = Vector3.TransformNormal(v.Normal, rotation);
                    list.Add(v);
                }
            }
        }

        foreach (var ((texture, cutoff, _, _), list) in groups)
        {
            var data = list.ToArray();
            var buffer = new VertexBuffer(_device, SceneVertex.Declaration, data.Length, BufferUsage.WriteOnly);
            buffer.SetData(data);
            Batches.Add(new Batch(texture, cutoff, buffer, BoundingBox.CreateFromPoints(data.Select(v => v.Position))));
        }
    }
}
