using System.Reflection;
using HarmonyLib;
using Il2CppScheduleOne.Persistence;
using MelonLoader;

namespace CandyLoader.Net;

/// <summary>
/// A prefix on the game's LoadManager.ExitToMenu (every overload), the way this player leaves a world on its own
/// request. It clears host approvals and distinguishes voluntary guest exits from a lost connection.
/// Applied by hand so failures are logged once and do not interrupt the game.
/// </summary>
internal static class LeaveGuard
{
    public static void Apply()
    {
        try
        {
            var prefix = AccessTools.Method(typeof(LeaveGuard), nameof(Prefix))
                ?? throw new MissingMethodException(nameof(LeaveGuard), nameof(Prefix));
            int patched = 0;
            foreach (var method in typeof(LoadManager).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (method.Name != nameof(LoadManager.ExitToMenu)) continue;
                Melon<CandyLoaderMod>.Instance.HarmonyInstance.Patch(method, prefix: new HarmonyMethod(prefix));
                patched++;
            }
            if (patched == 0) throw new MissingMethodException(nameof(LoadManager), nameof(LoadManager.ExitToMenu));
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("ayrılma kancası", e);
        }
    }

    private static void Prefix()
    {
        try
        {
            NetRuntime.LeavingToMenu();
            IpGate.JoinRoutineLeft();
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("ayrılma kararı", e);
        }
    }
}
