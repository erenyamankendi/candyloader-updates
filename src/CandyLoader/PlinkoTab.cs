using CandyLoader.Logic;
using CandyLoader.Modules;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// The "Plinko" tab of the F8 panel: the bet limits, odds and cabinet (each open to whoever has its feature)
/// and the way to the board. Fixed-rect IMGUI only. Draw never throws.
/// </summary>
internal sealed class PlinkoTab
{
    private const float Row = 30f;

    private readonly Action _closePanel;
    private readonly PlinkoOddsPanel _odds = new();
    private int _min = PlinkoNet.DefaultLimits.Min;
    private int _max = PlinkoNet.DefaultLimits.Max;
    private bool _refill;
    private bool _errorLogged;

    /// <param name="closePanel">Closes the F8 panel; "Open board" calls it before the board opens.</param>
    public PlinkoTab(Action closePanel)
    {
        _closePanel = closePanel;
        // A change made elsewhere must not leave the fields stale, or this player's next "Apply" would undo it.
        // The refill waits for the next Draw, so PlinkoModule has taken the new value by then.
        NetRuntime.StateApplied += entry =>
        {
            if (entry.Key == PlinkoNet.Key) _refill = true;
            if (entry.Key == PlinkoNet.OddsKey) _odds.Invalidate();
        };
        NetRuntime.Vanilla += () => { _refill = true; _odds.Close(); };
    }

    /// <summary>Called when the panel opens: the fields show the limits in force and the status is cleared.</summary>
    public void Reset()
    {
        _odds.Close();
        _refill = false;
        Fill();
        PlinkoModule.ClearLimitsStatus();
    }

    private void Fill()
    {
        var limits = PlinkoModule.Limits;
        _min = limits.Min;
        _max = limits.Max;
    }

    /// <summary>area: the tab's content rectangle in screen coordinates.</summary>
    public void Draw(Rect area)
    {
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            if (_refill)
            {
                _refill = false;
                Fill();
            }
            if (_odds.IsOpen)
            {
                _odds.Draw(area);
                return;
            }

            float x = area.x, w = area.width, y = area.y;
            bool canEdit = PlinkoModule.CanEditLimits;
            if (!canEdit) Fill(); // read-only: always the limits in force

            GUI.Label(new Rect(x, y, w, Row), "Plinko stake limits");
            y += Row;

            GUI.enabled = oldEnabled && canEdit;
            _min = SettingsPanel.StepperRow(new Rect(x, y, w, Row - 4f), "Min per ball", _min, PlinkoNet.MaxRound);
            y += Row;
            _max = SettingsPanel.StepperRow(new Rect(x, y, w, Row - 4f), "Max per round", _max, PlinkoNet.MaxRound);
            y += Row;
            GUI.enabled = oldEnabled;

            string? rangeError = BetLadder.Validate(_min, _max, PlinkoNet.MaxRound);
            var inForce = PlinkoModule.Limits;
            if (rangeError == null)
            {
                GUI.Label(new Rect(x, y, w, Row),
                    "Min per ball " + PlinkoEnglish.Amount(inForce.Min) + "  ·  Max per round " + PlinkoEnglish.Amount(inForce.Max));
            }
            else
            {
                GUI.color = Color.red;
                GUI.Label(new Rect(x, y, w, Row), PlinkoEnglish.Message(rangeError));
                GUI.color = oldColor;
            }
            y += Row;

            string note = canEdit
                ? "Limits are saved with this world and shared with everyone."
                : PlinkoModule.NoSession
                    ? "Load a save to edit limits here."
                    : "The host has not opened the limits for you.";
            GUI.color = PlinkoModule.IsGuest ? Color.yellow : Color.grey;
            GUI.Label(new Rect(x, y, w, Row + 10f), note);
            GUI.color = oldColor;
            y += Row + 10f;

            GUI.enabled = oldEnabled && canEdit;
            if (GUI.Button(new Rect(x, y, 120f, Row - 2f), "Apply"))
                PlinkoModule.SetLimits(_min, _max);
            GUI.enabled = oldEnabled;
            if (GUI.Button(new Rect(x + 130f, y, 160f, Row - 2f), "Open board"))
            {
                // The panel gives the player's controls back first; the board then takes them itself.
                _closePanel();
                PlinkoBoard.Open();
                return;
            }
            if (GUI.Button(new Rect(x + 300f, y, w - 300f, Row - 2f), "Odds"))
            {
                _odds.Open();
                return;
            }
            y += Row + 4f;

            // The kiosk: whoever places it stands where it should go and looks the way a player will face it from.
            GUI.enabled = oldEnabled && PlinkoModule.CanEditKiosk;
            if (GUI.Button(new Rect(x, y, 160f, Row - 2f), "Place cabinet here"))
            {
                var spot = PlinkoKiosk.SpotInFrontOfPlayer();
                if (spot != null) PlinkoModule.SetKiosk(spot);
                else PlinkoModule.NoKioskSpot();
            }
            if (GUI.Button(new Rect(x + 170f, y, 130f, Row - 2f), "Remove cabinet"))
                PlinkoModule.SetKiosk(null);
            GUI.enabled = oldEnabled;
            y += Row + 4f;

            var status = PlinkoModule.LimitsStatus;
            GUI.color = status.IsError ? Color.red : Color.green;
            GUI.Label(new Rect(x, y, w, Row), PlinkoEnglish.Message(NetRuntime.Clean(status.Text)));
            GUI.color = oldColor;
            y += Row + 6f;

            // Local output latency depends on each player's device. This row never sends a setting.
            AudioLeadRow.Draw(x, y, w, Row, "Advance late audio");
            y += Row + 2f;
            GUI.Label(new Rect(x, y, w, Row), "0–150 ms · Applies to new rounds on this device. Resets on exit.");
            y += Row + 5f;

            GUI.color = Color.grey;
            GUI.Label(new Rect(x, y, w, Row * 2f),
                "The net amount is settled once when the host sends the result. Payouts round down. "
                + "Place the cabinet in front of you and press E to open the board.");
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            NetRuntime.ErrorOnce("Plinko tab", e);
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }
}
