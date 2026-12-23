using CandyLoader.Logic;
using MelonLoader;

namespace CandyLoader;

internal static class BetSettings
{
    private static MelonPreferences_Category? _category;
    private static MelonPreferences_Entry<bool>? _useCustom;
    private static MelonPreferences_Entry<int>? _lowest;
    private static MelonPreferences_Entry<int>? _highest;

    public static bool UseCustom
    {
        get => _useCustom?.Value ?? false;
        private set { if (_useCustom != null) _useCustom.Value = value; }
    }

    public static int Lowest
    {
        get => _lowest?.Value ?? 0;
        set { if (_lowest != null) _lowest.Value = value; }
    }

    public static int Highest
    {
        get => _highest?.Value ?? 0;
        set { if (_highest != null) _highest.Value = value; }
    }

    public static void Init()
    {
        _category = MelonPreferences.CreateCategory("CandyLoader", "CandyLoader");
        _useCustom = _category.CreateEntry("SlotUseCustom", false);
        _lowest = _category.CreateEntry("SlotLowest", 0);
        _highest = _category.CreateEntry("SlotHighest", 0);

        if (UseCustom && BetLadder.Validate(Lowest, Highest) != null)
        {
            Melon<CandyLoaderMod>.Logger.Warning("Ayar dosyasındaki bahis değerleri geçersiz, oyunun varsayılan listesi kullanılacak.");
            UseCustom = false;
        }
    }

    /// <summary>Validates and stores the range. Returns an error message, or null on success.</summary>
    public static string? Save(int lowest, int highest)
    {
        string? error = BetLadder.Validate(lowest, highest);
        if (error != null)
            return error;

        Lowest = lowest;
        Highest = highest;
        UseCustom = true;
        MelonPreferences.Save();
        return null;
    }

    public static void ResetToGame()
    {
        UseCustom = false;
        MelonPreferences.Save();
    }
}
