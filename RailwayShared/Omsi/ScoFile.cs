using System.Globalization;
using System.Text;

namespace RailwayShared.Omsi;

public class ScoMaterial
{
    public string Texture = "";
    public int Index;      // kolikátý materiál se stejnou texturou
    public int Alpha;      // [matl_alpha]: 0 neprůhledné, 1 výřez, 2 průhledné
}

public class ScoMesh
{
    public string File = "";
    public List<ScoMaterial> Materials = new();
}

public record ScoTree(string Texture, float MinHeight, float MaxHeight, float MinRatio, float MaxRatio);

// Textový popis objektu z OMSI 2. Čte jen to, co je potřeba pro vzhled;
// skripty, kolize, světla a zvuky se přeskakují.
public class ScoFile
{
    public string FriendlyName = "";
    public List<ScoMesh> Meshes = new();
    public ScoTree? Tree;

    public static Encoding Encoding
    {
        get
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return System.Text.Encoding.GetEncoding(1252);
        }
    }

    public static ScoFile Load(string path) => Parse(System.IO.File.ReadAllLines(path, Encoding));

    public static ScoFile Parse(string[] lines)
    {
        var result = new ScoFile();
        var common = new List<ScoMesh>();                     // meshe před prvním [LOD]
        var lods = new List<(float Value, List<ScoMesh> Meshes)>();
        var current = common;
        ScoMesh? mesh = null;
        ScoMaterial? material = null;

        for (int i = 0; i < lines.Length; i++)
        {
            string Param(int n) => i + n < lines.Length ? lines[i + n].Trim() : "";
            float Number(int n) =>
                float.TryParse(Param(n).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

            switch (lines[i].Trim().ToLowerInvariant())
            {
                case "[friendlyname]":
                    result.FriendlyName = Param(1);
                    break;
                case "[lod]":
                    current = new List<ScoMesh>();
                    lods.Add((Number(1), current));
                    mesh = null; material = null;
                    break;
                case "[mesh]":
                    mesh = new ScoMesh { File = Param(1) };
                    material = null;
                    current.Add(mesh);
                    break;
                case "[matl]":
                case "[matl_change]":
                    if (mesh == null) break;
                    int.TryParse(Param(2), out int index);
                    material = mesh.Materials.FirstOrDefault(m => m.Index == index &&
                                   m.Texture.Equals(Param(1), StringComparison.OrdinalIgnoreCase));
                    if (material == null)
                        mesh.Materials.Add(material = new ScoMaterial { Texture = Param(1), Index = index });
                    break;
                case "[matl_alpha]":
                    if (material != null && int.TryParse(Param(1), out int alpha)) material.Alpha = alpha;
                    break;
                case "[tree]":
                    result.Tree = new ScoTree(Param(1), Number(2), Number(3), Number(4), Number(5));
                    break;
            }
        }

        // nejpodrobnější úroveň má nejvyšší hodnotu [LOD]
        result.Meshes.AddRange(common);
        if (lods.Count > 0) result.Meshes.AddRange(lods.MaxBy(l => l.Value).Meshes);
        return result;
    }
}
