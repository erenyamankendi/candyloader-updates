using System.Globalization;
using CandyLoader.Logic;
using CandyLoader.Modules;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader;

/// <summary>F8 Plinko subpage. Uses the same fixed rectangles as SettingsPanel.
/// Keep edits private until Apply. Refill on an authoritative update or loss of edit rights.</summary>
internal sealed class PlinkoOddsPanel
{
    private const int RowsPerColumn = 7; // seven rows on the left, six on the right
    private static readonly int[] Steps = { 1, 10, 100, 1000, 10000 };
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private readonly int[] _weights = new int[PlinkoNet.Rows + 1];
    private readonly string[] _percent = new string[PlinkoNet.Rows + 1];
    private PlinkoOdds? _preview;
    private int _step = 1;
    private readonly bool _readOnly;
    private bool _refill, _wasEditor, _submitted;

    public PlinkoOddsPanel(bool readOnly = false) => _readOnly = readOnly;

    public bool IsOpen { get; private set; }

    public void Open()
    {
        IsOpen = true;
        _step = 1;
        _submitted = false;
        Invalidate();
    }

    public void Close() => IsOpen = false;
    public void Invalidate() => _refill = true;

    private static string Percent(double value) =>
        value.ToString("0.####", Invariant) + "%";

    private void Recalculate()
    {
        PlinkoOdds.TryCreate(_weights, out _preview);
        for (int i = 0; i < _weights.Length; i++)
            _percent[i] = _preview == null ? "—" : Percent(100d * _weights[i] / _preview.Total);
    }

    private void Copy(PlinkoOdds source)
    {
        for (int i = 0; i < _weights.Length; i++) _weights[i] = source[i];
        Recalculate();
    }

    // PlinkoTab restores the incoming color and enabled state in finally.
    public void Draw(Rect area)
    {
        bool enabled = GUI.enabled;
        Color normal = GUI.color;
        bool editor = !_readOnly && PlinkoModule.CanEditOdds;
        bool idle = PlinkoModule.Phase == PlinkoRound.Phase.Idle;
        var active = PlinkoModule.Odds;
        if (_refill || editor != _wasEditor)
        {
            if (editor != _wasEditor) _submitted = false;
            Copy(active);
            _wasEditor = editor;
            _refill = false;
        }

        float x = area.x, y = area.y;
        Rect At(float px, float py, float w, float h) => new(x + px, y + py, w, h);
        GUI.color = Color.cyan;
        GUI.Label(At(0, 0, 154, 28), "Odds");
        GUI.color = normal;
        GUI.enabled = enabled && editor;
        if (GUI.Button(At(158, 0, 106, 28), "Default"))
        {
            Copy(PlinkoOdds.Default);
            _submitted = false;
        }
        bool equal = GUI.Button(At(271, 0, 70, 28), "Equal");
        bool clear = GUI.Button(At(348, 0, 79, 28), "Zero all");
        if (equal || clear)
        {
            Array.Fill(_weights, equal ? 1 : 0);
            Recalculate();
            _submitted = false;
        }
        GUI.enabled = enabled;
        if (GUI.Button(At(434, 0, 98, 28), "Back"))
        {
            Close();
            return;
        }

        GUI.Label(At(0, 32, 532, 24), "Slots 1–13 from left to right. Odds = slot weight / total weight.");
        for (int side = 0; side < 2; side++)
        {
            float left = side * 272;
            GUI.color = Color.cyan;
            GUI.Label(At(left, 57, 84, 23), "Slot   ×");
            GUI.Label(At(left + 85, 57, 60, 23), "Odds");
            GUI.Label(At(left + 171, 57, 76, 23), "Weight");
            GUI.color = normal;
            for (int row = 0; row < RowsPerColumn; row++)
            {
                int i = side * RowsPerColumn + row;
                if (i >= _weights.Length) break;
                float top = 82 + row * 29;
                GUI.Label(At(left, top, 30, 25), (i + 1).ToString("00", Invariant));
                GUI.Label(At(left + 34, top, 51, 25), PlinkoEnglish.Multiplier(i));
                GUI.color = _weights[i] == active[i] ? normal : Color.yellow;
                GUI.Label(At(left + 85, top, 67, 25), _percent[i]);
                GUI.color = normal;
                GUI.enabled = enabled && editor && _weights[i] > 0;
                bool minus = GUI.Button(At(left + 154, top, 27, 25), "-");
                GUI.enabled = enabled;
                GUI.Label(At(left + 184, top, 48, 25), _weights[i].ToString(Invariant));
                GUI.enabled = enabled && editor && _weights[i] < PlinkoOdds.MaxWeight;
                bool plus = GUI.Button(At(left + 233, top, 27, 25), "+");
                GUI.enabled = enabled;
                if (minus || plus)
                {
                    _weights[i] = Math.Clamp(_weights[i] + (plus ? _step : -_step), 0, PlinkoOdds.MaxWeight);
                    _submitted = false;
                    Recalculate();
                }
            }
        }

        GUI.Label(At(272, 256, 260, 26), "Total weight   " + PlinkoEnglish.Amount(_preview?.Total ?? 0));
        GUI.Label(At(0, 289, 98, 27), "Step size");
        GUI.enabled = enabled && editor;
        for (int i = 0; i < Steps.Length; i++)
        {
            GUI.color = Steps[i] == _step ? Color.cyan : normal;
            if (GUI.Button(At(102 + 87 * i, 289, 81, 27), PlinkoEnglish.Amount(Steps[i]))) _step = Steps[i];
        }
        GUI.enabled = enabled;
        GUI.color = normal;

        var limits = PlinkoModule.Limits;
        int sample = Math.Clamp(100, limits.Min, limits.Max);
        bool changed = _preview != null && !_preview.Equals(active);
        string mode = _preview == null ? "Invalid" : changed ? "Draft" : active.IsDefault ? "Default" : "Custom";
        string gross = _preview == null ? "—" : Percent(_preview.ReturnPercent(sample));
        GUI.Label(At(0, 320, 532, 27), mode + "   ·   Per ball " + PlinkoEnglish.Amount(sample)
            + " expected return   " + gross);

        var status = PlinkoModule.LimitsStatus;
        string note;
        if (!editor) note = PlinkoModule.NoSession ? "The host can edit after loading a world."
            : "View only. The host decides who can edit.";
        else if (_preview == null) { GUI.color = Color.yellow; note = "At least one weight must be positive."; }
        else if (!idle) note = "Wait for the round to finish.";
        else if (_submitted && !string.IsNullOrEmpty(status.Text))
        {
            note = PlinkoEnglish.Message(NetRuntime.Clean(status.Text));
            GUI.color = status.IsError ? Color.yellow : Color.green;
        }
        else note = changed ? "Apply for everyone, or go back to cancel."
            : "Weights: 0–10,000. Zero disables the slot.";
        GUI.Label(At(0, 349, 385, 55), note);
        GUI.color = normal;
        GUI.enabled = enabled && editor && idle && changed;
        if (GUI.Button(At(394, 354, 138, 40), "Apply") && _preview != null)
        {
            _submitted = true;
            PlinkoModule.SetOdds(_preview);
        }
    }
}
