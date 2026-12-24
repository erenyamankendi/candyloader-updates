#if CANDY_ART
using CandyLoader.Access.Domain;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>
/// People, bans and roles, one person's card, and what can be done from it. The owner reads the host session, a manager
/// what the host sent; the host decides every request again, so nothing here is a safeguard.
/// </summary>
internal sealed partial class PhonePages
{
    private const int BansPerPage = 4;
    private static readonly Color32 WarnPill = Hex(0xF6CBD3);
    private static readonly string[] Reasons = { "Oyunu bozma", "Kaba konuşma", "İzinsiz eşya alma", "Para israfı" };
    private static readonly string[] Calls =
        { "Kumarhane açıldı, gelin!", "5 dakika sonra kaydedip çıkıyoruz", "Herkes kumarhanede buluşsun", "Oyunu yeniden başlatacağım" };
    private static readonly (string Id, string Name)[] Spans = { ("hour", "1 saat"), ("day", "1 gün"), ("forever", "Kalıcı") };

    private enum Tab { People, Bans, Roles }

    private Tab _tab;
    private string _who = "";       // the user on the card
    private string _reason = "", _call = "", _banId = "", _typingTitle = "";
    private int _span = -1, _peoplePage, _banPage, _role, _logPage, _logFilter, _group;
    private (int Conn, long Serial, string Name) _pending; // a connection without the mod, asked about
    private readonly Dictionary<long, string> _asked = new(); // a guest's requests on their way, and what to say when done

    private static AccessCatalog Catalog => ScheduleAccess.Catalog;
    private static bool Guest => NetRuntime.IsGuest;

    private static bool Staff => !Guest || NetRuntime.Can(ScheduleAccess.Warn) || NetRuntime.Can(ScheduleAccess.Kick)
        || NetRuntime.Can(ScheduleAccess.Ban) || NetRuntime.Can(ScheduleAccess.Announce);

    private static IReadOnlyList<PersonItem> Everybody => Guest ? NetRuntime.GuestRoom.People
        : NetRuntime.Host?.People() ?? Array.Empty<PersonItem>();

    private static PersonItem? Person(string id) => Everybody.FirstOrDefault(p => p.Id == id);

    private static bool MayTouch(PersonItem p) => !Guest || p.Id != NetRuntime.GuestRoom.You
        && Catalog.RankOf(NetRuntime.Client?.RoleId) < Catalog.RankOf(p.Role);

    /// <summary>The owner's request is done at once; a guest's is answered later (Answered).</summary>
    private bool Order(string name, RoomRequest request, string done)
    {
        string? error = NetRuntime.Room(name, request, out long id);
        if (error != null)
        {
            Tell("Yapılamadı", error);
            return false;
        }
        if (Guest) _asked[id] = done; else Note(done);
        return true;
    }

    private void Answered(RequestFinished answer)
    {
        if (!_asked.Remove(answer.ReqId, out string? done)) return;
        if (answer.Ok) Shared(done);
        else Tell("Yapılamadı", NetRuntime.Clean(answer.Error ?? "Oda yanıt vermedi."));
    }

    private void Write(string title, string value, int max, Action<string> done)
    {
        _typingTitle = title;
        Typing.Begin(value, max, text => { done(text); _dirty = true; });
        if (Typing.Broken) Tell("Yazılamıyor", "Klavye okunamadı. Hazır seçenekleri kullan.");
        _dirty = true;
    }

    // ---- the page and its tabs ----

    private void DrawPeople()
    {
        var tabs = new List<(Tab Tab, string Name)> { (Tab.People, "Kişiler") };
        if (NetRuntime.Can(ScheduleAccess.Ban)) tabs.Add((Tab.Bans, "Yasaklar"));
        if (!Guest) tabs.Add((Tab.Roles, "Roller"));
        if (!tabs.Exists(t => t.Tab == _tab)) _tab = Tab.People;
        float top = 79;
        if (tabs.Count > 1)
        {
            float w = (300f - 6 * (tabs.Count - 1)) / tabs.Count;
            for (int i = 0; i < tabs.Count; i++)
            {
                var tab = tabs[i];
                Button(tab.Name, 10 + i * (w + 6), 79, w, 46, () => _tab = tab.Tab, tab.Tab == _tab ? Look.Main : Look.Light);
            }
            top = 137;
        }
        Sheet(top, 512 - top);
        if (!Guest && NetRuntime.Host == null)
        {
            Mid("Oda henüz hazır değil", 300, 19, Black);
            Mid("Kayıt yüklenince burada görünür.", 328, 15, Soft, 500);
        }
        else if (_tab == Tab.Roles) DrawRoles();
        else if (_tab == Tab.Bans) DrawBans();
        else DrawList(top);
    }

    private void DrawList(float top)
    {
        _ui.Text(Guest ? NameOf(NetRuntime.GuestRoom.Owner) : NetRuntime.LocalName, 26, top + 27, 18, Black, 600, Left, 165);
        _ui.Text("Oyun sahibi", 293, top + 27, 14, Soft, 700, Right, 95);
        Dash(top + 52);

        // Whoever has no mod yet stands first: only the owner may send away somebody nobody knows.
        var waiting = NetRuntime.Host?.Guests.Where(g => !g.Accepted).ToList() ?? new List<GuestInfo>();
        var people = Everybody;
        int all = waiting.Count + people.Count;
        bool call = Guest && NetRuntime.Can(ScheduleAccess.Announce);
        int per = call ? 3 : 4;
        _peoplePage = Pager(_peoplePage, all, per, call ? 404 : 467);
        if (call) Button("Duyuru yap", 22, 452, 276, 44, OpenCall, Look.Ink);
        if (all == 0)
        {
            Mid(Guest ? "Liste bekleniyor" : "Henüz kimse katılmadı", top + 175, 19, Black);
            if (!Guest) Mid("Arkadaşın girince burada görünür.", top + 203, 15, Soft, 500);
            return;
        }
        for (int i = 0; i < per && _peoplePage * per + i < all; i++)
        {
            int at = _peoplePage * per + i;
            float y = top + 62 + i * 66;
            if (at < waiting.Count) WaitingRow(waiting[at], y); else PersonRow(people[at - waiting.Count], y);
            if (i < per - 1 && at < all - 1) Dash(y + 61);
        }
    }

    private void WaitingRow(GuestInfo g, float y)
    {
        string name = g.Name.Length == 0 ? "Yeni oyuncu" : NameOf(g.Name);
        _ui.Text(name, 26, y + 17, 18, Black, 600, Left, 170);
        _ui.Text("◌ Mod bekleniyor", 26, y + 41, 14, Soft, 600, Left, 170);
        Button("Çıkar", 214, y + 7, 82, 44, () =>
        {
            _pending = (g.ConnId, g.Serial, name);
            _ask = Ask.Pending;
        });
    }

    private void PersonRow(PersonItem p, float y)
    {
        _ui.Text(NameOf(p.Name), 26, y + 17, 18, Black, 600, Left, 150);
        _ui.Text(p.Online ? "● Çevrimiçi · " + PanelText.PingText(p.RttMs) : "○ Çevrimdışı", 26, y + 41, 14, Soft, 600, Left, 160);
        if (Guest && p.Id == NetRuntime.GuestRoom.You)
        {
            _ui.Text("Sen", 293, y + 29, 15, Soft, 700, Right, 60);
            return;
        }
        _ui.Text("›", 290, y + 28, 26, Green, 700, Middle, 20);
        _ui.Text(Catalog.RoleName(p.Role), 270, y + (p.Warnings > 0 ? 18 : 29), 15, Black, 700, Right, 90);
        if (p.Warnings > 0)
        {
            _ui.Box(270 - 74, y + 31, 74, 22, WarnPill, 11);
            _ui.Text(p.Warnings + " uyarı", 270 - 37, y + 42.5f, 13, Red, 700, Middle, 66);
        }
        _ui.Hit(18, y, 284, 58, () =>
        {
            Go(Page.People, Sub.Card);
            _who = p.Id;
        });
    }

    /// <summary>‹ 1 / 3 › when there is more than one page. The page, kept inside what exists.</summary>
    private int Pager(int page, int count, int per, float y)
    {
        int pages = Math.Max(1, (count + per - 1) / per);
        page = Math.Clamp(page, 0, pages - 1);
        if (pages == 1) return page;
        Button("‹", 22, y, 44, 36, page > 0 ? () => Turn(-1) : null, Look.Soft, 24);
        Mid(page + 1 + " / " + pages, y + 18, 15, Soft, 600, 150);
        Button("›", 254, y, 44, 36, page < pages - 1 ? () => Turn(1) : null, Look.Soft, 24);
        return page;
    }

    private void Turn(int by)
    {
        if (_sub is Sub.Log or Sub.Past) _logPage += by;
        else if (_page == Page.Guide) _stepPage += by;
        else if (_tab == Tab.Bans) _banPage += by;
        else _peoplePage += by;
    }

    private void DrawRoles()
    {
        var roles = Catalog.GuestRoles;
        _role = Math.Clamp(_role, 0, roles.Count - 1);
        float w = 282f / roles.Count;
        for (int i = 0; i < roles.Count; i++)
        {
            int pick = i;
            Button(roles[roles.Count - 1 - i].Name, 22 + i * w, 149, w - 7, 43, () => _role = pick, i == _role ? Look.Ink : Look.Soft);
        }
        string[] groups = { "Oyun", "Oda", "Rehber" };
        for (int i = 0; i < groups.Length; i++)
        {
            int pick = i;
            float x = 22 + 94 * i;
            _ui.Text(groups[i], x + 44, 214, 16, i == _group ? Green : Soft, i == _group ? 800 : 600, Middle, 84);
            if (i == _group) _ui.Box(x + 8, 226, 72, 4, Green, 2);
            _ui.Hit(x, 197, 88, 36, () => _group = pick);
        }
        var role = roles[roles.Count - 1 - _role];
        var features = Catalog.Features.Where(f => GroupOf(f) == _group).ToList();
        bool locked = false;
        for (int i = 0; i < features.Count; i++)
        {
            var feature = features[i];
            bool can = Catalog.CanHold(role.Id, feature.Id), on = NetRuntime.Host!.RoleAllows(role.Id, feature.Id);
            locked |= !can;
            PermissionRow(feature.Name, 260 + i * 46, on, !can ? null : () =>
                Access(NetRuntime.HostSetFeature(role.Id, feature.Id, !on), role.Name + ": " + feature.Name + (on ? " kapalı" : " açık")));
        }
        Mid(locked ? "Oda izinleri bu role verilemez." : _group == 2 ? "Ortak hedef koyan rehberi de görür." : _group == 1 ? "Yalnızca alt roldekilere uygulanır." : "Bu roldeki herkese uygulanır.",
            487, 14, Soft, 500);
    }

    private static int GroupOf(Feature f) => f.Id.StartsWith(GuideNet.Id + ".", StringComparison.Ordinal) ? 2 : f.OverOthers ? 1 : 0;

    private void DrawBans()
    {
        var bans = Guest ? NetRuntime.GuestRoom.Bans : NetRuntime.Host!.Bans();
        if (bans.Count == 0)
        {
            Mid("Yasaklı kimse yok", 300, 19, Black);
            Mid("Yasakladıkların burada görünür.", 328, 15, Soft, 500);
            return;
        }
        int per = bans.Count > BansPerPage ? BansPerPage - 1 : BansPerPage;
        _banPage = Pager(_banPage, bans.Count, per, 467);
        for (int i = 0; i < per && _banPage * per + i < bans.Count; i++)
        {
            var b = bans[_banPage * per + i];
            float y = 151 + i * 84;
            _ui.Text(NameOf(b.Name), 26, y + 14, 18, Black, 600, Left, 175);
            _ui.Text(PhoneText.Left(b.UntilUtc, DateTime.UtcNow), 26, y + 37, 14, Red, 700, Left, 175);
            _ui.Text(PhoneText.Shorten(NetRuntime.Clean(b.Reason), 28) + " · " + NameOf(b.By), 26, y + 62, 14, Soft, 600, Left, 268);
            Button("Kaldır", 212, y + 4, 84, 46, b.MayLift ? () =>
            {
                _banId = b.Id;
                _ask = Ask.Lift;
            } : null);
            if (i < per - 1 && _banPage * per + i < bans.Count - 1) Dash(y + 76);
        }
    }

    // ---- one person ----

    private void DrawPersonCard()
    {
        var p = Person(_who);
        if (p == null) { Go(Page.People); DrawPeople(); return; }
        bool touch = MayTouch(p);
        string name = NameOf(p.Name), platform = NetRuntime.Clean(p.Platform);
        Sheet(79, Guest ? 176 : 262);
        _ui.Text(p.Online ? "● Çevrimiçi" : "○ Çevrimdışı", 25, 101, 16, Black, 700, Left, 150);
        _ui.Text(p.Online ? platform + " · " + PanelText.PingText(p.RttMs) : p.LastUtc == default ? "Son gelişi bilinmiyor" : "Son geliş " + PhoneText.When(p.LastUtc.ToLocalTime(), DateTime.Now),
            25, 123, 14, Soft, 600, Left, 150);
        if (Guest) _ui.Text(Catalog.RoleName(p.Role), 293, 112, 16, Black, 700, Right, 110);
        else Button(Catalog.RoleName(p.Role) + "   ›", 182, 91, 114, 44, () => _ask = Ask.Role);
        Dash(149);
        CardLine("İlk geliş", p.FirstUtc == default ? "Bilinmiyor" : PhoneText.Date(p.FirstUtc.ToLocalTime()), 169, Black);
        CardLine("Toplam süre", PhoneText.Span(p.Seconds), 196, Black);
        CardLine("Uyarı", p.Warnings == 0 ? "Yok" : p.Warnings + (p.LastSeen ? " · gördü" : " · henüz görmedi"), 223, p.Warnings == 0 ? Black : Red);

        float y = 267;
        if (!Guest)
        {
            Seam(245);
            string note = NetRuntime.RoomBook?.RecordOf(p.Id).Note ?? "";
            _ui.Text("Not", 25, 265, 15, Soft, 700, Left, 60);
            _ui.Text("Yalnızca sen görürsün", 294, 265, 13, Soft, 500, Right, 170);
            Line(note, Typing.Broken ? "Not yok" : "Not ekle", 279, 44, false, "Not", RoomRules.MaxNote, v =>
            {
                NetRuntime.RoomBook?.SetNote(p.Id, v);
                Note(v.Length > 0 ? "Not kaydedildi" : "Not silindi");
            });
            y = 353;
        }
        Button(!touch ? "Bu kişiyi yalnızca sahip yönetir" : p.Old ? "Uyarıyı göremez, sürümü eski" : p.Online ? "Uyar" : "Uyar · girince görür",
            10, y, 300, 50, touch && !p.Old && NetRuntime.Can(ScheduleAccess.Warn) ? () => OpenOn(Sub.Warn) : null, Look.Main, 18);
        y += 58;
        if (p.Online) Button("Çıkar", 10, y, 146, 48, touch && NetRuntime.Can(ScheduleAccess.Kick) ? () => _ask = Ask.Kick : null, Look.Light);
        else Button("Listeden sil", 10, y, 146, 48, !Guest ? () => _ask = Ask.Forget : null, Look.Light);
        Button("Yasakla", 164, y, 146, 48, touch && NetRuntime.Can(ScheduleAccess.Ban) ? () => OpenOn(Sub.Ban) : null, Look.Bad);
        if (!Guest) Button("Geçmişi     ›", 10, y + 56, 300, 45, () => OpenOn(Sub.Past), Look.Light, 17);
    }

    private void CardLine(string label, string value, float y, Color32 ink)
    {
        _ui.Text(label, 25, y, 15, Soft, 600, Left, 100);
        _ui.Text(value, 294, y, 16, ink, 700, Right, 170);
    }

    /// <summary>From the card to one of its pages, with nothing chosen yet.</summary>
    private void OpenOn(Sub sub)
    {
        string who = _who;
        Go(Page.People, sub);
        _who = who;
        _reason = "";
        _span = -1;
        _logPage = 0;
    }

    /// <summary>A box with a text that is written on the keyboard.</summary>
    private void Line(string value, string empty, float y, float h, bool chosen, string title, int max, Action<string> done)
    {
        _ui.Box(22, y, 276, h, chosen ? Green : Sand, 10);
        _ui.Text(value.Length > 0 ? PhoneText.Shorten(value, 32) : empty, 34, y + h / 2, 16, chosen ? White : value.Length > 0 ? Black : Soft, 600, Left, 225);
        if (Typing.Broken) return;
        _ui.Text("✎", 282, y + h / 2, 17, chosen ? White : Green, 700, Middle, 24);
        _ui.Hit(22, y, 276, h, () => Write(title, value, max, done));
    }

    private void DrawReasons(float y, float h)
    {
        for (int i = 0; i < Reasons.Length; i++)
        {
            string reason = Reasons[i];
            Button(reason, 22 + i % 2 * 141, y + i / 2 * (h + 7), 135, h, () => _reason = reason, _reason == reason ? Look.Ink : Look.Soft, 15);
        }
        bool own = _reason.Length > 0 && Array.IndexOf(Reasons, _reason) < 0;
        if (own || !Typing.Broken) Line(own ? _reason : "", "Kendin yaz", y + 2 * (h + 7), h, own, "Sebep", RoomRules.MaxReason, v => _reason = v);
    }

    private void DrawWarn()
    {
        var p = Person(_who);
        if (p == null || !MayTouch(p) || p.Old || !NetRuntime.Can(ScheduleAccess.Warn)) { ToCard(); return; }
        string name = NameOf(p.Name);
        Sheet(79, 282);
        Mid(name + " neden uyarılıyor?", 108, 19, Black, 800);
        DrawReasons(134, 46);
        Mid(p.Online ? "Oyun ekranında hemen çıkar." : "Bir sonraki girişinde çıkar.", 314, 15, Soft, 600);
        Mid("“Anladım” derse kartında görünür.", 336, 15, Soft, 500);
        Button("Uyarıyı gönder", 10, 381, 300, 54, _reason.Length == 0 ? null : () =>
        {
            var request = new RoomRequest { User = _who, Reason = _reason };
            ToCard();
            Order(RoomNet.Warn, request, "Uyarı gönderildi");
        }, Look.Main, 18);
        Button("Vazgeç", 10, 447, 300, 48, ToCard, Look.Light);
    }

    private void DrawBan()
    {
        var p = Person(_who);
        if (p == null || !MayTouch(p) || !NetRuntime.Can(ScheduleAccess.Ban)) { ToCard(); return; }
        string name = NameOf(p.Name);
        Sheet(79, 322);
        Mid(name + " neden yasaklanıyor?", 103, 18, Black, 800);
        DrawReasons(121, 43);
        Dash(286);
        _ui.Text("Ne kadar?", 25, 303, 16, Black, 700, Left, 120);
        for (int i = 0; i < Spans.Length; i++)
        {
            int pick = i;
            Button(Spans[i].Name, 22 + i * 94, 318, 88, 44, () => _span = pick, _span == i ? Look.Ink : Look.Soft);
        }
        Mid(p.Steam ? "Steam hesabı yasaklanır, davet kodu yenilenir."
            : p.Code ? "Davet kodu yenilenir. Yeni kodu ona verme."
            : "Zayıf yasak: modu silip kuran geri girebilir.", 379, 14, Soft, 600);
        bool ready = _reason.Length > 0 && _span >= 0;
        Button(ready ? name + " · " + Spans[_span].Name + " yasakla" : "Sebep ve süre seç", 10, 413, 300, 50, !ready ? null : () =>
        {
            var request = new RoomRequest { User = _who, Reason = _reason, Span = Spans[_span].Id };
            Go(Page.People);
            if (Order(RoomNet.Ban, request, IpGate.IsOpen ? "Yasaklandı, davet kodu yenilendi" : "Yasaklandı")) _tab = Tab.Bans;
        }, Look.Bad, 17);
        Button("Vazgeç", 10, 470, 300, 44, ToCard, Look.Light);
    }

    private void ToCard()
    {
        string who = _who;
        Go(Page.People, Sub.Card);
        _who = who;
    }

    // ---- everybody ----

    private void OpenCall()
    {
        Go(_page, Sub.Call);
        _call = "";
    }

    private void DrawCall()
    {
        if (!NetRuntime.Can(ScheduleAccess.Announce)) { Go(_page); return; }
        Sheet(79, 322);
        _ui.Text("Herkese duyuru", 25, 103, 19, Black, 800, Left, 165);
        int reach = Everybody.Count(p => p.Online && !p.Old && !(Guest && p.Id == NetRuntime.GuestRoom.You)) + (Guest ? 1 : 0);
        _ui.Text(reach + " kişi görecek", 294, 103, 14, Soft, 600, Right, 110);
        for (int i = 0; i < Calls.Length; i++)
        {
            string text = Calls[i];
            Button(text, 22, 122 + i * 51, 276, 45, () => _call = text, _call == text ? Look.Ink : Look.Soft, 15);
        }
        bool own = _call.Length > 0 && Array.IndexOf(Calls, _call) < 0;
        if (own || !Typing.Broken) Line(own ? _call : "", "Kendin yaz", 326, 45, own, "Duyuru", RoomRules.MaxAnnouncement, v => _call = v);
        Button("Gönder", 10, 413, 300, 50, _call.Length == 0 ? null : () =>
        {
            var request = new RoomRequest { Text = _call };
            Go(_page);
            Order(RoomNet.Announce, request, "Duyuru gönderildi");
        }, Look.Main, 18);
        Button("Vazgeç", 10, 470, 300, 44, () => Go(_page), Look.Light);
    }

    /// <summary>What was done, newest first; about: only what was done to one person.</summary>
    private void DrawLog(string about)
    {
        var book = NetRuntime.RoomBook;
        if (Guest || book == null) { Go(_page); return; }
        float top = 79;
        if (about.Length == 0)
        {
            string[] filters = { "Tümü", "Kişiler", "Ayarlar" };
            for (int i = 0; i < filters.Length; i++)
            {
                int pick = i;
                Button(filters[i], 10 + i * 102, 79, 96, 42, () =>
                {
                    _logFilter = pick;
                    _logPage = 0;
                }, i == _logFilter ? Look.Main : Look.Light, 15);
            }
            top = 131;
        }
        Sheet(top, 512 - top);
        var list = book.Audit.Where(e => about.Length > 0 ? e.AboutId == about
            : _logFilter == 0 || e.Kind == (_logFilter == 1 ? AuditKind.People : AuditKind.Settings)).ToList();
        if (list.Count == 0) { Mid("Henüz kayıt yok", 300, 19, Black); return; }
        int per = about.Length > 0 ? 7 : 6;
        _logPage = Pager(_logPage, list.Count, per, 467);
        for (int i = 0; i < per && _logPage * per + i < list.Count; i++)
        {
            var e = list[_logPage * per + i];
            float y = top + 13 + i * 53;
            if (i % 2 == 0) _ui.Box(20, y, 280, 51, Stripe, 6);
            _ui.Text(PhoneText.Shorten(NetRuntime.Clean(e.Text), 44), 28, y + 17, 15, Black, 700, Left, 264);
            _ui.Text(PhoneText.When(e.AtUtc.ToLocalTime(), DateTime.Now) + " · " + NameOf(e.By), 28, y + 37, 13, Soft, 600, Left, 264);
        }
    }

    // ---- over everything ----

    private void DrawTyping()
    {
        Cover(_typingTitle, "", "", "✎", Mint);
        _ui.Box(20, 239, 280, 66, Green, 11);
        _ui.Box(22, 241, 276, 62, White, 10);
        _ui.Lines(Typing.Text + "│", 32, 247, 256, 54, 15, Black);
        _ui.Text("Klavyeden yaz", 25, 317, 13, Soft, 600, Left, 140);
        _ui.Text(Typing.Text.Length + " / " + Typing.Max, 295, 317, 13, Soft, 600, Right, 100);
        Button("Tamam", 22, 331, 276, 46, Typing.Finish, Look.Ink);
        Button("Vazgeç", 22, 384, 276, 44, Typing.Cancel);
    }

    /// <summary>A warning stands in front of everything until it is confirmed.</summary>
    private bool DrawWarning()
    {
        if (!Guest || NetRuntime.GuestRoom.Warning is not { } w) return false;
        Cover("Uyarı aldın", NetRuntime.Clean(w.Reason), "Gönderen: " + NameOf(w.By), "!", Pink);
        Button("Anladım", 22, 370, 276, 48, () => NetRuntime.ConfirmWarning(w.Id), Look.Ink);
        return true;
    }

    /// <summary>True when the question was one of this page's.</summary>
    private bool DrawRoomAsk()
    {
        var p = _ask is Ask.Role or Ask.Kick or Ask.Forget ? Person(_who) : null;
        string name = p == null ? "" : NameOf(p.Name);
        switch (_ask)
        {
            case Ask.Role:
                if (p == null || Guest) { Leave(); return true; }
                Cover("Rol seç", name + " için yeni rolü seç.", "", "?", Mint);
                var roles = Catalog.GuestRoles;
                float w = 282f / roles.Count;
                for (int i = 0; i < roles.Count; i++)
                {
                    var role = roles[roles.Count - 1 - i]; // the smaller role first, as in the design
                    Button(role.Name, 22 + i * w, 311, w - 7, 48, () =>
                    {
                        Leave();
                        if (role.Id != p.Role) Access(NetRuntime.HostAssignRole(p.Id, role.Id), name + " artık " + role.Name);
                    }, role.Id == p.Role ? Look.Ink : Look.Soft);
                }
                break;
            case Ask.Kick:
                if (p is not { Online: true } || !MayTouch(p) || !NetRuntime.Can(ScheduleAccess.Kick)) { Leave(); return true; }
                Cover("Odadan çıkarılsın mı?", name + " ile bağlantı kesilecek.", "İsterse yeniden katılabilir.", "!", Pink);
                Button(name + " adlı oyuncuyu çıkar", 22, 310, 276, 49, () =>
                {
                    Leave();
                    Order(RoomNet.Kick, new RoomRequest { User = p.Id }, "Oyuncu çıkarıldı");
                }, Look.Bad);
                break;
            case Ask.Pending:
                if (NetRuntime.Host?.Guests.Any(g => g.Serial == _pending.Serial && !g.Accepted) != true) { Leave(); return true; }
                Cover("Odadan çıkarılsın mı?", _pending.Name + " ile bağlantı kesilecek.", "Modu henüz bağlanmadı.", "!", Pink);
                Button("Bağlantıyı kes", 22, 310, 276, 49, () =>
                {
                    Leave();
                    if (NetRuntime.HostKickPending(_pending.Conn, _pending.Serial)) Note("Oyuncu çıkarıldı");
                    else Tell("Çıkarılamadı", "Oyuncu artık beklemiyor.");
                }, Look.Bad);
                break;
            case Ask.Forget:
                if (p == null || p.Online || Guest) { Leave(); return true; }
                Cover("Listeden silinsin mi?", name + " için not, süre ve uyarılar silinir.", "Yeniden gelirse yeni kişi sayılır.", "!", Pink);
                Button("Sil", 22, 310, 276, 49, () =>
                {
                    Leave();
                    if (NetRuntime.Host?.Bans().Count > 0 && NetRuntime.RoomBook?.BanOf(p.Id, null) != null) { Tell("Silinemedi", RoomNet.LiftFirst); return; }
                    bool done = NetRuntime.HostForgetUser(p.Id);
                    if (done) Go(Page.People);
                    Access(done, "Silindi");
                }, Look.Bad);
                break;
            case Ask.Lift:
                var bans = Guest ? NetRuntime.GuestRoom.Bans : NetRuntime.Host?.Bans();
                if (bans?.FirstOrDefault(b => b.Id == _banId) is not { MayLift: true } ban) { Leave(); return true; }
                Cover("Yasak kaldırılsın mı?", NameOf(ban.Name) + " yeniden katılabilecek.", "", "!", Pink);
                Button("Yasağı kaldır", 22, 310, 276, 49, () =>
                {
                    Leave();
                    Order(RoomNet.Unban, new RoomRequest { Ban = ban.Id }, "Yasak kaldırıldı");
                }, Look.Ink);
                break;
            default:
                return false;
        }
        Button("Vazgeç", 22, 370, 276, 48, Leave);
        return true;
    }
}
#endif
