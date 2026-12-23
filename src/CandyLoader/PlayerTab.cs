using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Modules;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// What F8 shows in somebody else's game: the player's role, the board, the rules in force (read-only) and this
/// device's sound timing. Fixed-rect IMGUI only. Draw never throws.
/// </summary>
internal sealed class PlayerTab
{
    private const float Line = 24f;
    private const int MaxEvents = 4;

    private readonly Action _closePanel;
    private readonly PlinkoOddsPanel _odds = new(readOnly: true);
    private bool _errorLogged;

    public PlayerTab(Action closePanel)
    {
        _closePanel = closePanel;
        NetRuntime.StateApplied += entry => { if (entry.Key == PlinkoNet.OddsKey) _odds.Invalidate(); };
        NetRuntime.Vanilla += _odds.Close;
    }

    public void Reset() => _odds.Close();

    public void Draw(Rect area)
    {
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            var client = NetRuntime.Client;
            if (client == null)
            {
                GUI.color = Color.yellow;
                GUI.Label(area, "Bu oyunda CandyLoader bağlantısı yok. Modlu özellikler kapalı.");
                return;
            }
            if (client.Phase == ClientPhase.Joined && _odds.IsOpen)
            {
                _odds.Draw(area);
                return;
            }
            float y = client.Phase == ClientPhase.Joined ? DrawJoined(area, client, oldEnabled) : DrawWaiting(area, client.Phase);
            DrawEvents(area, y);
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            NetRuntime.ErrorOnce("oyuncu ekranı", e);
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    private static float DrawWaiting(Rect area, ClientPhase phase)
    {
        (GUI.color, string text) = phase switch
        {
            ClientPhase.VanillaHost => (Color.yellow, "Bu sunucuda CandyLoader yok. Modlu özellikler kapalı."),
            ClientPhase.Rejected => (Color.red, "Sunucu katılımı reddetti. Nedeni aşağıda."),
            _ => (Color.yellow, "Sunucuya bağlanılıyor…"),
        };
        GUI.Label(new Rect(area.x, area.y, area.width, Line), text);
        GUI.color = Color.white;
        return area.y + Line + 8f;
    }

    private float DrawJoined(Rect area, ClientSession client, bool enabled)
    {
        float x = area.x, w = area.width, y = area.y;
        GUI.color = Color.cyan;
        GUI.Label(new Rect(x, y, w, Line), PanelText.GuestHeader(NetRuntime.Clean(client.RoleName)));
        GUI.color = Color.white;
        y += Line;
        GUI.Label(new Rect(x, y, w, Line * 2f), PanelText.Permissions(client.Can));
        y += Line * 2f + 4f;

        GUI.color = Color.cyan;
        GUI.Label(new Rect(x, y, w, Line), "Plinko");
        GUI.color = Color.white;
        y += Line;
        var limits = PlinkoModule.Limits;
        GUI.Label(new Rect(x, y, w, Line), "Top başına en az " + PanelText.Amount(limits.Min)
            + "  ·  Tur başına en fazla " + PanelText.Amount(limits.Max));
        y += Line + 2f;
        bool canPlay = client.Can(PlinkoNet.FeaturePlay);
        GUI.enabled = enabled && canPlay;
        if (GUI.Button(new Rect(x, y, 200f, 30f), canPlay ? "Tahtayı aç" : "Plinko sana kapalı"))
        {
            // The panel gives the player's controls back first; the board then takes them itself.
            _closePanel();
            PlinkoBoard.Open();
            return y;
        }
        GUI.enabled = enabled;
        if (GUI.Button(new Rect(x + 210f, y, 160f, 30f), "Oranları gör")) _odds.Open();
        y += 38f;

        GUI.color = Color.cyan;
        GUI.Label(new Rect(x, y, w, Line), "Slot makinesi");
        GUI.color = Color.white;
        y += Line;
        GUI.Label(new Rect(x, y, w, Line * 2f), "Bahisler: " + string.Join(", ", SlotModule.CurrentList().Select(PanelText.Amount)));
        y += Line * 2f + 4f;

        AudioLeadRow.Draw(x, y, w, 26f, "Geç gelen sesi öne al");
        return y + 34f;
    }

    private static void DrawEvents(Rect area, float y)
    {
        GUI.color = Color.grey;
        GUI.Label(new Rect(area.x, y, area.width, Line), "Son olaylar:");
        y += Line;
        foreach (string line in NetRuntime.RecentEvents.TakeLast(MaxEvents))
        {
            GUI.Label(new Rect(area.x, y, area.width, 20f), line);
            y += 20f;
        }
    }
}
