using System.Text;
using Microsoft.Xna.Framework;
using RailwayShared.Data;

namespace RailwayShared.Rendering;

public static class StructureMesh
{
    private const string Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-/";
    private static readonly string[] Font =
    ("25755 65656 34443 65556 74647 74644 34553 55755 72227 11152 55655 44447 57755 65555 25552 65644 25563 65655 34216 72222 " +
     "55557 55552 55775 55255 55222 71247 75557 26227 71747 71317 55711 74717 74757 71111 75757 75717 00700 11244").Split(' ');

    // pět řádků znaku po třech bitech (i pro nápisy na vozech)
    internal static int[]? Glyph(char c)
    {
        int i = Chars.IndexOf(char.ToUpperInvariant(c));
        return i < 0 ? null : Font[i].Select(row => row - '0').ToArray();
    }

    public static void Add(MeshBuilder mesh, TrackMap map)
    {
        foreach (var s in map.Structures)
        {
            var f = new Vector3(s.DirX, 0, s.DirZ);
            var r = Vector3.Cross(-f, Vector3.Up);   // doprava z pohledu diváka
            var at = new Vector3(s.X, TestScene.HeightAt(s.X, s.Z), s.Z);
            void Box(float x, float y, float z, float w, float h, float l, Color c, Surface m = Surface.Plaster) =>
                mesh.AddBox(at + r * x + Vector3.Up * y + f * z, r, Vector3.Up, f, w, h, l, c, m);

            if (s.Type == StructureType.Budka)
            {
                Box(0, 1.9f, -1, 4, 2.4f, 0.15f, new Color(200, 190, 160), Surface.Wood);
                foreach (float x in new[] { -1.95f, 1.95f }) Box(x, 1.9f, -0.3f, 0.12f, 2.4f, 1.5f, new Color(120, 90, 60), Surface.Wood);
                Box(0, 3.2f, -0.2f, 4.5f, 0.2f, 2.2f, new Color(160, 55, 45), Surface.Roof);
                Box(0, 1.1f, -0.7f, 3, 0.12f, 0.5f, new Color(100, 70, 45), Surface.Wood);
                Box(0, 0.35f, -0.3f, 4.2f, 0.7f, 1.8f, Color.Gray);
            }
            else if (s.Type == StructureType.Budova)
            {
                Box(0, 3.5f, 0, 18, 7, 8, new Color(225, 196, 130));
                Box(0, 0.5f, 0, 18.3f, 1, 8.3f, new Color(120, 110, 100));
                Box(0, 7.3f, 0, 19, 0.6f, 9, new Color(150, 55, 45), Surface.Roof);
                Box(0, 7.9f, 0, 18, 0.6f, 6, new Color(150, 55, 45), Surface.Roof);
                Box(0, 8.5f, 0, 17, 0.6f, 3, new Color(150, 55, 45), Surface.Roof);
                for (int x = -7; x <= 7; x += 2)
                    foreach (float y in new[] { 2.2f, 5.2f })
                    {
                        bool door = x == -1 && y < 3 || x == 1 && y < 3;
                        Box(x, door ? 1.6f : y, 4.05f, 1.2f, door ? 2.8f : 1.7f, 0.1f, door ? new Color(100, 60, 40) : new Color(60, 85, 115), Surface.Metal);
                    }
                Sign(Box, s.Text, 3.8f, 4.1f);
            }
            else
            {
                float half = MathF.Max(1.5f, s.Text.Length * 0.24f);
                foreach (float x in new[] { -half, half }) Box(x, 1.5f, 0, 0.12f, 3, 0.12f, Color.Gray, Surface.Metal);
                Sign(Box, s.Text, 2.8f, 0.06f);
                Sign((x, y, z, w, h, l, c, m) => Box(-x, y, -z, w, h, l, c, m), s.Text, 2.8f, 0.06f);
            }
        }
    }

    private static void Sign(Action<float, float, float, float, float, float, Color, Surface> box, string text, float y, float z)
    {
        const float P = 0.11f;
        float x0 = -(text.Length * 4 - 1) * P / 2;
        box(0, y, z - 0.03f, text.Length * 4 * P + 0.4f, 0.95f, 0.04f, new Color(25, 55, 140), Surface.Plaster);
        for (int i = 0; i < text.Length; i++)
        {
            var parts = text[i].ToString().Normalize(NormalizationForm.FormD);
            int glyph = Chars.IndexOf(char.ToUpperInvariant(parts[0]));
            if (glyph < 0) continue;
            for (int row = 0; row < 5; row++)
                for (int col = 0; col < 3; col++)
                    if (((Font[glyph][row] - '0') & (4 >> col)) != 0)
                        box(x0 + (i * 4 + col) * P, y + (2 - row) * P, z, P, P, 0.03f, Color.White, Surface.Plaster);
            if (parts.Length > 1)   // háček / čárka
                box(x0 + (i * 4 + 1.5f) * P, y + 3.4f * P, z, P, P * 0.6f, 0.03f, Color.White, Surface.Plaster);
        }
    }
}
