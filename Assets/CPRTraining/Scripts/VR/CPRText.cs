using TMPro;
using UnityEngine;

/// <summary>
/// Sharp UI text for VR. TextMeshPro draws glyphs as signed distance fields, so edges stay
/// crisp at any size and distance, unlike legacy UI Text, which is a bitmap that turns soft
/// on world-space canvases. This subclass keeps the legacy Text setters the project uses
/// (TextAnchor alignment, FontStyle, supportRichText, a line-spacing multiplier), so code
/// written for UI Text works unchanged. The font is TMP's default (Liberation Sans, which has
/// Arial's metrics, so layouts keep their size).
/// </summary>
public class CPRText : TextMeshProUGUI
{
    private TextAnchor legacyAlignment = TextAnchor.UpperLeft;
    private FontStyle legacyStyle = FontStyle.Normal;
    private float legacyLineSpacing = 1f;

    /// <summary>Legacy-style alignment (maps to TextMeshPro alignment).</summary>
    public new TextAnchor alignment
    {
        get => legacyAlignment;
        set { legacyAlignment = value; base.alignment = Map(value); }
    }

    /// <summary>Legacy-style font style.</summary>
    public new FontStyle fontStyle
    {
        get => legacyStyle;
        set
        {
            legacyStyle = value;
            base.fontStyle = value == FontStyle.Bold ? FontStyles.Bold
                           : value == FontStyle.Italic ? FontStyles.Italic
                           : value == FontStyle.BoldAndItalic ? FontStyles.Bold | FontStyles.Italic
                           : FontStyles.Normal;
        }
    }

    public bool supportRichText { get => richText; set => richText = value; }

    /// <summary>Legacy-style line spacing multiplier (1 = normal).</summary>
    public new float lineSpacing
    {
        get => legacyLineSpacing;
        set { legacyLineSpacing = value; base.lineSpacing = (value - 1f) * 100f; }
    }

    private static TextAlignmentOptions Map(TextAnchor a)
    {
        switch (a)
        {
            case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
            case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
            case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
            case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
            default: return TextAlignmentOptions.BottomRight;
        }
    }

    /// <summary>
    /// Makes this text draw on top of the scene (no depth test), sharing one material per font
    /// so all on-top text still batches together.
    /// </summary>
    public static void DrawOnTop(TMP_Text text)
    {
        Material src = text.fontSharedMaterial;
        if (src == null) return;
        if (!onTopMaterials.TryGetValue(src, out Material m) || m == null)
        {
            m = new Material(src) { name = src.name + " (On Top)" };
            m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            onTopMaterials[src] = m;
        }
        text.fontSharedMaterial = m;
    }

    private static readonly System.Collections.Generic.Dictionary<Material, Material> onTopMaterials =
        new System.Collections.Generic.Dictionary<Material, Material>();
}
