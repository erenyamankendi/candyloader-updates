#if CANDY_ART
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>
/// The phone app's pictures and fonts, loaded once and kept for the whole run (about 2 MB). Every shape and icon
/// is cut from one small white atlas and tinted, so a page draws in very few batches.
/// </summary>
internal static class PhoneArt
{
    private const int AtlasHeight = 256;
    private static Texture2D? _atlas;
    private static Sprite? _tile, _gold, _emerald;
    private static Font? _font, _heavy;

    internal static Sprite Round = null!, Solid = null!, Check = null!, Minus = null!, Dashes = null!, Holes = null!;
    internal static readonly Sprite[] Icons = new Sprite[6];
    internal const float RoundBorder = 64f;

    internal static Sprite Tile => _tile ??= Whole("Tile.png");
    internal static Sprite Gold => _gold ??= Whole("Gold.png");
    internal static Sprite Emerald => _emerald ??= Whole("Emerald.png");
    internal static Font Regular => _font ??= OsFont("Arial");
    internal static Font Heavy => _heavy ??= OsFont("Arial Black", "Arial");

    /// <summary>Throws when a picture is missing or cannot be read; the phone app is then not attached.</summary>
    internal static void Load()
    {
        if (_atlas != null) return;
        var atlas = Texture("Atlas.png");
        Round = Cut(atlas, 0, 0, 128, 128, RoundBorder - 1);
        Solid = Cut(atlas, 48, 48, 32, 32);
        // In the order of the pages; the guide's icon came later and stands at the atlas's end.
        float[] at = { 174, 294, 414, 880, 534, 654 };
        for (int i = 0; i < Icons.Length; i++) Icons[i] = Cut(atlas, at[i], i == 3 ? 140 : 14, 100, 100);
        Check = Cut(atlas, 780, 24, 80, 80);
        Minus = Cut(atlas, 880, 24, 80, 80);
        Dashes = Cut(atlas, 8, 150, 810, 18);
        Holes = Cut(atlas, 8, 190, 828, 36);
        _ = Tile;
        _ = Regular;
        _atlas = atlas;
    }

    private static Sprite Cut(Texture2D texture, float x, float y, float w, float h, float border = 0)
    {
        var sprite = Sprite.Create(texture, new Rect(x, AtlasHeight - y - h, w, h), new Vector2(.5f, .5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }

    private static Sprite Whole(string name)
    {
        var texture = Texture(name);
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f, 0,
            SpriteMeshType.FullRect, Vector4.zero);
        sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return sprite;
    }

    private static Texture2D Texture(string name)
    {
        using var src = typeof(PhoneArt).Assembly.GetManifestResourceStream("CandyPhone." + name)
            ?? throw new InvalidDataException("Missing phone picture: " + name);
        using var copy = new MemoryStream();
        src.CopyTo(copy);
        var texture = new Texture2D(2, 2) { hideFlags = HideFlags.DontUnloadUnusedAsset };
        if (!ImageConversion.LoadImage(texture, new Il2CppStructArray<byte>(copy.ToArray()), true))
        {
            UnityEngine.Object.Destroy(texture);
            throw new InvalidDataException(name);
        }
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Trilinear;
        return texture;
    }

    // Font.CreateDynamicFontFromOSFont needs a constructor that this IL2CPP build has stripped, so the font is made
    // the way that constructor does it: an empty object handed to the engine's own call.
    private static Font OsFont(params string[] names)
    {
        Font? font = null;
        try
        {
            var made = new Font(IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<Font>.NativeClassPtr));
            Font.Internal_CreateDynamicFont(made, new Il2CppStringArray(names), 32);
            font = made;
        }
        catch (Exception e) { Net.NetRuntime.ErrorOnce("telefon yazı tipi", e); }
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) throw new InvalidOperationException("no font for the phone app");
        font.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return font;
    }
}
#endif
