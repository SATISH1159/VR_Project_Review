using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Generates the 9-sliced sprites used by the glass scoreboard:
/// a rounded frame with a soft outer/inner glow, and a matching rounded fill.
/// Both are white so the Image colour tints them.
/// </summary>
public static class UIGlowSpriteGenerator
{
    private const string Folder = "Assets/Textures/UI";
    private const int Size = 128;
    private const float Pad = 20f;      // room for the glow outside the shape
    private const float Radius = 26f;   // corner radius of the shape
    private const float Stroke = 1.6f;  // half-width of the bright line
    private const float GlowFalloff = 6f;

    [MenuItem("Tools/UI/Generate Glow Sprites")]
    public static void Generate()
    {
        Directory.CreateDirectory(Folder);
        Write("GlowFrame", (d) =>
        {
            float line = Mathf.Clamp01(1f - (Mathf.Abs(d) - Stroke));
            float glow = 0.55f * Mathf.Exp(-Mathf.Abs(d) / GlowFalloff);
            return Mathf.Max(line, glow);
        });
        Write("GlowFill", (d) => Mathf.Clamp01(0.5f - d));
        AssetDatabase.Refresh();
    }

    private static void Write(string name, System.Func<float, float> alphaFromDistance)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        float half = Size * 0.5f;
        float boxHalf = half - Pad;
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            // Signed distance to a rounded rectangle centred in the texture
            float px = Mathf.Abs(x + 0.5f - half) - (boxHalf - Radius);
            float py = Mathf.Abs(y + 0.5f - half) - (boxHalf - Radius);
            float outside = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude;
            float d = outside + Mathf.Min(Mathf.Max(px, py), 0f) - Radius;
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, alphaFromDistance(d)));
        }
        tex.Apply();

        string path = Folder + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        int border = Mathf.CeilToInt(Pad + Radius);
        importer.spriteBorder = new Vector4(border, border, border, border);
        importer.SaveAndReimport();
    }
}
