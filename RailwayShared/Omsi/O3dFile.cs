using Microsoft.Xna.Framework;

namespace RailwayShared.Omsi;

public record struct O3dVertex(Vector3 Position, Vector3 Normal, Vector2 Uv);
public record struct O3dTriangle(int A, int B, int C, int Material);
public record O3dMaterial(Color Diffuse, string Texture);

// Binární model z OMSI 2 (.o3d). Zašifrované modely se nečtou.
public class O3dFile
{
    public O3dVertex[] Vertices = Array.Empty<O3dVertex>();
    public O3dTriangle[] Triangles = Array.Empty<O3dTriangle>();
    public List<O3dMaterial> Materials = new();
    public Matrix Transform = Matrix.Identity;

    public static O3dFile Load(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        var stream = reader.BaseStream;
        if (stream.Length < 3 || reader.ReadByte() != 0x84 || reader.ReadByte() != 0x19)
            throw new InvalidDataException("není to .o3d soubor");

        int version = reader.ReadByte();
        bool longHeader = version > 3, longIndices = false;
        if (longHeader)
        {
            longIndices = (reader.ReadByte() & 1) != 0;
            if (reader.ReadUInt32() != 0xFFFFFFFF)
                throw new InvalidDataException("model je zašifrovaný autorem, nejde načíst");
        }

        var result = new O3dFile();
        int Count(int itemSize)
        {
            long count = longHeader ? reader.ReadUInt32() : reader.ReadUInt16();
            if (count * itemSize > stream.Length - stream.Position) throw new InvalidDataException("poškozený soubor");
            return (int)count;
        }
        Vector3 ReadVector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        while (stream.Position < stream.Length - 1)
        {
            byte section = reader.ReadByte();
            if (section == 0x17)        // vrcholy
            {
                result.Vertices = new O3dVertex[Count(32)];
                for (int i = 0; i < result.Vertices.Length; i++)
                    result.Vertices[i] = new O3dVertex(ReadVector(), ReadVector(),
                                                       new Vector2(reader.ReadSingle(), reader.ReadSingle()));
            }
            else if (section == 0x49)   // trojúhelníky
            {
                result.Triangles = new O3dTriangle[Count(longIndices ? 14 : 8)];
                int Index() => longIndices ? (int)reader.ReadUInt32() : reader.ReadUInt16();
                for (int i = 0; i < result.Triangles.Length; i++)
                    result.Triangles[i] = new O3dTriangle(Index(), Index(), Index(), reader.ReadUInt16());
            }
            else if (section == 0x26)   // materiály (počet je vždy 16bitový)
            {
                int count = reader.ReadUInt16();
                for (int i = 0; i < count; i++)
                {
                    var f = new float[11];
                    for (int k = 0; k < f.Length; k++) f[k] = reader.ReadSingle();
                    var name = ScoFile.Encoding.GetString(reader.ReadBytes(reader.ReadByte())).TrimEnd('\0');
                    result.Materials.Add(new O3dMaterial(new Color(f[0], f[1], f[2]), name));
                }
            }
            else if (section == 0x54)   // kosti: jen přeskočit
            {
                int count = Count(3);
                for (int i = 0; i < count; i++)
                {
                    reader.ReadBytes(reader.ReadByte());
                    int weights = reader.ReadUInt16();
                    reader.ReadBytes(weights * (longIndices ? 8 : 6));
                }
            }
            else if (section == 0x79)   // transformace
            {
                var m = new float[16];
                for (int k = 0; k < m.Length; k++) m[k] = reader.ReadSingle();
                result.Transform = new Matrix(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7],
                                              m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);
            }
            else break;                 // neznámá sekce, dál se číst nedá
        }
        return result;
    }
}
