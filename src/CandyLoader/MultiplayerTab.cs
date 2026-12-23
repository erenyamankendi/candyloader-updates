using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// The "Çok oyunculu" tab of the F8 panel. Fixed-rect IMGUI only (no GUILayout, no text fields). Every text that
/// came from a peer goes through NetRuntime.Clean. The invite password is never drawn: the tab only copies the
/// invite code to the clipboard. Draw never throws.
/// </summary>
internal sealed class MultiplayerTab
{
    private const float Line = 24f;
    private const float ButtonH = 26f;
    private const int MaxRows = 5;   // this player plus four guests; more are counted in a line
    private const int MaxEvents = 5;

    private StatusLine _status = StatusLine.Ok("");
    private IReadOnlyList<string> _addresses = Array.Empty<string>();
    private int _addressIndex;
    private bool _errorLogged;

    /// <summary>Called when the panel opens: re-reads the machine's addresses and clears the status.</summary>
    public void Reset()
    {
        _status = StatusLine.Ok("");
        _addressIndex = 0;
        RefreshAddresses();
    }

    private void RefreshAddresses()
    {
        _addresses = IpGate.LocalAddresses();
        if (_addressIndex >= _addresses.Count) _addressIndex = 0;
    }

    /// <summary>area: the tab's content rectangle in screen coordinates. Never throws into OnGUI.</summary>
    public void Draw(Rect area)
    {
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            var host = NetRuntime.Host;
            var client = NetRuntime.Client;
            var view = PanelText.ViewFor(host != null, client != null, client?.Phase ?? ClientPhase.Idle);
            float eventsY = area.y;
            switch (view)
            {
                case MultiplayerView.Host: eventsY = DrawHost(area, host!); break;
                case MultiplayerView.Menu: eventsY = DrawMenu(area); break;
                default: return; // a guest has PlayerTab instead
            }
            DrawEvents(area, eventsY);
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            NetRuntime.ErrorOnce("çok oyunculu sekmesi", e);
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    // ---- Host ----

    private float DrawHost(Rect area, HostSession host)
    {
        float x = area.x, w = area.width, y = area.y;
        bool open = IpGate.IsOpen;
        GUI.Label(new Rect(x, y, w, Line), PanelText.HostHeader(NetRuntime.WorldName, open));
        y += Line + 2f;
        GUI.Label(new Rect(x, y, w, Line), "Oyuncular · Roller ve izinler Kullanıcılar sekmesinde.");
        y += Line;

        // This player first, then every known connection.
        GUI.Label(new Rect(x, y, 330f, Line),
            PanelText.PlayerRow("Sen", NetRuntime.Platform, ScheduleAccess.Catalog.Admin.Name, 0, accepted: true, isSelf: true));
        y += ButtonH;
        var guests = host.Guests;
        int shown = 0;
        foreach (var g in guests)
        {
            if (shown >= MaxRows - 1) break;
            shown++;
            GUI.Label(new Rect(x, y, 330f, Line),
                PanelText.PlayerRow(NetRuntime.Clean(g.Name), NetRuntime.Clean(g.Platform), g.RoleName, g.RttMs, g.Accepted));
            if (GUI.Button(new Rect(x + 460f, y, w - 460f, Line), "At"))
            {
                bool kicked = NetRuntime.HostKick(g.ConnId);
                _status = kicked ? StatusLine.Ok("Oyuncu çıkarıldı.") : StatusLine.Error("Oyuncu çıkarılamadı.");
            }
            y += ButtonH;
        }
        if (guests.Count > shown)
            GUI.Label(new Rect(x, y, w, Line), "… ve " + (guests.Count - shown).ToString(System.Globalization.CultureInfo.InvariantCulture) + " bağlantı daha");
        // The player block always takes MaxRows rows, so the buttons below never move.
        y = area.y + Line + 2f + Line + MaxRows * ButtonH + 6f;

        if (GUI.Button(new Rect(x, y, 200f, ButtonH), open ? "Çapraz oyunu kapat" : "Çapraz oyunu aç"))
            OnToggleGate(open);
        GUI.enabled = open;
        if (GUI.Button(new Rect(x + 206f, y, 180f, ButtonH), "Davet kodunu kopyala"))
            OnCopyInvite();
        if (GUI.Button(new Rect(x + 392f, y, w - 392f, ButtonH), "Kodu yenile"))
            OnRenew();
        y += ButtonH + 6f;

        if (GUI.Button(new Rect(x, y, 260f, ButtonH), "Panodaki adresle kod üret"))
            OnCopyFromClipboard();
        GUI.enabled = true;
        string addressText = _addresses.Count == 0
            ? "Adres bulunamadı"
            : "Adres: " + NetRuntime.Clean(_addresses[_addressIndex]) + " (" + (_addressIndex + 1) + "/" + _addresses.Count + ")";
        if (GUI.Button(new Rect(x + 266f, y, w - 266f, ButtonH), addressText))
        {
            RefreshAddresses();
            if (_addresses.Count > 0) _addressIndex = (_addressIndex + 1) % _addresses.Count;
        }
        y += ButtonH + 4f;

        DrawStatus(x, y, w);
        return y + Line + 6f;
    }

    private void OnToggleGate(bool open)
    {
        if (open)
        {
            IpGate.Close();
            _status = StatusLine.Ok(IpGate.ClosedText);
            return;
        }
        if (!IpGate.CodeJoinSupported)
        {
            // Nobody on this game version could use the code, so the gate is not opened for nothing.
            _status = StatusLine.Error(IpGate.NoCodeJoin);
            return;
        }
        RefreshAddresses();
        _status = IpGate.Open(out var error)
            ? StatusLine.Ok(IpGate.OpenText)
            : StatusLine.Error(NetRuntime.Clean(error ?? IpGate.OpenFailed));
    }

    private void OnCopyInvite()
    {
        if (_addresses.Count == 0) RefreshAddresses();
        if (_addresses.Count == 0)
        {
            _status = StatusLine.Error("Yerel adres bulunamadı; panodaki adresle kod üret.");
            return;
        }
        _status = IpGate.CopyInvite(_addresses[_addressIndex], out var error)
            ? StatusLine.Ok("Davet kodu panoya kopyalandı.")
            : StatusLine.Error(NetRuntime.Clean(error ?? IpGate.CopyFailed));
    }

    private void OnCopyFromClipboard()
    {
        _status = IpGate.CopyInviteFromClipboardAddress(out var error)
            ? StatusLine.Ok("Davet kodu panoya kopyalandı.")
            : StatusLine.Error(NetRuntime.Clean(error ?? IpGate.CopyFailed));
    }

    private void OnRenew()
    {
        // The new password is never shown; the invite code is copied again to pass it on.
        string password = IpGate.NewPassword();
        _status = password.Length > 0
            ? StatusLine.Ok("Davet şifresi yenilendi; yeni kodu kopyala.")
            : StatusLine.Error(IpGate.ClosedText);
    }

    // ---- Main menu ----

    private float DrawMenu(Rect area)
    {
        float x = area.x, w = area.width, y = area.y;
        GUI.Label(new Rect(x, y, w, Line), "Ana menü: panodaki davet koduyla bir oyuna katıl.");
        y += Line + 6f;
        if (GUI.Button(new Rect(x, y, 260f, 30f), "Panodaki davetle katıl"))
        {
            bool started = IpGate.JoinFromClipboard(out var status);
            _status = started ? StatusLine.Ok(status) : StatusLine.Error(status);
        }
        y += 30f + 6f;

        // IpGate.JoinStatus follows the join; the click's own result is shown until it has something to say.
        string? join = IpGate.JoinStatus;
        if (!string.IsNullOrEmpty(join))
        {
            GUI.color = join == IpGate.Connecting ? Color.yellow : Color.red;
            GUI.Label(new Rect(x, y, w, Line), "Durum: " + NetRuntime.Clean(join));
            GUI.color = Color.white;
        }
        else
        {
            DrawStatus(x, y, w);
        }
        return y + Line + 6f;
    }

    // ---- Shared ----

    private void DrawStatus(float x, float y, float w)
    {
        GUI.color = _status.IsError ? Color.red : Color.green;
        GUI.Label(new Rect(x, y, w, Line), NetRuntime.Clean(_status.Text));
        GUI.color = Color.white;
    }

    private static void DrawEvents(Rect area, float y)
    {
        GUI.Label(new Rect(area.x, y, area.width, Line), "Son olaylar:");
        y += Line;
        var events = NetRuntime.RecentEvents;
        int start = Math.Max(0, events.Count - MaxEvents);
        for (int i = start; i < events.Count; i++)
        {
            GUI.Label(new Rect(area.x, y, area.width, 20f), NetRuntime.Clean(events[i]));
            y += 20f;
        }
    }
}
