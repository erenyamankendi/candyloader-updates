using CandyLoader.Logic;
using CandyLoader.Modules;
using CandyLoader.Net;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// The F8 panel (IMGUI): the admin's panel in one's own game, the player's screen in somebody else's (PanelTabs).
/// Drawn from OnGUI, toggled from OnUpdate.
/// Uses only GUI.Box/Label/Button with fixed rectangles: this game's IL2CPP build strips
/// TextEditor (so no text fields work) and GUILayout is avoided for the same reason.
/// </summary>
internal sealed class SettingsPanel
{
    private const string UiElementName = "CandyLoader";
    private const float Width = 560f;
    private const float Height = 500f;
    private const float TabTop = 26f;   // tab buttons, from the panel's top
    private const float BodyTop = 60f;  // content, from the panel's top
    private const float Pad = 14f;
    private const float Row = 30f;

    private int _lowest = BetLadder.MinAllowed;
    private int _highest = BetLadder.MinAllowed;
    private string _status = "";
    private bool _statusIsError;
    private bool _controlsCaptured;
    private bool _prevCanMove;
    private CursorLockMode _prevLockState;
    private bool _prevCursorVisible;
    private bool _errorLogged;
    private bool _followRequest;
    private bool _gameListInForce; // the list in force is the game's own: the preview shows it, not a 1-2-5 ladder
    private PanelTab? _tab;        // null: the first one
    private bool _refill;          // slot.bets was applied since the fields were filled
    private readonly MultiplayerTab _multiplayer = new();
    private readonly PlinkoTab _plinko;
    private readonly UsersTab _users = new();
    private readonly PlayerTab _player;

    public SettingsPanel()
    {
        _plinko = new PlinkoTab(Close);
        _player = new PlayerTab(Close);
        // The fields show the list in force. A change made elsewhere (a Manager's request on the host, the host's
        // change on a guest) must not leave them stale, or this player's next "Uygula" would undo it. The refill
        // waits for the next Draw, so SlotModule has taken the new value by then.
        NetRuntime.StateApplied += entry =>
        {
            if (entry.Key == SlotNet.Key) _refill = true;
        };
    }

    public bool IsOpen { get; private set; }

    public void Toggle()
    {
        if (IsOpen) Close(); else Open();
    }

    private void Open()
    {
        IsOpen = true;
        _status = "";
        _followRequest = false;
        _tab = null;
        _multiplayer.Reset();
        _plinko.Reset();
        _users.Reset();
        _player.Reset();
        _refill = false;
        FillFromSettings();
        SetPlayerControls(captured: true);
    }

    public void Close()
    {
        IsOpen = false;
        SetPlayerControls(captured: false);
    }

    /// <summary>
    /// Scene change: drop panel state without touching cursor or movement, the new scene owns those.
    /// </summary>
    public void ForceReset()
    {
        IsOpen = false;
        if (!_controlsCaptured) return;
        _controlsCaptured = false;
        try
        {
            if (PlayerSingleton<PlayerCamera>.InstanceExists)
                PlayerSingleton<PlayerCamera>.Instance.RemoveActiveUIElement(UiElementName);
        }
        catch (Exception e)
        {
            MelonLogger.Warning("CandyLoader sıfırlama hatası: " + e.GetType().Name);
        }
    }

    private void FillFromSettings()
    {
        // No session (main menu): show what the user saved, so Uygula there does not overwrite it with the game's list.
        if (NetRuntime.Host == null && NetRuntime.Client == null &&
            BetSettings.UseCustom && BetLadder.Validate(BetSettings.Lowest, BetSettings.Highest) == null)
        {
            _lowest = BetSettings.Lowest;
            _highest = BetSettings.Highest;
            _gameListInForce = false;
            return;
        }
        // The list the machines use now: the world value, the host's value for a guest, or the game's own.
        int[] current = SlotModule.CurrentList();
        if (current.Length > 0)
        {
            _lowest = Math.Clamp(current[0], BetLadder.MinAllowed, BetLadder.MaxAllowed);
            _highest = Math.Clamp(current[current.Length - 1], BetLadder.MinAllowed, BetLadder.MaxAllowed);
            _gameListInForce = PanelText.IsGameList(current, SlotBets.GameDefaults);
            return;
        }
        FillFromDefaults();
    }

    private void FillFromDefaults()
    {
        var d = SlotBets.GameDefaults;
        _gameListInForce = d != null && d.Length > 0;
        if (d == null || d.Length == 0)
        {
            _lowest = BetLadder.MinAllowed;
            _highest = BetLadder.MinAllowed;
            return;
        }
        _lowest = Math.Clamp(d[0], BetLadder.MinAllowed, BetLadder.MaxAllowed);
        _highest = Math.Clamp(d[d.Length - 1], BetLadder.MinAllowed, BetLadder.MaxAllowed);
    }

    /// <summary>While this window has the controls the mouse stays free, whatever else locked it.</summary>
    public void KeepMouse()
    {
        if (!_controlsCaptured || Cursor.lockState == CursorLockMode.None) return;
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.FreeMouse(true);
    }

    private void SetPlayerControls(bool captured)
    {
        try
        {
            if (captured == _controlsCaptured) return;
            // Instances do not exist in the main menu: then only the visibility toggles.
            var cam = PlayerSingleton<PlayerCamera>.InstanceExists ? PlayerSingleton<PlayerCamera>.Instance : null;
            var move = PlayerSingleton<PlayerMovement>.InstanceExists ? PlayerSingleton<PlayerMovement>.Instance : null;
            if (captured)
            {
                if (cam == null) return;
                _prevCanMove = move != null && move.CanMove;
                _prevLockState = Cursor.lockState;
                _prevCursorVisible = Cursor.visible;
                cam.AddActiveUIElement(UiElementName);
                _controlsCaptured = true;
                cam.FreeMouse(true);
                cam.SetCanLook(false);
                if (move != null) move.CanMove = false;
            }
            else
            {
                _controlsCaptured = false;
                if (cam != null)
                {
                    cam.RemoveActiveUIElement(UiElementName);
                    if (_prevCanMove)
                    {
                        cam.LockMouse(true);
                        cam.SetCanLook(true);
                    }
                }
                if (move != null) move.CanMove = _prevCanMove;
                Cursor.lockState = _prevLockState;
                Cursor.visible = _prevCursorVisible;
            }
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            MelonLogger.Error("CandyLoader oyuncu kontrol hatası: " + e);
        }
    }

    public void Draw()
    {
        if (!IsOpen) return;
        if (_refill)
        {
            _refill = false;
            FillFromSettings();
        }

        float x0 = (Screen.width - Width) / 2f;
        float y0 = (Screen.height - Height) / 2f;
        float x = x0 + Pad;
        float w = Width - 2 * Pad;

        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            var backdrop = new Rect(x0, y0, Width, Height);
            if (!StudioBoard.Panel(backdrop)) GUI.Box(backdrop, "");

            bool guest = SlotModule.IsGuest;
            GUI.Label(new Rect(x, y0 + 3f, w, 22f), guest ? "CandyLoader  ·  Oyuncu ekranı" : "CandyLoader  ·  Admin paneli");

            // Read every frame: a session can start or end, and the host can change permissions, while this is open.
            var tabs = PanelTabs.For(guest, NetRuntime.Can);
            if (_tab is not { } tab || !tabs.Contains(tab)) _tab = tab = tabs[0];
            // The chosen tab is tinted and does nothing when clicked again.
            float tabW = Math.Min(140f, (w - 6f * (tabs.Count - 1)) / tabs.Count);
            for (int i = 0; i < tabs.Count; i++)
                if (TabButton(new Rect(x + i * (tabW + 6f), y0 + TabTop, tabW, 26f), PanelTabs.Title(tabs[i]), tabs[i] == tab))
                    _tab = tab = tabs[i];

            var body = new Rect(x, y0 + BodyTop, w, Height - BodyTop - Row);
            switch (tab)
            {
                case PanelTab.Slot: DrawSlotTab(x, x0, y0 + BodyTop, w); break;
                case PanelTab.Multiplayer: _multiplayer.Draw(body); break;
                case PanelTab.Plinko: _plinko.Draw(body); break;
                case PanelTab.Users: _users.Draw(body); break;
                default: _player.Draw(body); break;
            }

            string? warning = NetRuntime.SaveWarning;
            if (warning != null) GUI.color = Color.yellow;
            GUI.Label(new Rect(x, y0 + Height - Row, w, Row), warning ?? "F8: kapat");
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    private static bool TabButton(Rect r, string text, bool selected)
    {
        var old = GUI.color;
        if (selected) GUI.color = Color.cyan;
        bool clicked = GUI.Button(r, text);
        GUI.color = old;
        return clicked && !selected;
    }

    private void DrawSlotTab(float x, float x0, float y, float w)
    {
        bool guest = SlotModule.IsGuest;
        bool canEdit = SlotModule.CanEdit;
        if (_followRequest && SlotModule.LastRequestStatus is { } requestStatus)
        {
            _status = NetRuntime.Clean(requestStatus);
            _statusIsError = SlotModule.LastRequestFailed;
        }
        bool noDefaults = SlotBets.GameDefaults == null;
        string? rangeError = BetLadder.Validate(_lowest, _highest);

        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            GUI.Label(new Rect(x, y, w, Row), "Slot makinesi");
            y += Row;

            GUI.enabled = oldEnabled && canEdit;
            int lowest = StepperRow(new Rect(x, y, w, Row - 4f), "En düşük bahis", _lowest);
            y += Row;
            int highest = StepperRow(new Rect(x, y, w, Row - 4f), "En yüksek bahis", _highest);
            y += Row;
            GUI.enabled = oldEnabled;
            if (lowest != _lowest || highest != _highest)
            {
                _lowest = lowest;
                _highest = highest;
                _gameListInForce = false; // the user chose a range of their own
            }

            if (rangeError == null)
            {
                var list = PanelText.PreviewList(_lowest, _highest, _gameListInForce, SlotBets.GameDefaults);
                GUI.Label(new Rect(x, y, w, Row), "Liste: " + string.Join(", ", list));
            }
            else
            {
                GUI.color = Color.red;
                GUI.Label(new Rect(x, y, w, Row), rangeError);
                GUI.color = oldColor;
            }
            y += Row;

            string note = guest
                ? "Başkasının oyunundasın: değişiklik sunucuya istek olarak gider."
                : noDefaults
                    ? "Bir kayıt yüklenince slot makineleri burada ayarlanabilir."
                    : "";
            GUI.color = guest ? Color.yellow : Color.grey;
            GUI.Label(new Rect(x, y, w, Row + 10f), note);
            GUI.color = oldColor;
            y += Row + 10f;

            GUI.enabled = oldEnabled && canEdit;
            if (GUI.Button(new Rect(x, y, 120f, Row - 2f), "Uygula"))
                OnApply();
            if (GUI.Button(new Rect(x + 130f, y, 220f, Row - 2f), "Oyunun varsayılanına dön"))
                OnReset();
            GUI.enabled = oldEnabled;
            y += Row + 4f;

            GUI.color = _statusIsError ? Color.red : Color.green;
            GUI.Label(new Rect(x, y, w, Row), _status ?? "");
            GUI.color = oldColor;
            y += Row + 6f;

            GUI.Label(new Rect(x, y, w, Row), "Oyun saati");
            y += Row;
            GUI.enabled = oldEnabled && !guest;
            if (GUI.Button(new Rect(x, y, 260f, Row - 2f), "Kumarhane açılış saatine al"))
            {
                _followRequest = false; // its own status must not be overwritten by a request's
                _status = GameClock.SkipToCasinoOpening(out _statusIsError);
            }
            GUI.enabled = oldEnabled;
            if (GUI.Button(new Rect(x + 270f, y, w - 270f, Row - 2f), "Slot makinesine git"))
            {
                _followRequest = false;
                _status = SlotTravel.GoToSlotMachine(out _statusIsError);
                if (!_statusIsError) Close();
            }
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    /// <summary>Label, value and -/+ buttons that move along the 1-2-5 values.</summary>
    internal static int StepperRow(Rect r, string label, int value, int most = BetLadder.MaxAllowed)
    {
        GUI.Label(new Rect(r.x, r.y, 150f, r.height), label);
        if (GUI.Button(new Rect(r.x + 155f, r.y, 36f, r.height), "-"))
            value = BetLadder.Step(value, -1, most);
        GUI.Label(new Rect(r.x + 200f, r.y, 110f, r.height), // MelonLoader runs .NET in invariant-globalization mode: no tr-TR culture, so swap the separator by hand.
            value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', '.'));
        if (GUI.Button(new Rect(r.x + 315f, r.y, 36f, r.height), "+"))
            value = BetLadder.Step(value, +1, most);
        return value;
    }

    private void OnApply()
    {
        _followRequest = false;
        // The range is still the game's own list: apply that list, not a ladder the preview did not show.
        if (_gameListInForce && SlotBets.GameDefaults != null)
        {
            OnReset();
            return;
        }
        var change = SlotModule.Apply(_lowest, _highest, out var error);
        ShowResult(PanelText.ApplyStatus(change, error), change);
    }

    private void OnReset()
    {
        _followRequest = false;
        var change = SlotModule.ResetToGame(out var error);
        if (change != SlotChange.Failed) FillFromDefaults();
        ShowResult(PanelText.ResetStatus(change, error), change);
    }

    private void ShowResult(StatusLine line, SlotChange change)
    {
        if (change == SlotChange.Requested)
        {
            _followRequest = true; // the answer arrives later; Draw shows it
            return;
        }
        _status = line.Text;
        _statusIsError = line.IsError;
    }
}
