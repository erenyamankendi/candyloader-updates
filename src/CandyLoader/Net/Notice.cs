using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.UI;
using UnityEngine;

namespace CandyLoader.Net;

/// <summary>The game's own notification box.</summary>
internal static class Notice
{
    private const float Seconds = 8f;

    /// <summary>False when the box cannot be used now; the phone's badge and card still tell.</summary>
    public static bool Show(string title, string text)
    {
        try
        {
            if (!Singleton<NotificationsManager>.InstanceExists) return false;
            Sprite? icon = null;
#if CANDY_ART
            icon = Phone.PhoneArt.Tile;
#endif
            Singleton<NotificationsManager>.Instance.SendNotification(Plain(title), Plain(text), icon, Seconds, true);
            return true;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("bildirim", e);
            return false;
        }
    }

    /// <summary>The box reads tags such as size and color; another player's text must not use them.</summary>
    private static string Plain(string text) => NetRuntime.Clean(text).Replace('<', '‹').Replace('>', '›');
}
