using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RailwayShared.Data;
using RailwayShared.Rendering;

namespace RailwayShared.Omsi;

public class OmsiSettings
{
    // složka s OMSI 2 (nebo jakákoli složka se .sco objekty)
    public string Folder { get; set; } = "data/scenery";
}

// Texture == null: barva je ve vrcholech. Cutoff > 0: průhledné části textury se vyřízou.
public record ModelPart(Texture2D? Texture, float Cutoff, SceneVertex[] Vertices);

public class OmsiModel
{
    public string Name = "";
    public List<ModelPart> Parts = new();
    public List<string> Warnings = new();
    public float Radius = 1;
}

public static class OmsiLibrary
{
    private static string SettingsPath => ProjectPaths.Resolve("config/omsi.json");
    private static OmsiSettings? _settings;
    private static readonly Dictionary<string, OmsiModel> Models = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Texture2D?> Textures = new(StringComparer.OrdinalIgnoreCase);
    private static List<string>? _files;

    private static OmsiSettings Settings => _settings ??= JsonStore.LoadOrDefault<OmsiSettings>(SettingsPath);

    public static string Folder => Settings.Folder;
    public static string Root => ProjectPaths.Resolve(Settings.Folder);

    // roste po každém znovunačtení, ať renderer ví, že má objekty postavit znovu
    public static int Version { get; private set; }

    public static void SetFolder(string folder)
    {
        Settings.Folder = folder.Trim().Trim('"');
        JsonStore.Save(SettingsPath, Settings);
        Reload();
    }

    public static void Reload()
    {
        // staré textury se uvolní, renderer si objekty postaví znovu
        foreach (var texture in Textures.Values) texture?.Dispose();
        Textures.Clear();
        Models.Clear();
        _files = null;
        Version++;
    }

    // všechny .sco soubory, cesty relativně ke složce OMSI
    public static IReadOnlyList<string> Files
    {
        get
        {
            if (_files != null) return _files;
            _files = new List<string>();
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive
            };
            try
            {
                if (Directory.Exists(Root))
                    _files = Directory.EnumerateFiles(Root, "*.sco", options)
                        .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
                        .Order(StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception ex) { Console.WriteLine(ex.Message); }
            return _files;
        }
    }

    public static OmsiModel Load(GraphicsDevice device, string file)
    {
        if (Models.TryGetValue(file, out var cached)) return cached;
        var model = new OmsiModel { Name = Path.GetFileNameWithoutExtension(file) };
        Models[file] = model;
        try
        {
            var path = Find(Root, file) ?? throw new FileNotFoundException($"chybí {file}");
            var sco = ScoFile.Load(path);
            var folder = Path.GetDirectoryName(path)!;
            if (sco.FriendlyName.Length > 0) model.Name = sco.FriendlyName;

            var parts = new Dictionary<(Texture2D?, float), List<SceneVertex>>();
            List<SceneVertex> Part(Texture2D? texture, float cutoff)
            {
                if (!parts.TryGetValue((texture, cutoff), out var list)) parts[(texture, cutoff)] = list = new();
                return list;
            }

            if (sco.Tree != null) AddTree(device, model, sco.Tree, folder, Part);
            foreach (var mesh in sco.Meshes)
            {
                try { AddMesh(device, model, mesh, folder, Part); }
                catch (Exception ex) { model.Warnings.Add($"{mesh.File}: {ex.Message}"); }
            }

            model.Parts = parts.Where(p => p.Value.Count > 0)
                .Select(p => new ModelPart(p.Key.Item1, p.Key.Item2, p.Value.ToArray())).ToList();
            foreach (var part in model.Parts)
                foreach (var v in part.Vertices)
                    model.Radius = MathF.Max(model.Radius, new Vector2(v.Position.X, v.Position.Z).Length());
            if (model.Parts.Count == 0) model.Warnings.Add("objekt nemá nic k zobrazení");
        }
        catch (Exception ex) { model.Warnings.Add(ex.Message); }

        foreach (var warning in model.Warnings) Console.WriteLine($"{file}: {warning}");
        return model;
    }

    private static void AddMesh(GraphicsDevice device, OmsiModel model, ScoMesh mesh, string folder,
                                Func<Texture2D?, float, List<SceneVertex>> part)
    {
        if (!mesh.File.EndsWith(".o3d", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("umím jen .o3d modely");
        var path = Find(Path.Combine(folder, "model"), mesh.File) ?? Find(folder, mesh.File)
                   ?? throw new FileNotFoundException("model chybí");
        var o3d = O3dFile.Load(path);

        var transform = o3d.Transform;
        transform = MathF.Abs(transform.Determinant()) > 1e-6f ? Matrix.Invert(transform) : Matrix.Identity;
        // OMSI má osu Z dopředu, MonoGame dozadu
        transform *= Matrix.CreateScale(1, 1, -1);

        // materiál z modelu spárovaný s nastavením [matl] ze .sco
        var materials = new (Texture2D? Texture, float Cutoff, Color Color)[o3d.Materials.Count];
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < materials.Length; i++)
        {
            var material = o3d.Materials[i];
            int index = seen.GetValueOrDefault(material.Texture);
            seen[material.Texture] = index + 1;
            int alpha = mesh.Materials.FirstOrDefault(m => m.Index == index &&
                            m.Texture.Equals(material.Texture, StringComparison.OrdinalIgnoreCase))?.Alpha ?? 0;
            var texture = material.Texture.Length > 0 ? Texture(device, model, folder, material.Texture) : null;
            materials[i] = (texture, texture == null ? 0 : alpha switch { 1 => 0.5f, 2 => 0.25f, _ => 0f },
                            material.Texture.Length > 0 ? (texture == null ? Color.LightGray : Color.White) : material.Diffuse);
        }

        foreach (var t in o3d.Triangles)
        {
            if (Math.Max(t.A, Math.Max(t.B, t.C)) >= o3d.Vertices.Length) continue;
            var m = t.Material < materials.Length ? materials[t.Material] : (null, 0f, Color.LightGray);
            var list = part(m.Texture, m.Cutoff);
            foreach (int index in new[] { t.A, t.B, t.C })
            {
                var v = o3d.Vertices[index];
                var normal = Vector3.TransformNormal(v.Normal, transform);
                if (normal.LengthSquared() > 1e-8f) normal.Normalize();
                list.Add(new SceneVertex
                {
                    Position = Vector3.Transform(v.Position, transform), Normal = normal, Uv = v.Uv, Color = m.Color
                });
            }
        }
    }

    // stromy v OMSI nemají model: dvě zkřížené plochy s texturou
    private static void AddTree(GraphicsDevice device, OmsiModel model, ScoTree tree, string folder,
                                Func<Texture2D?, float, List<SceneVertex>> part)
    {
        var texture = Texture(device, model, folder, tree.Texture);
        float height = (tree.MinHeight + tree.MaxHeight) / 2;
        float width = height * (tree.MinRatio + tree.MaxRatio) / 2;
        if (height <= 0) height = 8;
        if (width <= 0) width = height * 0.6f;

        var list = part(texture, texture == null ? 0 : 0.4f);
        foreach (var side in new[] { Vector3.Right, Vector3.Forward })
        {
            var half = side * width / 2;
            void Add(Vector3 p, float u, float v) => list.Add(new SceneVertex
            {
                Position = p, Normal = Vector3.Up, Uv = new Vector2(u, v),
                Color = texture == null ? Color.ForestGreen : Color.White
            });
            var top = Vector3.Up * height;
            Add(-half, 0, 1); Add(half, 1, 1); Add(half + top, 1, 0);
            Add(-half, 0, 1); Add(half + top, 1, 0); Add(-half + top, 0, 0);
        }
    }

    private static Texture2D? Texture(GraphicsDevice device, OmsiModel model, string folder, string name)
    {
        var folders = new[] { Path.Combine(folder, "texture"), folder, Path.Combine(Root, "Texture") };
        var names = new[] { name }.Concat(new[] { ".dds", ".bmp", ".tga", ".jpg", ".png" }
                                          .Select(e => Path.ChangeExtension(name, e)));
        var path = folders.SelectMany(f => names.Select(n => Find(f, n))).FirstOrDefault(p => p != null);
        if (path == null) { model.Warnings.Add($"chybí textura {name}"); return null; }

        if (Textures.TryGetValue(path, out var texture)) return texture;
        try { texture = OmsiTextures.Load(device, path); }
        catch (Exception ex) { model.Warnings.Add($"{name}: {ex.Message}"); }
        return Textures[path] = texture;
    }

    // hledání souboru bez ohledu na velikost písmen a druh lomítek
    private static string? Find(string folder, string relative)
    {
        if (relative.Length == 0) return null;
        var parts = relative.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        var direct = Path.Combine(parts.Prepend(folder).ToArray());
        if (File.Exists(direct)) return direct;

        var current = folder;
        foreach (var part in parts)
        {
            if (!Directory.Exists(current)) return null;
            if (part == "..") { current = Path.GetDirectoryName(Path.GetFullPath(current)) ?? current; continue; }
            var next = Directory.EnumerateFileSystemEntries(current)
                .FirstOrDefault(e => Path.GetFileName(e).Equals(part, StringComparison.OrdinalIgnoreCase));
            if (next == null) return null;
            current = next;
        }
        return File.Exists(current) ? current : null;
    }
}
