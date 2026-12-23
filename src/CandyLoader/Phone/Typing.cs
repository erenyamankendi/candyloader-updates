using CandyLoader.Access.Domain;
using CandyLoader.Net;
using Il2CppScheduleOne;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>
/// One line of text from the keyboard. The game has no usable text field for us, so the characters are read directly.
/// While it runs the game's own typing flag is up, so letters do not walk the player; whatever ends the typing takes
/// the flag down again, but only if it was put up here.
/// </summary>
internal static class Typing
{
    private static Action<string>? _done;
    private static bool _flag;
    private static int _max;

    private static int _endedAt = -1;

    public static bool Active => _done != null;
    /// <summary>It ended in this very frame: the key that ended it must not do anything else.</summary>
    public static bool JustEnded => _endedAt == Time.frameCount;
    public static string Text { get; private set; } = "";
    public static int Max => _max;
    /// <summary>Reading the keyboard failed once; ready texts stay.</summary>
    public static bool Broken { get; private set; }

    public static void Begin(string value, int max, Action<string> done)
    {
        Cancel();
        if (Broken) return;
        try
        {
            Text = RoomRules.Clean(value, max);
            _max = max;
            if (!GameInput.IsTyping)
            {
                GameInput.IsTyping = true;
                _flag = true;
            }
            _done = done;
        }
        catch (Exception e) { Fail(e); }
    }

    /// <summary>Every frame. True when the text on screen changed or the typing ended.</summary>
    public static bool Tick()
    {
        if (!Active) return false;
        try
        {
            // Something else in the game may lower it while we still read.
            if (_flag && !GameInput.IsTyping) GameInput.IsTyping = true;
            // The game may not pass Esc on while its typing flag is up.
            if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return true; }
            string typed = Input.inputString;
            if (string.IsNullOrEmpty(typed)) return false;
            foreach (char ch in typed)
            {
                if (ch is '\n' or '\r') { Finish(); return true; }
                if (ch == '\b')
                {
                    int cut = Text.Length >= 2 && char.IsLowSurrogate(Text[^1]) ? 2 : 1;
                    if (Text.Length > 0) Text = Text.Substring(0, Text.Length - cut);
                }
                else if (!char.IsControl(ch) && Text.Length < _max) Text += ch;
            }
            return true;
        }
        catch (Exception e)
        {
            Fail(e);
            return true;
        }
    }

    public static void Finish()
    {
        var done = _done;
        string text = RoomRules.Clean(Text, Math.Max(1, _max));
        Cancel();
        done?.Invoke(text);
    }

    public static void Cancel()
    {
        if (Active) _endedAt = Time.frameCount;
        _done = null;
        Text = "";
        if (!_flag) return;
        _flag = false;
        try { GameInput.IsTyping = false; }
        catch (Exception e) { NetRuntime.ErrorOnce("yazma kilidi", e); }
    }

    private static void Fail(Exception e)
    {
        Broken = true;
        Cancel();
        NetRuntime.ErrorOnce("yazı yazma", e);
    }
}
