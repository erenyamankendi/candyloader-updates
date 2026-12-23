using CandyLoader.Logic;
using Il2CppFishNet;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Map;
using MelonLoader;

namespace CandyLoader;

/// <summary>Moves the in-game clock to the casino's opening time (host or single player only).</summary>
internal static class GameClock
{
    private const int FallbackOpenTime = 1800;
    private static bool _zonesLogged;

    /// <summary>Returns a Turkish status line for the panel. Never throws.</summary>
    public static string SkipToCasinoOpening(out bool isError)
    {
        isError = true;
        try
        {
            if (InstanceFinder.IsClientOnly)
                return "Başkasının oyunundasın: saati yalnızca sunucu değiştirebilir.";
            if (!NetworkSingleton<TimeManager>.InstanceExists)
                return "Bir kayıt yüklenince saat buradan değiştirilebilir.";

            var time = NetworkSingleton<TimeManager>.Instance;
            bool found = TryFindCasinoHours(out int open, out int close);
            if (!found)
            {
                open = FallbackOpenTime;
                close = -1;
            }

            if (found && time.IsCurrentTimeWithinRange(open, close))
            {
                isError = false;
                return $"Kumarhane zaten açık ({ClockText.Format(open)} - {ClockText.Format(close)}).";
            }

            time.SetTime(open);
            Melon<CandyLoaderMod>.Logger.Msg($"Saat {ClockText.Format(open)} yapıldı (kumarhane saatleri {(found ? "bulundu" : "bulunamadı, varsayılan kullanıldı")}).");
            isError = false;
            return found
                ? $"Saat {ClockText.Format(open)} yapıldı, kumarhane açılıyor."
                : $"Kumarhanenin saatleri bulunamadı, saat {ClockText.Format(open)} yapıldı.";
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Error("Saat değiştirilemedi: " + e);
            return "Saat değiştirilemedi, ayrıntı günlükte.";
        }
    }

    private static bool TryFindCasinoHours(out int open, out int close)
    {
        open = close = 0;
        var zones = UnityEngine.Object.FindObjectsOfType<TimedAccessZone>(true);
        bool found = false;
        foreach (var zone in zones)
        {
            string path = PathOf(zone.transform);
            if (!_zonesLogged)
                Melon<CandyLoaderMod>.Logger.Msg($"Saatli kapı: {path} ({ClockText.Format(zone.OpenTime)} - {ClockText.Format(zone.CloseTime)})");
            if (!found && path.IndexOf("casino", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                open = zone.OpenTime;
                close = zone.CloseTime;
                found = true;
            }
        }
        _zonesLogged = true;
        return found;
    }

    private static string PathOf(UnityEngine.Transform t)
    {
        string path = t.name;
        for (var p = t.parent; p != null; p = p.parent)
            path = p.name + "/" + path;
        return path;
    }
}
