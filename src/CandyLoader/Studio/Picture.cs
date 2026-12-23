using UnityEngine;

namespace CandyLoader;

/// <summary>
/// Draws a texture in OnGUI, tinted by GUI.color. GUI.DrawTexture cannot be used: this game's IL2CPP build
/// stripped it, and the interop member that is left only throws NotSupportedException. A style background is
/// drawn by the same engine code as every button and box, which is always present.
/// </summary>
internal static class Picture
{
    // Keyed by the native object. The entry holds the texture too, so its address cannot be reused meanwhile.
    private static readonly Dictionary<IntPtr, (Texture2D Texture, GUIStyle Style)> Styles = new();

    internal static void Draw(Rect area, Texture2D texture)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (!Styles.TryGetValue(texture.Pointer, out var entry))
        {
            var style = new GUIStyle();
            style.normal.background = texture;
            Styles[texture.Pointer] = entry = (texture, style);
        }
        var old = GUI.backgroundColor;
        GUI.backgroundColor = Color.white; // the engine multiplies it into GUI.color
        try { entry.Style.Draw(area, false, false, false, false); }
        finally { GUI.backgroundColor = old; }
    }

    /// <summary>Forgets every style. Call when textures are destroyed; the next Draw builds what it needs.</summary>
    internal static void Clear() => Styles.Clear();
}
