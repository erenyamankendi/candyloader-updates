#if CANDY_ART
using CandyLoader.Logic;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>The owner's room: the way in for other shops' players, what was done, and what happened.</summary>
internal sealed partial class PhonePages
{
    private const int EventLines = 6;

    private IReadOnlyList<string> _addresses = Array.Empty<string>();
    private int _address;

    /// <summary>The network may have changed since last time; the chosen address stays if it still exists.</summary>
    private void ReadAddresses()
    {
        if (NetRuntime.IsGuest) return;
        string? chosen = _address < _addresses.Count ? _addresses[_address] : null;
        _addresses = IpGate.LocalAddresses();
        _address = 0;
        for (int i = 0; i < _addresses.Count; i++)
            if (_addresses[i] == chosen) _address = i;
    }

    private static string NameOf(string raw)
    {
        string name = NetRuntime.Clean(raw).Trim();
        return name.Length == 0 ? "?" : PhoneText.Shorten(name, 20);
    }

    // ---- room ----

    private void DrawRoom()
    {
        bool open = IpGate.IsOpen;
        Sheet(79, 156);
        _ui.Text("Davet kodu", 26, 107, 16, Soft);
        _ui.Text("Steam ↔ Xbox", 294, 107, 13, Soft, 700, Right, 120);
        // The code carries the password, so it goes to the clipboard and never on the screen.
        Mid(open ? "Hazır" : "Kapalı", 145, 32, open ? Green : Soft, 800);
        if (open) Button("Kodu kopyala", 22, 177, 276, 44, CopyInvite, Look.Ink);
        else Button("Çapraz oyunu aç", 22, 177, 276, 44, NetRuntime.Host == null ? null : OpenGate, Look.Ink);
        Button("Duyuru yap", 10, 247, 146, 50, NetRuntime.Host == null ? null : OpenCall, Look.Main, 17);
        Button("İşlem kaydı", 164, 247, 146, 50, NetRuntime.RoomBook == null ? null : () =>
        {
            Go(Page.Room, Sub.Log);
            _logPage = _logFilter = 0;
        }, Look.Light, 17);
        Button("Bağlantı ve olaylar     ›", 10, 307, 300, 45, () =>
        {
            Go(Page.Room, Sub.Link);
            ReadAddresses();
        }, Look.Light, 17);

        Sheet(364, 148);
        var here = Everybody.Where(p => p.Online).ToList();
        _ui.Text("Odada", 25, 387, 19, Black, 700, Left, 120);
        _ui.Text(1 + here.Count + " kişi", 294, 387, 17, Soft, 700, Right, 90);
        Dash(406);
        for (int i = 0; i < 3 && i < here.Count; i++)
        {
            bool more = i == 2 && here.Count > 3;
            _ui.Text(more ? "ve " + (here.Count - 2) + " kişi daha" : NameOf(here[i].Name), 25, 424 + i * 25, 16, Black, 600, Left, 135);
            if (!more) _ui.Text(NetRuntime.Clean(here[i].Platform) + " · " + PanelText.PingText(here[i].RttMs), 270, 424 + i * 25, 14, Soft, 600, Right, 105);
        }
        if (here.Count == 0) Mid("Odada yalnız sen varsın.", 446, 15, Soft, 500);
        _ui.Text("›", 288, 446, 26, Green, 700, Middle, 20);
        _ui.Hit(12, 366, 296, 138, () =>
        {
            Go(Page.People);
            _tab = Tab.People;
        });
    }

    private void OpenGate()
    {
        if (!IpGate.CodeJoinSupported)
        {
            Tell("Açılamadı", IpGate.NoCodeJoin);
            return;
        }
        ReadAddresses();
        if (IpGate.Open(out var error)) Note("Çapraz oyun açık");
        else Tell("Açılamadı", NetRuntime.Clean(error ?? IpGate.OpenFailed));
    }

    private void CopyInvite()
    {
        ReadAddresses();
        if (_addresses.Count == 0)
        {
            Tell("Kopyalanamadı", "Bu bilgisayarın adresi bulunamadı.");
            return;
        }
        Copied(IpGate.CopyInvite(_addresses[_address], out var error), error);
    }

    private void Copied(bool done, string? error)
    {
        if (done) Note("Davet kodu kopyalandı");
        else Tell("Kopyalanamadı", NetRuntime.Clean(error ?? IpGate.CopyFailed));
    }

    private void DrawLink()
    {
        if (NetRuntime.IsGuest)
        {
            DrawEvents(79, 433, 13);
            return;
        }
        bool open = IpGate.IsOpen;
        Sheet(79, 199);
        _ui.Text("Koddaki adres", 25, 103, 14, Soft);
        if (_addresses.Count > 0) _address %= _addresses.Count;
        _ui.Text(_addresses.Count == 0 ? "Bulunamadı" : NetRuntime.Clean(_addresses[_address]), 25, 125, 19, Green, 700, Left, 165);
        Button(_addresses.Count == 0 ? "Yenile" : "Sıradaki " + (_address + 1) + "/" + _addresses.Count, 202, 94, 96, 42, () =>
        {
            int next = _address + 1;
            _addresses = IpGate.LocalAddresses();
            _address = _addresses.Count == 0 ? 0 : next % _addresses.Count;
        }, Look.Soft, 14);
        Button("Panodaki adresle kod üret", 22, 147, 276, 44, open ? () =>
            Copied(IpGate.CopyInviteFromClipboardAddress(out var error), error) : null, Look.Ink);
        Button("Kodu yenile", 22, 201, 134, 44, open ? () =>
        {
            if (IpGate.NewPassword().Length > 0) Note("Kod yenilendi, yeniden kopyala");
            else Tell("Yenilenemedi", IpGate.ClosedText);
        } : null);
        Button("Kapıyı kapat", 164, 201, 134, 44, open ? () =>
        {
            IpGate.Close();
            Note("Çapraz oyun kapalı");
        } : null, Look.Bad);

        DrawEvents(290, 222, EventLines);
    }

    private void DrawEvents(float top, float height, int lines)
    {
        Sheet(top, height);
        _ui.Text("Son olaylar", 25, top + 25, 19, Black, 700);
        var events = NetRuntime.RecentEvents;
        if (events.Count == 0) Mid("Henüz olay yok", top + 110, 16, Soft, 500);
        int first = Math.Max(0, events.Count - lines);
        for (int i = first; i < events.Count; i++)
        {
            int row = events.Count - 1 - i; // newest on top
            if (row % 2 == 0) _ui.Box(21, top + 46 + row * 28, 278, 27, Stripe, 4);
            _ui.Text(PhoneText.Shorten(NetRuntime.Clean(events[i]), 60), 26, top + 59.5f + row * 28, 13, Black, 500, Left, 268);
        }
    }
}
#endif
