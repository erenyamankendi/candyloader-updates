using MelonLoader;

namespace CandyLoader.Net;

/// <summary>CandyNet preferences in the [CandyLoader] category. None is shown in the panel.</summary>
internal static class NetSettings
{
    private const int DefaultIpPort = 27777;

    private static MelonPreferences_Entry<bool>? _testJoinOnly;
    private static MelonPreferences_Entry<int>? _ipPort;
    private static MelonPreferences_Entry<bool>? _trace;

    /// <summary>Diagnostic switch: logs every CandyNet channel step (sizes only, never content). Only set from the cfg file.</summary>
    public static bool Trace => _trace?.Value ?? false;
    private static bool _badPortLogged;

    /// <summary>
    /// Test switch that makes this copy behave like a guest without the mod: CandyNet's channel passes everything
    /// to the game's own code and no session (so no Hello) is started. Only set from the cfg file.
    /// </summary>
    public static bool TestJoinOnly => _testJoinOnly?.Value ?? false;

    /// <summary>Port of the IP gate. A value outside 1..65535 in the cfg falls back to the default.</summary>
    public static ushort IpPort
    {
        get
        {
            int value = _ipPort?.Value ?? DefaultIpPort;
            if (value >= 1 && value <= ushort.MaxValue)
                return (ushort)value;
            if (!_badPortLogged)
            {
                _badPortLogged = true;
                Melon<CandyLoaderMod>.Logger.Warning($"NetIpPort geçersiz ({value}), {DefaultIpPort} kullanılacak.");
            }
            return DefaultIpPort;
        }
    }

    public static void Init()
    {
        var category = MelonPreferences.GetCategory("CandyLoader") ?? MelonPreferences.CreateCategory("CandyLoader", "CandyLoader");
        _testJoinOnly = category.CreateEntry("NetTestJoinOnly", false);
        _ipPort = category.CreateEntry("NetIpPort", DefaultIpPort);
        _trace = category.CreateEntry("NetTrace", false);
    }
}
