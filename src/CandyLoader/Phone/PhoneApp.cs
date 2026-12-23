using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
#if CANDY_ART
using Il2CppScheduleOne;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Phone;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using GamePhone = Il2CppScheduleOne.UI.Phone.Phone;
#endif

namespace CandyLoader.Phone;

/// <summary>
/// CandyLoader as an app on the game's own phone. It opens and closes in the same steps as the game's apps, so the
/// phone, the mouse and Esc keep working as they do there. Works only while its page is on screen. When the phone
/// cannot be extended, Toggle says so and F8 falls back to the old window.
/// </summary>
internal static class PhoneApp
{
#if CANDY_ART
    private const double Poll = .25;       // how often an open page looks for news
    private const double Settle = 1;       // the game's own apps make their icons first
    private const int MaxTries = 3;
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

    private static GameObject? _root, _icon, _badge;
    private static Text? _badgeText;
    private static Ui? _ui;
    private static Il2CppSystem.Action? _closeApps;
    private static bool _open, _attached;
    private static double _next, _attachAt;
    private static int _tries;
    private static HashSet<string>? _knownUsers; // null until this session's list was read once
    private static int _usersRevision = -1;
    private static int _news;
    private static (Action Run, double From, double Until)? _afterClose;

    internal static double Now => Clock.Elapsed.TotalSeconds;
    internal static readonly PhonePages Pages = new();

    private static bool Alive => _attached && _root != null;

    /// <summary>The app is what the player sees now.</summary>
    internal static bool Showing
    {
        get
        {
            if (!_open || !Alive || !Singleton<GameplayMenu>.InstanceExists) return false;
            var menu = Singleton<GameplayMenu>.Instance;
            return menu.IsOpen && menu.CurrentScreen == GameplayMenu.EGameplayScreen.Phone;
        }
    }

    /// <summary>F8. False when there is no phone to use; the caller then shows the old window.</summary>
    public static bool Toggle()
    {
        try
        {
            if (!Alive || !Singleton<GameplayMenu>.InstanceExists) return false;
            var menu = Singleton<GameplayMenu>.Instance;
            if (Showing)
            {
                Close();
                menu.Close();
                return true;
            }
            if (!menu.IsOpen)
            {
                // The same moments in which the game's own phone key does nothing.
                if (GameInput.IsTyping || PauseMenu.Instance is { IsPaused: true }) return true;
                if (PlayerSingleton<PlayerCamera>.InstanceExists && PlayerSingleton<PlayerCamera>.Instance.ActiveUIElementCount > 0) return true;
                menu.Open();
                if (!menu.IsOpen) return true;
            }
            menu.SetScreen(GameplayMenu.EGameplayScreen.Phone);
            Open();
            return true;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("telefon açma", e);
            return false;
        }
    }

    /// <summary>Esc or the right mouse button: one step back. False when the app is not on screen.</summary>
    public static bool Back()
    {
        if (!Showing) return false;
        if (Pages.Back()) Render(); else Close();
        return true;
    }

    /// <summary>Scene change: the phone went with its scene.</summary>
    public static void Forget()
    {
        _open = false;
        _root = _icon = _badge = null;
        _badgeText = null;
        _ui = null;
        _closeApps = null;
        _attached = false;
        _tries = 0;
        _attachAt = 0;
        _knownUsers = null;
        _news = 0;
        _afterClose = null;
        Typing.Cancel();
        Pages.Flush();
    }

    public static void Tick()
    {
        double now = Now;
        if (Typing.Active)
        {
            // Closed in any way at all, the typing must not go on holding the player's keys.
            try
            {
                if (!Showing) Typing.Cancel();
                else if (Typing.Tick()) Render();
            }
            catch (Exception e)
            {
                Typing.Cancel();
                NetRuntime.ErrorOnce("telefonda yazma", e);
            }
        }
        if (_afterClose is { } wait) RunAfterClose(wait, now);
        if (now < _next) return;
        _next = now + Poll;
        try
        {
            Pages.CommitDue(now);
            if (!_attached)
            {
                TryAttach(now);
                return;
            }
            if (!Alive) return;
            CountNewUsers();
            if (!_open) return;
            // Another app was opened by a shortcut key: the phone shows that one now.
            if (GamePhone.ActiveApp != _root)
            {
                Hide();
                return;
            }
            if (Showing && Pages.Stale(now)) Render();
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("telefon", e);
        }
    }

    /// <summary>Closes the phone and runs the action once the player has the game's controls back.</summary>
    internal static void CloseThen(Action run)
    {
        Close();
        Singleton<GameplayMenu>.Instance.Close();
        _afterClose = (run, Now + .4, Now + 4);
    }

    private static void RunAfterClose((Action Run, double From, double Until) wait, double now)
    {
        if (now < wait.From) return;
        try
        {
            bool busy = Singleton<GameplayMenu>.InstanceExists && Singleton<GameplayMenu>.Instance.IsOpen
                || PlayerSingleton<PlayerCamera>.InstanceExists && PlayerSingleton<PlayerCamera>.Instance.ActiveUIElementCount > 0;
            if (busy && now < wait.Until) return;
            _afterClose = null;
            if (!busy) wait.Run();
        }
        catch (Exception e)
        {
            _afterClose = null;
            NetRuntime.ErrorOnce("telefondan geçiş", e);
        }
    }

    // ---- opening and closing, in the order of the game's App.SetOpen ----

    private static void Open()
    {
        if (!Alive) return;
        var phone = PlayerSingleton<GamePhone>.Instance;
        if (GamePhone.ActiveApp != null && GamePhone.ActiveApp != _root) phone.RequestCloseApp();
        PlayerSingleton<AppsCanvas>.Instance.SetIsOpen(true);
        PlayerSingleton<HomeScreen>.Instance.SetIsOpen(false);
        phone.SetLookOffsetMultiplier(1f);
        GamePhone.ActiveApp = _root;
        _open = true;
        Pages.Opened(_news > 0);
        _root!.SetActive(true);
        Render();
    }

    private static void Close()
    {
        if (!_open) return;
        Hide();
        if (!PlayerSingleton<GamePhone>.InstanceExists) return;
        var phone = PlayerSingleton<GamePhone>.Instance;
        PlayerSingleton<AppsCanvas>.Instance.SetIsOpen(false);
        PlayerSingleton<HomeScreen>.Instance.SetIsOpen(true);
        if (GamePhone.ActiveApp == _root) GamePhone.ActiveApp = null;
        phone.SetIsHorizontal(false);
        phone.SetLookOffsetMultiplier(1f);
        if (Singleton<CursorManager>.InstanceExists)
            Singleton<CursorManager>.Instance.SetCursorAppearance(CursorManager.ECursorType.Default);
    }

    private static void Hide()
    {
        _open = false;
        Typing.Cancel();
        Pages.Flush();
        if (_root != null) _root.SetActive(false);
    }

    internal static void Render()
    {
        if (_ui == null || !_open) return;
        _ui.Begin();
        try { Pages.Draw(_ui); }
        finally { _ui.End(); }
        if (Pages.UsersSeen && _news > 0)
        {
            _news = 0;
            ShowBadge();
        }
    }

    // ---- attaching ----

    private static void TryAttach(double now)
    {
        if (_tries >= MaxTries) return;
        if (!PlayerSingleton<GamePhone>.InstanceExists || !PlayerSingleton<HomeScreen>.InstanceExists ||
            !PlayerSingleton<AppsCanvas>.InstanceExists || !Singleton<GameplayMenu>.InstanceExists)
        {
            _attachAt = 0;
            return;
        }
        var home = PlayerSingleton<HomeScreen>.Instance;
        if (home.appIcons == null || home.appIcons.Count == 0) return;
        if (_attachAt == 0) _attachAt = now + Settle;
        if (now < _attachAt) return;
        _tries++;
        try
        {
            PhoneArt.Load();
            BuildScreen(PlayerSingleton<AppsCanvas>.Instance.canvas.transform);
            var phone = PlayerSingleton<GamePhone>.Instance;
            _closeApps = (Il2CppSystem.Action)(Action)(() => { if (_open) Close(); });
            BuildIcon(home);
            phone.closeApps = phone.closeApps == null ? _closeApps
                : Il2CppSystem.Delegate.Combine(phone.closeApps, _closeApps).Cast<Il2CppSystem.Action>();
            _attached = true;
            Melon<CandyLoaderMod>.Logger.Msg("Telefon uygulaması hazır.");
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("telefona ekleme", e);
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_icon != null) UnityEngine.Object.Destroy(_icon);
            _root = _icon = _badge = null;
            _badgeText = null;
            _ui = null;
        }
    }

    /// <summary>The apps' canvas lies on its side; an upright app is turned a quarter, as the game's own are.</summary>
    private static void BuildScreen(Transform canvas)
    {
        var root = new GameObject("CandyLoader") { layer = canvas.gameObject.layer };
        _root = root;
        root.SetActive(false);
        root.transform.SetParent(canvas, false);
        var rect = root.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(655, 1201);
        rect.localRotation = Quaternion.Euler(0, 0, 90);
        rect.localScale = Vector3.one;
        _ui = new Ui(rect, root.layer, Render);
    }

    private static void BuildIcon(HomeScreen home)
    {
        var icon = UnityEngine.Object.Instantiate(home.appIconPrefab, home.appIconContainer);
        _icon = icon;
        icon.name = "CandyLoader";
        var picture = icon.transform.Find("Mask/Image").GetComponent<Image>();
        picture.sprite = PhoneArt.Tile;
        SetLabel(icon.transform.Find("Label"), "CandyLoader");
        var badge = icon.transform.Find("Notifications");
        if (badge != null)
        {
            _badge = badge.gameObject;
            _badgeText = _badge.GetComponentInChildren<Text>(true);
        }
        var button = icon.GetComponent<Button>();
        button.onClick.AddListener((UnityAction)(Action)(() =>
        {
            try { Open(); }
            catch (Exception e) { NetRuntime.ErrorOnce("telefon simgesi", e); }
        }));
        var selectable = icon.GetComponent<UISelectable>();
        if (selectable != null && home.uiPanel != null) home.uiPanel.AddSelectable(selectable);
        home.appIcons.Add(button); // the number keys on the home screen
        ShowBadge();
    }

    // 0.4.7 writes with Text, 0.4.8 with TextMeshPro.
    private static void SetLabel(Transform? at, string text)
    {
        if (at == null) return;
        var old = at.GetComponent<Text>();
        if (old != null) { old.text = text; return; }
        var tmp = at.GetComponent<Il2CppTMPro.TMP_Text>();
        if (tmp != null) tmp.text = text;
    }

    // ---- somebody new ----

    private static void CountNewUsers()
    {
        var host = NetRuntime.Host;
        if (host == null)
        {
            _knownUsers = null;
            int unread = NetRuntime.GuestRoom.Warning != null ? 1 : 0;
            if (_news != unread) { _news = unread; ShowBadge(); }
            return;
        }
        if (_usersRevision == NetRuntime.Revision && _knownUsers != null) return;
        _usersRevision = NetRuntime.Revision;
        var users = host.Users;
        if (_knownUsers == null)
        {
            _knownUsers = new HashSet<string>(users.Select(u => u.Id), StringComparer.Ordinal);
            return;
        }
        int before = _news;
        foreach (var user in users)
            if (_knownUsers.Add(user.Id)) _news++;
        if (_news != before) ShowBadge();
    }

    private static void ShowBadge()
    {
        if (_badge == null) return;
        _badge.SetActive(_news > 0);
        if (_news <= 0) return;
        string text = _news.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_badgeText != null) _badgeText.text = text;
        else
        {
            var tmp = _badge.GetComponentInChildren<Il2CppTMPro.TMP_Text>(true);
            if (tmp != null) tmp.text = text;
        }
    }

    /// <summary>The game's clock, or null while there is none.</summary>
    internal static (int Time, int Day)? GameClock()
    {
        if (!NetworkSingleton<TimeManager>.InstanceExists) return null;
        var time = NetworkSingleton<TimeManager>.Instance;
        return (time.CurrentTime, (int)time.CurrentDay);
    }
#else
    public static bool Toggle() => false;
    public static bool Back() => false;
    public static void Forget() { }
    public static void Tick() { }
#endif
}
