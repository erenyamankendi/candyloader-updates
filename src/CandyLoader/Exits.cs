using CandyLoader.Net;
using Il2CppScheduleOne;

namespace CandyLoader;

/// <summary>
/// Puts CandyLoader's screens into the game's own Esc order. Without this the pause menu also takes the key, and
/// closing it locks the mouse under a screen that is still open. Higher priorities are asked first; the game's phone
/// apps have 1, the phone itself 0 and the pause menu comes last.
/// </summary>
internal static class Exits
{
    private const int WindowPriority = 200, PhonePriority = 100;
    private static GameInput.ExitDelegate? _window, _phone;

    /// <summary>True when a window used the key and must keep it from everyone else.</summary>
    internal static Func<bool> Window = () => false;
    internal static Func<bool> PhoneApp = () => false;

    /// <summary>After every scene load: the game empties its list with some scenes. Never listed twice.</summary>
    internal static void Register()
    {
        try
        {
            // Kept in fields: the game's list holds only the native side.
            _window ??= (GameInput.ExitDelegate)(Action<ExitAction>)(a => Ask(a, Window, primaryOnly: true));
            _phone ??= (GameInput.ExitDelegate)(Action<ExitAction>)(a => Ask(a, PhoneApp, primaryOnly: false));
            GameInput.DeregisterExitListener(_window);
            GameInput.DeregisterExitListener(_phone);
            GameInput.RegisterExitListener(_window, WindowPriority);
            GameInput.RegisterExitListener(_phone, PhonePriority);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("Esc sırası", e);
        }
    }

    private static void Ask(ExitAction action, Func<bool> screen, bool primaryOnly)
    {
        try
        {
            if (action == null || action.Used || primaryOnly && action.Type != ExitType.Primary) return;
            if (screen()) action.Use();
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("Esc", e);
        }
    }
}
