using CandyLoader.Logic;
using CandyLoader.Modules;
using CandyLoader.Net;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// The on-screen Plinko board (IMGUI, fixed rectangles only). Drawn from OnGUI; opened from the F8 panel (and
/// later from the casino kiosk). It only draws: the ball's state, its clock and the cash live in PlinkoModule,
/// so settlement is independent of whether the board is drawn. Draw never throws into OnGUI.
/// </summary>
internal static class PlinkoBoard
{
    private const string UiElementName = "CandyLoaderPlinko";
    private const float Width = 600f;
    private const float Height = 610f;
    private const float Pad = 14f;
    private const float PegTop = 76f;   // the top peg's centre, from the window's top
    private const float ColStep = 40f;  // between two pegs of a row, and between two slots
    private const float RowStep = 27f;
    private const float PegSize = 8f;
    private const float BallSize = 16f;
    private const float SlotHeight = 28f;
    private const float SlotGap = 4f;   // from the line the ball falls to, down to the slots' top edge
    private const float Row = 30f;
    private const int CircleSize = 32;

    private static int _bet, _count = 1;
    private static Texture2D? _circle;
    private static bool _circleFailed;
    private static bool _errorLogged;
    private static bool _controlErrorLogged;

    // Player controls, kept the way SettingsPanel keeps them.
    private static bool _controlsCaptured;
    private static bool _prevCanMove;
    private static CursorLockMode _prevLockState;
    private static bool _prevCursorVisible;

    public static bool IsOpen { get; private set; }

    public static void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        var limits = PlinkoModule.Limits;
        _bet = PlinkoNet.ClampBet(_bet < 1 ? limits.Min : _bet, limits);
        SetPlayerControls(captured: true);
        StudioBoard.Open();
    }

    /// <summary>Closes the board. End any remaining animation.</summary>
    public static void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        SetPlayerControls(captured: false);
        PlinkoModule.BoardClosed();
        StudioBoard.Close();
    }

    /// <summary>
    /// Scene change: drop the board without touching cursor or movement, the new scene owns those. A ball still
    /// falling finishes its animation as on Close.
    /// </summary>
    public static void ForceReset()
    {
        bool wasOpen = IsOpen;
        IsOpen = false;
        _count = 1;
        if (_controlsCaptured)
        {
            _controlsCaptured = false;
            try
            {
                if (PlayerSingleton<PlayerCamera>.InstanceExists)
                    PlayerSingleton<PlayerCamera>.Instance.RemoveActiveUIElement(UiElementName);
            }
            catch (Exception e)
            {
                MelonLogger.Warning("Plinko board reset error: " + e.GetType().Name);
            }
        }
        if (wasOpen) PlinkoModule.BoardClosed();
        StudioBoard.Close(releaseArt: true);
    }

    /// <summary>While this window has the controls the mouse stays free, whatever else locked it.</summary>
    public static void KeepMouse()
    {
        if (!_controlsCaptured || Cursor.lockState == CursorLockMode.None) return;
        if (PlayerSingleton<PlayerCamera>.InstanceExists) PlayerSingleton<PlayerCamera>.Instance.FreeMouse(true);
    }

    private static void SetPlayerControls(bool captured)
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
            if (_controlErrorLogged) return;
            _controlErrorLogged = true;
            MelonLogger.Error("Plinko board player control error: " + e);
        }
    }

    public static void Draw()
    {
        if (!IsOpen) return;
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            if (!StudioBoard.TryDraw(ref _bet, ref _count, oldEnabled)) DrawBoard(oldColor, oldEnabled);
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            NetRuntime.ErrorOnce("Plinko board", e);
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    internal static string? BlockReason(int total, PlinkoNet.Limits limits)
    {
        if (total > limits.Max) return "Round limit exceeded";
        var cash = PlinkoModule.Cash;
        if (cash == null || !float.IsFinite(cash.Value)) return "Cash unavailable";
        return cash.Value < total ? "Insufficient funds" : null;
    }

    private static void DrawBoard(Color oldColor, bool oldEnabled)
    {
        float x0 = (Screen.width - Width) / 2f;
        float y0 = (Screen.height - Height) / 2f;
        float x = x0 + Pad;
        float w = Width - 2 * Pad;
        float mid = x0 + Width / 2f;
        float pegY = y0 + PegTop;

        var phase = PlinkoModule.Phase;
        var result = PlinkoModule.Result;
        bool landed = PlinkoModule.Landed;
        var limits = PlinkoModule.Limits;
        bool idle = phase == PlinkoRound.Phase.Idle;
        if (idle) _bet = PlinkoNet.ClampBet(_bet, limits);
        double progress = landed ? 1 : PlinkoModule.Progress;
        Span<int> landedCounts = stackalloc int[PlinkoNet.Rows + 1];
        landedCounts.Clear();
        if (result != null && (phase == PlinkoRound.Phase.Falling || landed))
            for (int i = 0; i < result.Count; i++)
                if (landed || PlinkoRound.BallProgress(progress, i, result.Count) >= 1)
                    landedCounts[result.SlotAt(i)]++;

        // Twice, so the game behind does not show through the pegs.
        GUI.Box(new Rect(x0, y0, Width, Height), "");
        GUI.Box(new Rect(x0, y0, Width, Height), "Plinko");
        var odds = PlinkoModule.DisplayOdds;
        if (!odds.IsDefault)
        {
            GUI.color = Color.yellow;
            GUI.Label(new Rect(x, y0 + 6f, 228f, Row), "Custom odds  ·  F8  ›  Plinko");
        }

        // Pegs: row r has r + 1 of them; the ball meets one in every row.
        GUI.color = Color.white;
        for (int r = 0; r < PlinkoNet.Rows; r++)
            for (int k = 0; k <= r; k++)
                Dot(mid + (k - r / 2f) * ColStep, pegY + r * RowStep, PegSize);

        // Slots, one per number of right steps.
        float slotY = pegY + PlinkoNet.Rows * RowStep + SlotGap;
        for (int s = 0; s < PlinkoNet.Multipliers.Count; s++)
        {
            bool hit = landedCounts[s] > 0;
            GUI.color = hit ? Color.cyan : SlotColor(PlinkoNet.Multipliers[s]);
            GUI.Box(new Rect(mid + (s - PlinkoNet.Rows / 2f) * ColStep - ColStep / 2f + 1f, slotY, ColStep - 2f, SlotHeight),
                PlinkoEnglish.Multiplier(s));
        }

        // All paths are from the host. A shared slot shows its occupancy once.
        if (result != null && (phase == PlinkoRound.Phase.Falling || landed))
        {
            for (int i = 0; i < result.Count; i++)
            {
                double t = landed ? 1 : PlinkoRound.BallProgress(progress, i, result.Count);
                if (t < 0 || t >= 1) continue;
                PlinkoRound.BallAt(result.PathAt(i), t, out double bx, out double by);
                float onPeg = (PegSize + BallSize) / 2f;
                float onSlot = BallSize / 2f + 2f - SlotGap;
                float lift = by >= PlinkoNet.Rows - 1 ? onSlot + (float)(PlinkoNet.Rows - by) * (onPeg - onSlot) : onPeg;
                GUI.color = i % 2 == 0 ? Color.yellow : Color.cyan;
                Dot(mid + (float)bx * ColStep, pegY + (float)by * RowStep - lift, BallSize);
            }
            for (int slot = 0; slot < landedCounts.Length; slot++)
            {
                int n = landedCounts[slot];
                if (n == 0) continue;
                float cx = mid + (slot - PlinkoNet.Rows / 2f) * ColStep;
                GUI.color = Color.yellow;
                if (n == 1) Dot(cx, slotY - BallSize / 2f - 2f, BallSize);
                else GUI.Box(new Rect(cx - 16, slotY - 22, 32, 21), n.ToString());
            }
        }
        GUI.color = oldColor;

        float y = slotY + SlotHeight + 14f;

        // Bet
        GUI.Label(new Rect(x, y, 60f, Row - 4f), "Per ball");
        GUI.enabled = oldEnabled && idle;
        if (GUI.Button(new Rect(x + 62f, y, 36f, Row - 4f), "-"))
            _bet = PlinkoNet.ClampBet(BetLadder.Step(_bet, -1, PlinkoNet.MaxRound), limits);
        GUI.enabled = oldEnabled;
        GUI.Label(new Rect(x + 108f, y, 100f, Row - 4f), PlinkoEnglish.Amount(_bet));
        GUI.enabled = oldEnabled && idle;
        if (GUI.Button(new Rect(x + 210f, y, 36f, Row - 4f), "+"))
            _bet = PlinkoNet.ClampBet(BetLadder.Step(_bet, +1, PlinkoNet.MaxRound), limits);
        GUI.enabled = oldEnabled;
        GUI.Label(new Rect(x + 262f, y, w - 262f, Row - 4f),
            "Min / ball " + PlinkoEnglish.Amount(limits.Min) + "   Max / round " + PlinkoEnglish.Amount(limits.Max));
        y += Row;

        float? cash = phase == PlinkoRound.Phase.Falling ? null : PlinkoModule.Cash;
        GUI.Label(new Rect(x, y, 252f, Row - 4f),
            phase == PlinkoRound.Phase.Falling ? "Cash: …" :
            cash == null ? "Cash: —" : "Cash: " + PlinkoEnglish.Amount((int)Math.Clamp(Math.Floor(cash.Value), int.MinValue, int.MaxValue)));
        string expected = StudioBoard.ReturnText(odds, _bet);
        GUI.Label(new Rect(x + 262f, y, w - 262f, Row - 4f), "Expected return " + expected + "%");
        y += Row;

        // Buttons
        GUI.Label(new Rect(x + 170f, y, 38f, Row), "Balls");
        GUI.enabled = oldEnabled && idle;
        for (int i = 0; i < PlinkoNet.Counts.Count; i++)
        {
            int n = PlinkoNet.Counts[i];
            GUI.color = _count == n ? Color.cyan : oldColor;
            if (GUI.Button(new Rect(x + 205f + 47f * i, y, 43f, Row), n.ToString())) _count = n;
        }
        int total = _count * _bet;
        var blocked = idle ? BlockReason(total, limits) : null;
        GUI.color = oldColor;
        GUI.enabled = oldEnabled && idle && blocked == null;
        if (GUI.Button(new Rect(x, y, 160f, Row), "Drop"))
            PlinkoModule.Drop(_bet, _count);
        GUI.enabled = oldEnabled;
        if (GUI.Button(new Rect(x + w - 120f, y, 120f, Row), "Close"))
        {
            Close();
            return;
        }
        y += Row + 6f;

        // Status: what the ball is doing, else the last win or refusal.
        phase = PlinkoModule.Phase; // Drop may just have changed it
        if (phase == PlinkoRound.Phase.Waiting)
        {
            GUI.color = Color.yellow;
            GUI.Label(new Rect(x, y, w, Row), "Waiting for host…");
        }
        else if (phase == PlinkoRound.Phase.Falling)
        {
            GUI.color = Color.yellow;
            GUI.Label(new Rect(x, y, w, Row), _count == 1 ? "Ball falling…" : _count + " balls falling…");
        }
        else
        {
            var status = PlinkoModule.Status;
            GUI.color = status.IsError ? Color.red : Color.green;
            GUI.Label(new Rect(x, y, w, Row), PlinkoEnglish.Message(NetRuntime.Clean(status.Text)));
        }
        GUI.color = blocked == null ? oldColor : Color.red;
        GUI.Label(new Rect(x, y0 + Height - Row, w - 96, Row),
            _count + " balls · Total " + PlinkoEnglish.Amount(total) + (blocked == null ? "" : " · " + blocked));
        GUI.color = Color.grey;
        GUI.Label(new Rect(x + w - 92, y0 + Height - Row, 92, Row), "Esc: close");
        GUI.color = oldColor;
    }

    private static Color SlotColor(int hundredths)
    {
        if (hundredths >= 500) return Color.red;
        if (hundredths >= 140) return Color.yellow;
        if (hundredths >= 100) return Color.green;
        return Color.grey;
    }

    /// <summary>A filled circle centred on (cx, cy), tinted by GUI.color; a small box when no texture can be had.</summary>
    private static void Dot(float cx, float cy, float size)
    {
        var rect = new Rect(cx - size / 2f, cy - size / 2f, size, size);
        var circle = Circle();
        if (circle != null)
        {
            try
            {
                Picture.Draw(rect, circle);
                return;
            }
            catch (Exception e)
            {
                CircleBroke("Draw", e);
            }
        }
        // No texture drawing in this build: a text glyph takes GUI.color and shows clearly where a box does not.
        bool ball = size > PegSize;
        GUI.Label(new Rect(cx - (ball ? 7f : 4f), cy - 11f, 24f, 24f), ball ? "\u25CF" : "\u2022");
    }

    /// <summary>
    /// The generated circle, made on first use and again should the engine have destroyed it. Null after any
    /// failure: this game's IL2CPP build strips some engine calls, and the board then draws boxes instead.
    /// </summary>
    private static Texture2D? Circle()
    {
        if (_circleFailed) return null;
        try
        {
            if (_circle != null) return _circle;

            var pixels = new Color32[CircleSize * CircleSize];
            float centre = (CircleSize - 1) / 2f;
            float radius = CircleSize / 2f - 1f;
            for (int py = 0; py < CircleSize; py++)
            {
                for (int px = 0; px < CircleSize; px++)
                {
                    float dx = px - centre, dy = py - centre;
                    float edge = radius - MathF.Sqrt(dx * dx + dy * dy); // one soft pixel at the rim
                    byte alpha = (byte)(Math.Clamp(edge + 0.5f, 0f, 1f) * 255f);
                    pixels[py * CircleSize + px] = new Color32(255, 255, 255, alpha);
                }
            }

            var texture = new Texture2D(CircleSize, CircleSize);
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset; // nothing in a scene refers to it
            texture.SetPixels32(new Il2CppStructArray<Color32>(pixels));
            texture.Apply();
            _circle = texture;
            return texture;
        }
        catch (Exception e)
        {
            CircleBroke("Texture2D", e);
            return null;
        }
    }

    private static void CircleBroke(string what, Exception e)
    {
        _circleFailed = true;
        _circle = null;
        MelonLogger.Warning($"Plinko board cannot draw circles ({what}: {e.GetType().Name}); using text markers.");
    }
}
