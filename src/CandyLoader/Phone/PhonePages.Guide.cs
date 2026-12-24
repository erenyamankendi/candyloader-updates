#if CANDY_ART
using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Guide.Game;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>
/// The guide: the goal, the one thing to do now, the steps and one page for each step. It only draws; the plan comes
/// from GuideService and the words from GuideText.
/// </summary>
internal sealed partial class PhonePages
{
    private const double ReadEvery = 1;
    private const int StepsPerPage = 5;
    private const string GoalShared = "Ortak hedef kondu";

    private static readonly int[] Counts = { 1, 5, 10, 20, 50, 100 };
    private static readonly Color32 MintInk = Hex(0x2A5745);

    private double _guideNext;
    private int _stepPage;
    private string _stepItem = "";
    private (string Item, int Count, bool All) _draft;

    private static GuideService Guide => GuideDesk.Service;
    private static bool GuideOpen => Guide.Open && Guide.CanView;

    /// <summary>The game is read once a second, and only while one of these pages is in front of the player.</summary>
    private bool ReadGuide(double now)
    {
        if (_page != Page.Guide || now < _guideNext) return false;
        _guideNext = now + ReadEvery;
        bool changed = Guide.Refresh();
        GuideDesk.TellOnce();
        return changed;
    }

    private static string Item(string id) => Guide.Book?.Info(id).Name ?? id;
    private static string Least(PlanStep s) => s.AtLeast ? "en az " : "";

    // ---- the guide ----

    private void DrawGuide()
    {
        Sheet(79, 433);
        var goal = Guide.Goal;
        if (goal == null) { DrawNoGoal(); return; }

        _ui.Text("HEDEF", 26, 98, 13, Soft, 700, Left, 178);
        _ui.Text($"{goal.Count} {Item(goal.Item)}", 25, 122, 23, Green, 800, Left, 178);
        Button("Değiştir", 212, 91, 86, 44, OpenGoal, Look.Soft, 15);
        _ui.Text(GuideText.From(goal, Guide.IsShared), 26, 146, 14, Soft, 600, Left, 160);
        if (Guide.Plan is not { } plan || Guide.Book is not { } book || Guide.Stock is not { } stock)
        {
            _ui.Box(18, 180, 284, 78, Sand, 10);
            _ui.Text(Guide.Trouble ?? GuideService.NoStock, 30, 208, 20, Black, 800, Left, 255);
            _ui.Text(Guide.Trouble == GuideService.NoRecipe ? "Başka bir ürün seçebilirsin." : "Birazdan yeniden denenecek.", 30, 236, 15, Soft, 600, Left, 255);
            return;
        }

        int have = plan.Last.Have;
        _ui.Text($"{Math.Min(have, goal.Count)} / {goal.Count} hazır", 297, 150, 14, Black, 700, Right, 105);
        _ui.Box(22, 162, 276, 7, Sand, 4);
        if (have > 0) _ui.Box(22, 162, Math.Max(7, 276 * Math.Min(1f, have / (float)goal.Count)), 7, Green, 4);

        if (plan.Done) NowCard("HEDEF TAMAM", goal.Quest.Length > 0 && !Guide.IsShared ? "Göreve geri dön" : "Yeni hedef seçebilirsin",
            goal.Quest.Length > 0 && !Guide.IsShared ? goal.Quest : Item(goal.Item) + " hazır", false, null);
        else if (plan.Next is { } next)
        {
            var (title, detail) = GuideText.Say(next, book, stock);
            NowCard(GuideText.Waiting(next) ? "ŞİMDİLİK İŞ YOK" : "ŞİMDİ", title, detail, GuideText.Waiting(next), () => OpenStep(next.Item));
        }

        _ui.Text("Adımlar", 26, 275, 13, Soft, 700, Left, 120);
        _ui.Text("Elde / Gereken", 294, 275, 13, Soft, 700, Right, 120);
        int per = plan.Steps.Count > StepsPerPage ? StepsPerPage - 1 : StepsPerPage;
        _stepPage = Pager(_stepPage, plan.Steps.Count, per, 467);
        for (int i = 0; i < per && _stepPage * per + i < plan.Steps.Count; i++)
        {
            var s = plan.Steps[_stepPage * per + i];
            float y = 286 + i * 44;
            bool here = s == plan.Next, skip = s.State == StepState.Skip;
            if (i > 0) _ui.Picture(PhoneArt.Dashes, 52, y - 3, 242, 6, DashInk);
            Mark(s, 35, y + 22, here);
            _ui.Text(Item(s.Item), 54, y + 14, 17, skip ? Soft : Black, 700, Left, 142);
            _ui.Text(GuideText.State(s, plan, book), 54, y + 33, 13, here ? Red : Soft, 600, Left, 142);
            _ui.Text(skip ? "—" : $"{s.Have} / {Least(s)}{s.Need}", 280, y + 22, 17, skip ? Soft : s.State == StepState.Done ? Green : Black, 700, Right, 86);
            _ui.Text("›", 292, y + 21, 20, Soft, 700, Middle, 16);
            _ui.Hit(18, y + 1, 284, 43, () => OpenStep(s.Item));
        }
    }

    private void DrawNoGoal()
    {
        _ui.Text("HEDEF", 26, 101, 13, Soft, 700, Left, 178);
        Mid("Henüz hedef yok", 150, 22, Green, 800);
        Mid("Bir ürün seç, adımlarını göstereyim.", 180, 15, Soft, 500);
        var quest = Guide.Suggestion;
        if (quest != null)
        {
            Seam(212);
            _ui.Text("Görevinden", 26, 238, 15, Soft, 700, Left, 200);
            Button($"{quest.Count} {Item(quest.Item)}     ›", 22, 254, 276, 50, () => { Guide.SetOwn(quest); _stepPage = 0; }, Look.Ink, 18);
            Mid(quest.Quest, 322, 14, Soft, 600);
        }
        Button("Ürün seç", 22, quest != null ? 352 : 220, 276, 50, OpenGoal, Look.Main, 18);
    }

    private void NowCard(string label, string title, string detail, bool waiting, Action? open)
    {
        _ui.Box(18, 180, 284, 78, waiting ? Sand : Mint, 10);
        _ui.Text(label, 30, 197, 13, Black, 800, Left, 200);
        _ui.Text(title, 30, 220, 20, Black, 800, Left, open == null ? 255 : 240);
        _ui.Text(detail, 30, 243, 15, waiting ? Soft : MintInk, 600, Left, open == null ? 255 : 240);
        if (open == null) return;
        _ui.Text("›", 288, 220, 26, Green, 700, Middle, 20);
        _ui.Hit(18, 180, 284, 78, open, 10);
    }

    private void Mark(PlanStep s, float x, float y, bool here)
    {
        if (s.State == StepState.Done)
        {
            _ui.Dot(x, y, 9, Green);
            _ui.Picture(PhoneArt.Check, x - 6, y - 6, 12, 12, White);
        }
        else if (here)
        {
            _ui.Dot(x, y, 9, Pink);
            _ui.Dot(x, y, 3.4f, Black);
        }
        else
        {
            bool skip = s.State == StepState.Skip;
            _ui.Dot(x, y, 9, skip ? DashInk : Soft);
            _ui.Dot(x, y, 7, Paper);
            if (skip) _ui.Box(x - 4, y - 1, 8, 2, DashInk);
        }
    }

    // ---- one step ----

    private void OpenStep(string item)
    {
        Go(Page.Guide, Sub.Step);
        _stepItem = item;
    }

    private void StepLine(string label, string value, float y, Color32 ink)
    {
        _ui.Text(label, 25, y, 15, Soft, 600, Left, 110);
        _ui.Text(value, 295, y, 16, ink, 700, Right, 165);
    }

    private void DrawStep()
    {
        // Draw has seen to it that the step is still there.
        if (Guide.Plan is not { } plan || Guide.Book is not { } book || Guide.Stock is not { } stock || plan.Step(_stepItem) is not { } s) return;
        Sheet(79, 433);
        _ui.Text(GuideText.State(s, plan, book), 25, 101, 15, s == plan.Next ? Red : Soft, 700, Left, 160);
        _ui.Text("Elde / Gereken", 295, 101, 13, Soft, 700, Right, 120);
        Mid(s.Need > 0 ? $"{s.Have} / {Least(s)}{s.Need}" : "Artık gerekmiyor", 136, 30, Green, 800);
        Seam(168);
        if (s.Recipe == null) DrawBuying(s, book); else DrawMaking(s, s.Recipe, book, stock);

        Dash(446);
        bool ripe = s.State == StepState.Take;
        var places = ripe ? stock.RipePlaces(s.Item) : stock.Places(s.Item);
        _ui.Text(ripe ? "Hazır bekleyen" : "Elindekiler", 25, 464, 15, Soft, 700, Left, 110);
        _ui.Text(GuideText.Where(places), 295, 464, 15, Black, 700, Right, 165);
        Mid(s.Recipe is { Makes: null } || s.AtLeast ? "Yanlış sayı göstermemek için hesap en azdan yapılır." : "Sayılar oyundan okunur.", 492, 13, Soft, 500);
    }

    private void DrawBuying(PlanStep s, RecipeBook book)
    {
        var item = book.Info(s.Item);
        _ui.Text("Nereden alınır", 25, 192, 17, Black, 800, Left, 200);
        float y = 220;
        if (item.Shops.Count == 0) { _ui.Text(GuideText.NoShop, 25, y, 15, Red, 700, Left, 270); y += 27; }
        int shown = item.Shops.Count > 4 ? 3 : item.Shops.Count;
        for (int i = 0; i < shown; i++, y += 27)
        {
            _ui.Text(item.Shops[i], 25, y, 15, Soft, 600, Left, 180);
            _ui.Text(GuideText.Money(item.Price ?? 0), 295, y, 16, Black, 700, Right, 85);
        }
        if (shown < item.Shops.Count) { _ui.Text($"ve {item.Shops.Count - shown} dükkân daha", 25, y, 15, Soft, 500, Left, 180); y += 27; }
        Dash(y - 4);
        y += 20;
        var others = book.Others(s.Item);
        if (others.Count > 0)
        {
            _ui.Text("Bunlar da olur", 25, y, 15, Soft, 700, Left, 180);
            y += 25;
            foreach (var other in others.Take(3))
            {
                _ui.Text(other.Name, 25, y, 15, Soft, 600, Left, 180);
                if (other.Price is { } price) _ui.Text(GuideText.Money(price), 295, y, 16, Black, 700, Right, 85);
                y += 25;
            }
            Dash(y - 4);
            y += 20;
        }
        StepLine("Eksik", s.Missing > 0 ? Least(s) + s.Missing : "Yok", y, Black);
        if (s.Missing > 0 && item.Price is { } each && item.Shops.Count > 0) StepLine("Tutar", Least(s) + GuideText.Money((long)s.Missing * each), y + 28, Black);
    }

    private void DrawMaking(PlanStep s, Recipe r, RecipeBook book, Stock stock)
    {
        var station = book.Info(r.Station);
        int owned = stock.Stations(r.Station), free = stock.Free(r.Station);
        int load = s.Load;
        _ui.Text(r.Grows ? "Nasıl yetişir" : "Nasıl hazırlanır", 25, 192, 17, Black, 800, Left, 200);
        float y = 220;
        StepLine("Yer", station.Name + (owned == 0 ? " · yok" : free == 0 && s.State != StepState.Clear ? " · dolu" : " · " + stock.StationPlace(r.Station)), y, owned == 0 ? Red : Black);
        y += 27;
        for (int i = 0; i < r.Uses.Count; i++)
        {
            StepLine(i > 0 ? "" : r.Grows ? "Ekilen" : "Konulan", $"{r.Uses[i].Count * load} {Item(r.Uses[i].Item)}", y, Black);
            y += i < r.Uses.Count - 1 ? 23 : 27;
        }
        StepLine(r.Grows ? "Bir bitki" : "Çıkan", r.Makes is { } makes ? $"{(r.Grows ? "yaklaşık " : "")}{makes * load} {Item(s.Item)}" : GuideText.UnknownYield,
            y, r.Makes == null ? Red : Black);
        y += 27;
        if (r.Minutes is { } minutes)
        {
            StepLine("Süre", minutes % 60 == 0 ? minutes / 60 + " oyun saati" : minutes + " oyun dakikası", y, Black);
            y += 27;
        }
        if (s.Runs > 0)
        {
            StepLine("Kaç kez", (r.Makes == null || s.AtLeast ? "en az " : r.Grows ? "yaklaşık " : "") + s.Visits, y, Black);
            y += 27;
        }
        if (owned == 0 && station.Price is { } cost && station.Shops.Count > 0)
        {
            StepLine("Satan", station.Shops[0] + " · " + GuideText.Money(cost), y, Black);
            y += 27;
        }
        if (r.MostPerVisit > 1)
        {
            Dash(y - 5);
            Mid($"Tek seferde en çok {r.MostPerVisit} {Item(r.Uses[0].Item)}.", y + 12, 14, Soft, 600);
        }
        if (r.Grows)
        {
            Dash(y - 5);
            Mid("Toprak ve su da gerekir.", y + 12, 14, Soft, 600);
            Mid("Verimi artıran katkı kullanırsan daha az bitki yeter.", y + 33, 13, Soft, 500);
        }
    }

    // ---- choosing the goal ----

    private void OpenGoal()
    {
        var now = Guide.Goal;
        var goals = Guide.Book?.Goals ?? Array.Empty<string>();
        Go(Page.Guide, Sub.Goal);
        _draft = (now != null && goals.Contains(now.Item) ? now.Item : goals.Count > 0 ? goals[0] : "", now?.Count ?? 20, Guide.IsShared && Guide.CanShare);
    }

    private void DrawGoal()
    {
        bool share = Guide.CanShare;
        if (!share) _draft.All = false;
        var d = _draft;
        Sheet(79, 366);
        _ui.Text("Ürün", 25, 99, 16, Black, 800, Left, 120);
        var goals = Guide.Book?.Goals ?? Array.Empty<string>();
        if (goals.Count == 0) Mid("Tarifler okunamadı", 190, 17, Soft);
        float row = Math.Min(49f, 147f / Math.Max(1, (goals.Count + 1) / 2));
        for (int i = 0; i < goals.Count; i++)
        {
            string id = goals[i], name = Item(id);
            Button(name, 22 + i % 2 * 141, 114 + i / 2 * row, 135, row - 5, () => _draft.Item = id, d.Item == id ? Look.Ink : Look.Soft, name.Length > 15 ? 13 : 15);
        }

        Dash(271);
        _ui.Text("Adet", 25, 302, 16, Black, 800, Left, 80);
        _ui.Text(d.Count.ToString(), 204.5f, 302, 24, Green, 800, Middle, 88);
        int less = Array.FindLastIndex(Counts, c => c < d.Count), more = Array.FindIndex(Counts, c => c > d.Count);
        Step(114, 280, -1, less < 0 ? null : () => _draft.Count = Counts[less]);
        Step(251, 280, 1, more < 0 ? null : () => _draft.Count = Counts[more]);

        Dash(335);
        _ui.Text("Kimin için", 25, 354, 16, Black, 800, Left, 160);
        Button("Yalnız benim", 22, 370, 135, 44, () => _draft.All = false, d.All ? Look.Soft : Look.Ink, 15);
        Button("Odadaki herkes", 163, 370, 135, 44, share ? () => _draft.All = true : null, d.All ? Look.Ink : Look.Soft, 15);
        Mid(!share ? "Ortak hedefi yetkisi olan koyar." : d.All ? "Rehberi görebilen herkeste açılır." : "Yalnızca senin telefonunda görünür.", 429, 13, Soft, 600);

        bool back = !d.All && Guide.Shared != null;
        bool clears = d.All ? Guide.Shared != null : Guide.Own != null;
        Button(back ? "Ortak hedefe dön" : "Hedefi kaldır", 10, 459, 142, 52, !clears ? null : () =>
        {
            Go(Page.Guide);
            if (d.All) Share(GuideNet.Clear, new GuideRequest(), "Hedef kaldırıldı");
            else
            {
                Guide.SetOwn(null);
                Note(back ? "Ortak hedef gösteriliyor" : "Hedef kaldırıldı");
            }
        }, Look.Light, 15);
        Button("Hedefi koy", 160, 459, 150, 52, !goals.Contains(d.Item) ? null : () =>
        {
            Go(Page.Guide);
            _stepPage = 0;
            if (d.All) Share(GuideNet.Set, new GuideRequest { Item = d.Item, Count = d.Count }, GoalShared);
            else
            {
                // Untouched, it is still the quest's goal.
                if (Guide.Own is not { } own || own.Item != d.Item || own.Count != d.Count) Guide.SetOwn(new Goal(d.Item, d.Count));
                Note("Hedef kondu");
            }
        }, Look.Main, 18);
    }

    /// <summary>The owner's change is done at once; a guest's when the host has answered (Answered).</summary>
    private void Share(string name, GuideRequest request, string done)
    {
        string? error = NetRuntime.Guide(name, request, out long id);
        if (error != null) Tell("Yapılamadı", error);
        else if (Guest) _asked[id] = done;
        else Shared(done);
    }

    private void Shared(string done)
    {
        if (done == GoalShared) Guide.SetOwn(null); // whoever sets the room's goal follows it
        Note(done);
    }
}
#endif
