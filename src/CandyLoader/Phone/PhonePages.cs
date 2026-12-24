#if CANDY_ART
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Modules;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>
/// What the phone app shows: the "Noel" design on live data. It keeps only what is being edited; every value comes
/// from the modules and every change goes through them, so the host's rules and permissions stay where they were.
/// Measures are the design's own, on a 320 x 586 sheet.
/// </summary>
internal sealed partial class PhonePages
{
    private enum Page { Table, Plinko, Slot, Guide, People, Room } // also the order of the tabs and of PhoneArt.Icons
    private enum Sub { None, Odds, Sound, Ladder, Link, Card, Warn, Ban, Past, Call, Log, Step, Goal }
    private enum Ask { None, Role, Kick, Forget, Pending, Lift, Clock, Message }

    private static readonly Color32 Green = Hex(0x0D3D34), Deep = Hex(0x092D29), Black = Hex(0x15352D), Mint = Hex(0x7AE7A8),
        Paper = Hex(0xFFF3D6), Sand = Hex(0xEDE1C4), Soft = Hex(0x475E4F), Pink = Hex(0xFF8DBA), Red = Hex(0xA12E47),
        White = Hex(0xFFFFF5), Pill = Hex(0x205447), Stripe = Hex(0xF2E6CA), Chosen = Hex(0x18493F), Idle = Hex(0xDFEDE3),
        Off = Hex(0xD7D2C2), OffInk = Hex(0x49544D), DashInk = Hex(0xB7AF94), SwitchOff = Hex(0x857F70),
        Dim = new(6, 30, 26, 201), Full = new(255, 255, 255, 255);

    private const TextAnchor Left = TextAnchor.MiddleLeft, Middle = TextAnchor.MiddleCenter, Right = TextAnchor.MiddleRight;
    private const double CommitAfter = .7; // a run of taps on − and + is saved and sent once
    private const double NoteSeconds = 2.6;

    private static readonly string[] PageNames = { "Masa", "Plinko", "Slot", "Rehber", "Kişiler", "Oda" };

    private Ui _ui = null!;
    private Page _page;
    private Sub _sub;
    private Ask _ask;
    private string _note = "";
    private double _noteUntil;
    private (string Title, string Text, string Foot) _message;
    private string? _shownWarning;
    private bool _dirty = true;
    private int _stamp;
    private double _drawnAt;

    /// <summary>The owner has the list of people in front of them.</summary>
    public bool UsersSeen => _page == Page.People && _sub == Sub.None && _tab == Tab.People && NetRuntime.Host != null;

    public PhonePages()
    {
        // Changes made elsewhere replace what is shown, except a value the player is changing right now.
        NetRuntime.StateApplied += entry =>
        {
            if (entry.Key == PlinkoNet.Key) _limits.Release();
            else if (entry.Key == SlotNet.Key) _slot.Release();
            else if (entry.Key == PlinkoNet.OddsKey && (_oddsSent || !_oddsTouched))
            {
                _weights = null;
                _oddsTouched = _oddsSent = false;
            }
            _dirty = true;
        };
        NetRuntime.RequestDone += answer =>
        {
            Answered(answer);
            _dirty = true;
        };
        NetRuntime.Vanilla += () =>
        {
            _limits.Drop();
            _slot.Drop();
            _weights = null;
            _oddsTouched = _oddsSent = false;
            _ask = Ask.None;
            _sub = Sub.None;
            _followPlinko = _followSlot = false;
            _roleSeen = "";
            _asked.Clear();
            _who = "";
            _tab = Tab.People;
            Typing.Cancel();
            _dirty = true;
        };
    }

    private static Color32 Hex(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    // ---- moving around ----

    public void Opened(bool newPeople)
    {
        bool unread = _ask == Ask.Message; // an answer that came while the app was closed
        Go(newPeople && NetRuntime.Host != null ? Page.People : Page.Table);
        if (unread) _ask = Ask.Message;
        _tab = Tab.People;
        _peoplePage = _banPage = 0;
        if (NetRuntime.RoomBook?.Loss != null) _shownWarning = null;
        if (!_followPlinko) PlinkoModule.ClearLimitsStatus();
        ReadAddresses();
    }

    /// <summary>One step back. False when there is nothing left to step back to.</summary>
    public bool Back()
    {
        if (Typing.Active) { Typing.Cancel(); return true; }
        if (Typing.JustEnded) return true; // the same Esc
        if (_ask != Ask.None) { _ask = Ask.None; return true; }
        if (Blocked() != null || Guest && NetRuntime.GuestRoom.Warning != null) return false;
        if (_sub != Sub.None) { StepBack(); return true; }
        if (_page != Page.Table) { Go(Page.Table); return true; }
        return false;
    }

    private void StepBack()
    {
        if (_sub is Sub.Warn or Sub.Ban or Sub.Past) ToCard(); else Go(_page);
    }

    private void Go(Page page, Sub sub = Sub.None)
    {
        Typing.Cancel();
        _ask = Ask.None;
        Flush(); // may answer with a message, which then stays
        var before = _page;
        _page = page;
        _sub = sub;
        if (page == Page.Guide && page != before) _guideNext = 0;
        if (sub != Sub.Odds) { _weights = null; _oddsTouched = _oddsSent = false; }
        _dirty = true;
    }

    /// <summary>Whether anything on the page can have changed since it was drawn.</summary>
    public bool Stale(double now)
    {
        if (_note.Length > 0 && now >= _noteUntil) { _note = ""; _dirty = true; }
        if (ReadGuide(now)) _dirty = true;
        if (_dirty || now - _drawnAt >= 2) return true;
        return _stamp != Stamp();
    }

    private static int Stamp()
    {
        var clock = PhoneApp.GameClock();
        return HashCode.Combine(NetRuntime.Revision, PlinkoModule.Ledger.Revision, clock, IpGate.IsOpen,
            PlinkoModule.Phase, PlinkoKiosk.Placed, NetRuntime.SaveWarning);
    }

    private void Note(string text)
    {
        _note = text;
        _noteUntil = PhoneApp.Now + NoteSeconds;
        _dirty = true;
    }

    private void Tell(string title, string text, string foot = "")
    {
        _message = (title, text, foot);
        _ask = Ask.Message;
        _dirty = true;
    }

    private void Tell(StatusLine line)
    {
        if (line.Text.Length == 0) return;
        string text = PhoneText.Plinko(NetRuntime.Clean(line.Text)).Trim();
        if (!line.IsError) Note(text.TrimEnd('.'));
        else if (line == PanelText.InMemory) Tell("Kaydedilemedi", "Ayar şu an geçerli ama dosyaya yazılamadı.", "Yeniden denenecek.");
        else Tell(NetRuntime.IsGuest ? "İstek reddedildi" : "Değiştirilemedi", text, "Geçerli ayarlar korundu.");
    }

    // ---- drawing ----

    public void Draw(Ui ui)
    {
        _ui = ui;
        _dirty = false;
        _drawnAt = PhoneApp.Now;
        _stamp = Stamp();
        bool guest = NetRuntime.IsGuest;
        // The right to a page can go while it is open.
        if (!Shows(_page, guest))
        {
            Typing.Cancel();
            _page = Page.Table;
            _sub = Sub.None;
            if (_ask != Ask.Message) _ask = Ask.None;
        }
        // Whoever the page was about may be gone, or the right to do it: settled before anything is drawn.
        if (_sub is Sub.Card or Sub.Warn or Sub.Ban or Sub.Past && Person(_who) == null) Go(Page.People);

        ReadGuide(_drawnAt);
        if (_sub == Sub.Step && Guide.Plan?.Step(_stepItem) == null) Go(Page.Guide);
        Header(guest);
        if (_sub == Sub.Odds) DrawOdds();
        else if (_sub == Sub.Sound) DrawSound();
        else if (_sub == Sub.Ladder) DrawLadder();
        else if (_sub == Sub.Link) DrawLink();
        else if (_sub == Sub.Card) DrawPersonCard();
        else if (_sub == Sub.Warn) DrawWarn();
        else if (_sub == Sub.Ban) DrawBan();
        else if (_sub == Sub.Past) DrawLog(_who);
        else if (_sub == Sub.Call) DrawCall();
        else if (_sub == Sub.Log) DrawLog("");
        else if (_sub == Sub.Step) DrawStep();
        else if (_sub == Sub.Goal) DrawGoal();
        else switch (_page)
        {
            case Page.Table: if (guest) DrawCard(); else DrawHouse(); break;
            case Page.Plinko: DrawPlinko(); break;
            case Page.Slot: DrawSlot(); break;
            case Page.Guide: DrawGuide(); break;
            case Page.People: DrawPeople(); break;
            default: DrawRoom(); break;
        }
        Navigation(guest);

        // A save problem is told once; it stays in the events of the room page.
        string? warning = NetRuntime.SaveWarning;
        if (warning == null) _shownWarning = null;
        else if (warning != _shownWarning && _ask == Ask.None)
        {
            _shownWarning = warning;
            Tell("Dikkat", NetRuntime.Clean(warning));
            _dirty = false;
        }

        if (_note.Length > 0)
        {
            _ui.Box(6, 26, 308, 48, Mint, 10, blocks: true);
            Mid(_note, 50, 16, Black);
        }
        if (Typing.Active) DrawTyping();
        else if (_ask != Ask.None) DrawAsk();
        else if (DrawWarning()) { }
        else if (Blocked() is { } why)
        {
            Cover(why.Title, why.Text, "", "!", Pink);
            Button("Geri dön", 22, 370, 276, 48, () => PhoneApp.Back());
        }
    }

    /// <summary>Why a guest cannot use the app now, or null.</summary>
    private static (string Title, string Text)? Blocked()
    {
        if (!NetRuntime.IsGuest) return null;
        return NetRuntime.Client?.Phase switch
        {
            ClientPhase.Joined => null,
            ClientPhase.VanillaHost => ("Bağlantı yok", "Bu oyunun sahibinde CandyLoader yok."),
            ClientPhase.Rejected => ("Bağlantı yok", "Oda bağlantıyı kabul etmedi. " + LastEvent()),
            null => ("Bağlantı yok", "CandyLoader bağlantısı bu oyunda kapalı."),
            _ => ("Bağlanıyor…", "Oda yanıtı bekleniyor."),
        };
    }

    private static string LastEvent()
    {
        var events = NetRuntime.RecentEvents;
        return events.Count == 0 ? "" : PhoneText.Shorten(NetRuntime.Clean(events[events.Count - 1]), 160);
    }

    /// <summary>The guest's own role; the host wrote the text.</summary>
    private static string GuestRole() => PhoneText.Shorten(NetRuntime.Clean(NetRuntime.Client?.RoleName ?? "").Trim(), 20);

    private void Header(bool guest)
    {
        _ui.Box(0, 0, 320, 587, Green, blocks: true);
        _ui.Box(0, 0, 320, 21, Deep);
        if (PhoneApp.GameClock() is { } clock) _ui.Text(PhoneText.Clock(clock.Time, clock.Day), 10, 11, 13, White, 700);
        _ui.Text("5G", 310, 11, 13, White, 700, Right);
        if (_sub != Sub.None)
        {
            Button("‹", 10, 28, 44, 43, StepBack, Look.Ink, 32);
            string title = _sub switch
            {
                Sub.Odds => "Bölme oranları",
                Sub.Sound => "Ses gecikmesi",
                Sub.Ladder => "Bahis listesi",
                Sub.Card => NameOf(Person(_who)?.Name ?? ""),
                Sub.Warn => "Uyar",
                Sub.Ban => "Yasakla",
                Sub.Past => "Geçmişi",
                Sub.Call => "Duyuru",
                Sub.Log => "İşlem kaydı",
                Sub.Step => Item(_stepItem),
                Sub.Goal => "Hedef seç",
                _ => guest ? "Son olaylar" : "Bağlantı",
            };
            _ui.Text(title, 61, 50, 22, White, 800, Left, _sub == Sub.Odds ? 154 : 247);
            return;
        }
        _ui.Text("CandyLoader", 15, 49, 22, White, 700, Left, 194);
        _ui.Box(227, 35, 82, 29, Pill, 14);
        string role = guest ? GuestRole() : "Sahip";
        _ui.Text((role.Length > 0 ? role : "Misafir") + (guest ? "  ›" : ""), 268, 49.5f, 14, Mint, 700, Middle, 75);
        if (guest) _ui.Hit(222, 28, 92, 43, () => Go(_page, Sub.Link), 14);
    }

    private static bool Shows(Page page, bool guest) => page switch
    {
        Page.Guide => GuideOpen,
        Page.People => !guest || Staff,
        Page.Room => !guest,
        _ => true,
    };

    private void Navigation(bool guest)
    {
        _ui.Box(0, 524, 320, 63, Deep, blocks: true);
        var tabs = Enum.GetValues<Page>().Where(p => Shows(p, guest)).ToList();
        float w = 320f / tabs.Count;
        for (int i = 0; i < tabs.Count; i++)
        {
            var page = tabs[i];
            float x = i * w, c = x + w / 2;
            bool here = page == _page;
            var ink = here ? Mint : Idle;
            if (here)
            {
                _ui.Box(x + 6, 524, w - 12, 4, Mint, 2);
                _ui.Box(x + 4, 531, w - 8, 51, Chosen, 9);
            }
            const float size = 25 * .93f;
            _ui.Picture(PhoneArt.Icons[(int)page], c - size / 2, 547 - size / 2, size, size, ink);
            _ui.Text(PageNames[(int)page], c, 571, 14, ink, 700, Middle, w - 4);
            _ui.Hit(x, 524, w, 62, () => Go(page));
        }
    }

    // ---- the design's parts ----

    private enum Look { Main, Pink, Ink, Bad, Soft, Light }

    private void Button(string text, float x, float y, float w, float h, Action? click, Look look = Look.Soft, float size = 16)
    {
        var (back, ink) = click == null ? (Off, OffInk) : look switch
        {
            Look.Main => (Mint, Black),
            Look.Pink => (Pink, Black),
            Look.Ink => (Green, White),
            Look.Bad => (Red, White),
            Look.Soft => (Sand, Black),
            _ => (Paper, Black),
        };
        _ui.Box(x, y, w, h, back, 10);
        _ui.Text(text, x + w / 2, y + h / 2, size, ink, 700, Middle, w - 12);
        if (click != null) _ui.Hit(x, y, w, h, click);
    }

    private void Step(float x, float y, int direction, Action? click) =>
        Button(direction > 0 ? "+" : "−", x, y, 44, 43, click, Look.Ink, 24);

    private void Sheet(float y, float h)
    {
        _ui.Box(10, y, 300, h, Paper, 13);
        _ui.Picture(PhoneArt.Holes, 22, y + h - 6, 276, 12, Green);
    }

    private void Dash(float y) => _ui.Picture(PhoneArt.Dashes, 25, y - 3, 270, 6, DashInk);

    private void Seam(float y)
    {
        Dash(y);
        _ui.Dot(10, y, 7, Green);
        _ui.Dot(310, y, 7, Green);
    }

    private void Mid(string text, float y, float size, Color32 ink, int weight = 700, float max = 282) =>
        _ui.Text(text, 160, y, size, ink, weight, Middle, max);

    private void PermissionRow(string text, float y, bool on, Action? toggle)
    {
        _ui.Text(text, 24, y, 16, Black, 600, Left, toggle != null ? 168 : 188);
        if (toggle == null)
        {
            _ui.Picture(on ? PhoneArt.Check : PhoneArt.Minus, 216.5f, y - 8, 16, 16, Green);
            _ui.Text(on ? "Açık" : "Kapalı", 293, y, 15, on ? Green : Soft, 700, Right, 56);
            return;
        }
        _ui.Text(on ? "Açık" : "Kapalı", 240, y, 14, Soft, 700, Right, 49);
        _ui.Box(247, y - 13, 48, 26, on ? Green : SwitchOff, 13);
        _ui.Dot(247 + (on ? 35 : 13), y, 9, White);
        _ui.Hit(19, y - 23, 282, 46, toggle);
    }

    // ---- questions and messages ----

    private void Cover(string title, string text, string foot, string sign, Color32 ink, float height = 307)
    {
        _ui.Box(0, 0, 320, 587, Dim, blocks: true);
        Sheet(135, height);
        _ui.Dot(160, 172, 21, ink);
        Mid(sign, 172, 27, Black);
        Mid(title, 219, 21, Black);
        _ui.Paragraph(text, 24, 246, 272, _ask is Ask.Message or Ask.None ? 118 : 44, 16, Soft);
        if (foot.Length > 0) Mid(foot, _ask == Ask.Message ? 352 : 295, 14, Soft, 600);
    }

    private void Leave() => _ask = Ask.None;

    private void DrawAsk()
    {
        if (DrawRoomAsk()) return;
        string cancel = "Vazgeç";
        switch (_ask)
        {
            case Ask.Clock:
                Cover("Saat ilerletilsin mi?", "Saat, açılışa ilerleyecek.", "Geçen süre geri alınamaz.", "!", Pink);
                Button("Saati ilerlet", 22, 310, 276, 49, () =>
                {
                    Leave();
                    string done = GameClock.SkipToCasinoOpening(out bool failed);
                    if (failed) Tell("Saat değişmedi", done); else Note(done.TrimEnd('.'));
                }, Look.Bad);
                break;
            default:
                Cover(_message.Title, _message.Text, _message.Foot, "!", Pink);
                cancel = "Tamam";
                // Only this button counts as read; closed in another way it is told again next time.
                if (NetRuntime.RoomBook?.Loss is { } loss && _message.Text == NetRuntime.Clean(loss))
                {
                    Button(cancel, 22, 370, 276, 48, () =>
                    {
                        Leave();
                        NetRuntime.RoomBook?.ConfirmLoss();
                    });
                    return;
                }
                break;
        }
        Button(cancel, 22, 370, 276, 48, Leave);
    }

    private void Access(bool changed, string done)
    {
        if (!changed) Tell("Değiştirilemedi", "Bu değişiklik şu an yapılamıyor.");
        else if (NetRuntime.AccessWarning is { } warning) Tell("Kaydedilemedi", NetRuntime.Clean(warning));
        else Note(done);
    }
}
#endif
