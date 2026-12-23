#if CANDY_ART
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Modules;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader.Phone;

/// <summary>The casino's pages: the house, the membership card, Plinko, its odds, the sound timing and the slots.</summary>
internal sealed partial class PhonePages
{
    /// <summary>A pair of amounts being edited: shown at once, handed over after the last tap.</summary>
    private sealed class Pair
    {
        public int Low, High;
        private int _wasLow, _wasHigh;
        private bool _touched;
        private double _due, _hold;

        public bool Free(double now) => !_touched && now >= _hold;
        public void Set(int low, int high, double now)
        {
            if (!_touched) (_wasLow, _wasHigh) = (Low, High);
            (Low, High) = (low, high);
            _touched = true;
            _due = now + CommitAfter;
        }
        /// <summary>True once for a finished edit. A guest keeps seeing the new amounts until the host answers.</summary>
        public bool Take(double now, bool force)
        {
            if (!_touched || !force && now < _due) return false;
            _touched = false;
            if (Low == _wasLow && High == _wasHigh) return false; // taken back: nothing to change
            _hold = NetRuntime.IsGuest ? now + 6 : 0; // past the network's own time limit
            return true;
        }
        public void Release() => _hold = 0;
        public void Drop() { _touched = false; _hold = 0; }
    }

    private readonly Pair _limits = new(), _slot = new();
    private bool _slotGameList;
    private bool _followPlinko, _followSlot; // a guest's requests the host has not answered yet
    private string _plinkoAsked = "", _roleSeen = "";
    private int[]? _weights;
    private bool _oddsTouched, _oddsSent;
    private int _oddsStep = 1;
    private static readonly int[] OddsSteps = { 1, 10, 100, 1000, 10000 };
    private int _sound;

    // ---- handing changes over ----

    /// <summary>Runs whether the app is open or not, so no answer is missed.</summary>
    public void CommitDue(double now)
    {
        FollowAnswers();
        Commit(now, force: false);
    }

    /// <summary>Leaving a page: nothing the player set is lost.</summary>
    public void Flush() => Commit(PhoneApp.Now, force: true);

    private void Commit(double now, bool force)
    {
        // One question at a time: the module remembers a single request, so the next one waits for its answer.
        if (!_followPlinko && _limits.Take(now, force))
        {
            PlinkoModule.SetLimits(_limits.Low, _limits.High);
            ShowPlinko();
        }
        if (!_followSlot && _slot.Take(now, force))
        {
            var change = SlotModule.Apply(_slot.Low, _slot.High, out var error);
            ShowSlot(change, PanelText.ApplyStatus(change, error));
        }
    }

    private void ShowPlinko()
    {
        var status = PlinkoModule.LimitsStatus;
        if (status.IsError) _limits.Release();
        Tell(status);
        _followPlinko = NetRuntime.IsGuest && status.Text == "Request sent.";
        _plinkoAsked = status.Text;
    }

    private void ShowSlot(SlotChange change, StatusLine line)
    {
        _followSlot = change == SlotChange.Requested;
        if (_followSlot)
        {
            Note("İstek gönderildi");
            return;
        }
        if (line.IsError) _slot.Release();
        Tell(line);
    }

    /// <summary>A guest's change is answered later by the host.</summary>
    private void FollowAnswers()
    {
        if (NetRuntime.IsGuest && NetRuntime.Client?.Phase == ClientPhase.Joined)
        {
            string role = GuestRole();
            if (role != _roleSeen && _roleSeen.Length > 0) Note("Yeni rolün: " + role);
            _roleSeen = role;
        }
        if (_ask == Ask.Message) return; // one message at a time
        if (_followPlinko && PlinkoModule.LimitsStatus.Text != _plinkoAsked)
        {
            _followPlinko = false;
            var status = PlinkoModule.LimitsStatus;
            if (status.IsError)
            {
                _limits.Drop(); // with what was set on top of it
                _oddsSent = false; // the draft stays for another try
            }
            Tell(status);
        }
        else if (_followSlot && SlotModule.LastRequestStatus is { } text && text != "İstek gönderildi.")
        {
            _followSlot = false;
            if (SlotModule.LastRequestFailed) _slot.Drop(); // with what was set on top of it
            const string refused = "Reddedildi: ";
            Tell(new StatusLine(text.StartsWith(refused, StringComparison.Ordinal) ? text.Substring(refused.Length) : text,
                SlotModule.LastRequestFailed));
        }
    }

    // ---- the house, for the owner ----

    private void DrawHouse()
    {
        Sheet(79, 368);
        _ui.Text("PLİNKO   /   BU OTURUM", 28, 106, 14, Soft, 700);
        _ui.Text("Kasa neti", 27, 135, 20, Black, 700);
        var book = PlinkoModule.Ledger;
        _ui.Text(PhoneText.Net(book.Net), 25, 181, 44, book.Net < 0 ? Red : Green, 900, Left, 165);
        _ui.Picture(PhoneArt.Emerald, 196, 96, 106, 106, Full);
        Seam(216);
        _ui.Text("Son turlar", 26, 242, 19, Black, 800);
        _ui.Text("Oyuncu", 26, 268, 14, Soft);
        _ui.Text("Bahis", 172, 268, 14, Soft, 600, Right);
        _ui.Text("Kasa neti", 293, 268, 14, Soft, 600, Right);
        if (book.Recent.Count == 0)
        {
            Mid("Henüz tur yok", 340, 19, Black);
            Mid("İlk tur burada görünecek.", 368, 15, Soft, 500);
        }
        for (int i = 0; i < book.Recent.Count; i++)
        {
            var round = book.Recent[i];
            float y = 296 + i * 30;
            if (i % 2 == 0) _ui.Box(21, y - 14, 278, 28, Stripe, 4);
            _ui.Text(PhoneText.Shorten(round.Who, 11), 26, y, 16, Black, 700, Left, 76);
            _ui.Text(PhoneText.Money(round.Stake), 172, y, 15, Soft, 600, Right, 68);
            _ui.Text(PhoneText.Net(round.HouseNet), 293, y, 16, round.HouseNet < 0 ? Red : Green, 700, Right, 111);
        }
        BoardButton();
    }

    private void BoardButton()
    {
        bool may = NetRuntime.Can(PlinkoNet.FeaturePlay);
        Button(may ? "Tahtayı aç" : "Oynama iznin kapalı", 10, 461, 300, 52,
            may ? () => PhoneApp.CloseThen(PlinkoBoard.Open) : null, Look.Pink, 20);
    }

    // ---- the membership card, for a guest ----

    private void DrawCard()
    {
        Sheet(79, 368);
        _ui.Text("ÜYELİK KARTI", 27, 105, 14, Soft, 700);
        _ui.Text(NetRuntime.LocalName, 25, 144, 32, Green, 800, Left, 168);
        _ui.Picture(PhoneArt.Gold, 197, 89, 104, 104, Full);
        _ui.Text(GuestRole(), 27, 180, 18, Black, 700, Left, 165);
        Seam(205);
        _ui.Text("İzinlerin", 26, 231, 18, Black);
        // The rights over other people only stand on the card of whoever has them.
        var features = ScheduleAccess.Catalog.Features.Where(f => !f.OverOthers || NetRuntime.Can(f.Id)).ToList();
        float step = Math.Min(38f, 153f / Math.Max(1, features.Count - 1));
        for (int i = 0; i < features.Count; i++)
            PermissionRow(features[i].Name, 267 + i * step, NetRuntime.Can(features[i].Id), null);
        BoardButton();
    }

    // ---- limits ----

    private void DrawPair(Pair pair, bool canEdit, string title, string lowText, string highText, float height, int most, Action? touched)
    {
        Sheet(79, height);
        _ui.Text(title, 25, 108, 21, Black, 800, Left, 170);
        _ui.Text(canEdit ? "Düzenlenebilir" : "Salt okunur", 294, 108, 13, Soft, 700, Right, 97);
        for (int row = 0; row < 2; row++)
        {
            bool high = row == 1;
            float y = 129 + row * 62;
            int value = high ? pair.High : pair.Low;
            _ui.Text(high ? highText : lowText, 25, y + 9, 15, Soft, 600, Left, 162);
            _ui.Text(PhoneText.Money(value), 25, y + 33, 20, Green, 700, Left, 165);
            for (int d = -1; d <= 1; d += 2)
            {
                int next = BetLadder.Step(value, d, most);
                bool fits = next != value && (high ? next >= pair.Low : next <= pair.High);
                Step(d < 0 ? 199 : 251, y, d, canEdit && fits ? () =>
                {
                    pair.Set(high ? pair.Low : next, high ? next : pair.High, PhoneApp.Now);
                    _note = "";
                    touched?.Invoke();
                } : null);
            }
        }
    }

    private void DrawPlinko()
    {
        if (_limits.Free(PhoneApp.Now))
        {
            var limits = PlinkoModule.Limits;
            _limits.Low = limits.Min;
            _limits.High = limits.Max;
        }
        DrawPair(_limits, PlinkoModule.CanEditLimits, "Plinko sınırları", "Top başına en az", "Tur başına en çok", 182, PlinkoNet.MaxRound, null);
        Button("13 bölme ve oranlar     ›", 10, 275, 300, 51, () => Go(Page.Plinko, Sub.Odds), Look.Light, 18);

        bool kiosk = PlinkoModule.CanEditKiosk && !_followPlinko, placed = PlinkoKiosk.Placed;
        Sheet(338, 109);
        _ui.Text("Plinko kabini", 25, 361, 18, Black);
        _ui.Text(placed ? "Yerleştirildi" : PlinkoModule.CanEditKiosk ? "Yerleştirilmedi" : "İzin kapalı", 294, 361, 14, Soft, 600, Right, 122);
        Button("Baktığım yere koy", 22, 384, 178, 46, kiosk ? () =>
        {
            var spot = PlinkoKiosk.SpotInFrontOfPlayer();
            if (spot != null) PlinkoModule.SetKiosk(spot); else PlinkoModule.NoKioskSpot();
            ShowPlinko();
        } : null, Look.Ink);
        Button("Kaldır", 208, 384, 88, 46, kiosk && placed ? () =>
        {
            PlinkoModule.SetKiosk(null);
            ShowPlinko();
        } : null);
        Button("Ses gecikmesi    " + StudioTimeline.LeadMs + " ms    ›", 10, 460, 300, 52, () =>
        {
            Go(Page.Plinko, Sub.Sound);
            _sound = StudioTimeline.LeadMs;
        }, Look.Light, 17);
    }

    // ---- odds ----

    /// <summary>
    /// The old window's way of working: all 13 slots on one page, each with its own minus and plus, every step size
    /// and ready-made set in the open. The rows are lower than elsewhere so that nothing has to be paged or picked first.
    /// </summary>
    private void DrawOdds()
    {
        bool can = PlinkoModule.CanEditOdds;
        var active = PlinkoModule.Odds;
        if (_weights == null || !can)
        {
            _weights ??= new int[PlinkoNet.Rows + 1];
            for (int i = 0; i < _weights.Length; i++) _weights[i] = active[i];
            _oddsTouched = false;
        }
        var weights = _weights;
        int total = 0;
        foreach (int w in weights) total += w;
        bool valid = PlinkoOdds.TryCreate(weights, out var draft) && draft != null;

        var limits = PlinkoModule.Limits;
        int sample = Math.Clamp(100, limits.Min, limits.Max);
        _ui.Text("Geri ödeme", 308, 39, 13, Mint, 600, Right, 84);
        _ui.Text(valid ? PhoneText.Percent(Math.Round(draft!.ReturnPercent(sample), 2)) : "—", 308, 59, 18, White, 700, Right, 84);

        void Change(Action edit)
        {
            edit();
            _oddsTouched = true;
            _oddsSent = false;
        }
        void Ready(string text, float x, Func<int, int> weight) => Button(text, x, 77, 96, 32, can ? () => Change(() =>
        {
            for (int i = 0; i < weights.Length; i++) weights[i] = weight(i);
        }) : null, Look.Light, 15);
        Ready("Varsayılan", 10, i => PlinkoOdds.Default[i]);
        Ready("Hepsi eşit", 112, _ => 1);
        Ready("Hepsi sıfır", 214, _ => 0);

        _ui.Box(10, 113, 300, 334, Paper, 10);
        _ui.Text("Çarpan", 44, 123, 12, Soft);
        _ui.Text("Olasılık", 152, 123, 12, Soft, 600, Right, 60);
        _ui.Text("Ağırlık", 231, 123, 12, Soft, 600, Middle, 60);
        bool changed = false;
        for (int n = 0; n < weights.Length; n++)
        {
            int i = n;
            float y = 132 + i * 24, mid = y + 12;
            bool differs = weights[i] != active[i];
            changed |= differs;
            if (differs) _ui.Box(14, y + 1, 292, 22, Pink, 6);
            else if (i % 2 == 0) _ui.Box(14, y + 1, 292, 22, Sand, 6);
            _ui.Text((i + 1).ToString("00"), 19, mid, 14, differs ? Black : Soft, 600, Left, 22);
            _ui.Text(PhoneText.Times(i), 44, mid, 15, Black, 700, Left, 48);
            _ui.Text(total > 0 ? PhoneText.Percent(100d * weights[i] / total) : "—", 152, mid, 15, Black, 600, Right, 62);
            _ui.Text(PhoneText.Amount(weights[i]), 231, mid, 15, Black, 700, Middle, 54);
            if (!can) continue;
            for (int d = -1; d <= 1; d += 2)
            {
                int next = Math.Clamp(weights[i] + d * _oddsStep, 0, PlinkoOdds.MaxWeight);
                Button(d > 0 ? "+" : "−", d < 0 ? 158 : 260, y + 1, 44, 22,
                    next != weights[i] ? () => Change(() => weights[i] = next) : null, Look.Ink, 19);
            }
        }

        if (!can)
        {
            Button("Salt okunur · Geri dön", 10, 476, 300, 44, () => Go(Page.Plinko), Look.Light);
            return;
        }
        _ui.Text("Adım", 12, 466, 15, White, 700, Left, 40);
        for (int k = 0; k < OddsSteps.Length; k++)
        {
            int step = OddsSteps[k];
            Button(PhoneText.Amount(step), 54 + k * 51.5f, 451, 50, 30, () => _oddsStep = step, step == _oddsStep ? Look.Main : Look.Light, 15);
        }

        bool busy = PlinkoModule.Phase != PlinkoRound.Phase.Idle;
        string text = !valid ? "En az bir bölmeye ağırlık ver" : _followPlinko ? "Yanıt bekleniyor" : busy ? "Turun bitmesini bekle"
            : changed ? "Oranları uygula" : "Bu oranlar geçerli";
        Button(text, 10, 485, 300, 36, valid && changed && !busy && !_followPlinko ? () =>
        {
            PlinkoModule.SetOdds(draft!);
            // The draft stays after an error, and for a guest until the host has answered.
            _oddsSent = NetRuntime.IsGuest && !PlinkoModule.LimitsStatus.IsError;
            if (!NetRuntime.IsGuest && !PlinkoModule.LimitsStatus.IsError) Go(Page.Plinko);
            ShowPlinko();
        } : null, Look.Main, 17);
    }

    // ---- sound timing, this device only ----

    private void DrawSound()
    {
        Sheet(79, 302);
        Mid("Ses düzeltmesi", 116, 21, Black);
        Mid(_sound + " ms", 178, 33, Black, 700, 160);
        for (int d = -1; d <= 1; d += 2)
        {
            int next = _sound + d * 10;
            Step(d < 0 ? 26 : 250, 155, d, next is >= 0 and <= 150 ? () => _sound = next : null);
        }
        Seam(232);
        Mid("Ses geç geliyorsa artır.", 269, 17, Black);
        Mid("Erken geliyorsa azalt.", 298, 17, Black);
        Mid("Yalnız bu bilgisayarda, yeni turlarda.", 344, 15, Soft, 500);
        Button("Uygula", 10, 399, 300, 52, () =>
        {
            StudioTimeline.LeadMs = _sound;
            Go(Page.Plinko);
            Note("Ses düzeltmesi " + _sound + " ms");
        }, Look.Main, 18);
    }

    // ---- slots ----

    private void LoadSlot()
    {
        if (!_slot.Free(PhoneApp.Now)) return;
        var list = SlotModule.CurrentList();
        _slotGameList = PanelText.IsGameList(list, SlotBets.GameDefaults);
        _slot.Low = list.Length == 0 ? BetLadder.MinAllowed : Math.Clamp(list[0], BetLadder.MinAllowed, BetLadder.MaxAllowed);
        _slot.High = list.Length == 0 ? BetLadder.MinAllowed : Math.Clamp(list[list.Length - 1], _slot.Low, BetLadder.MaxAllowed);
    }

    private IReadOnlyList<int> SlotList() =>
        PanelText.PreviewList(_slot.Low, _slot.High, _slotGameList, SlotBets.GameDefaults);

    private void DrawSlot()
    {
        LoadSlot();
        bool guest = NetRuntime.IsGuest, can = SlotModule.CanEdit;
        DrawPair(_slot, can, "Slot bahisleri", "En düşük bahis", "En yüksek bahis", 309, BetLadder.MaxAllowed, () => _slotGameList = false);
        Dash(245);
        _ui.Text("Oluşan liste", 25, 264, 15, Soft);
        Button("Bahis listesi  ·  " + SlotList().Count + " tutar    ›", 22, 281, 276, 45, () => Go(Page.Slot, Sub.Ladder), Look.Ink);
        Button("Varsayılana dön", 22, 337, 276, 43, can && !_followSlot ? () =>
        {
            _slot.Drop();
            var change = SlotModule.ResetToGame(out var error);
            ShowSlot(change, PanelText.ResetStatus(change, error));
        } : null);
        // As before: travelling belongs to whoever may set the slots.
        Button("Makineye git", 10, 402, 300, 49, can ? () => PhoneApp.CloseThen(Travel) : null, Look.Main, 18);
        Button(guest ? "Saati açılışa al · Yalnız sahip" : "Saati açılışa al", 10, 461, 300, 49,
            guest ? null : () => _ask = Ask.Clock, Look.Light, 17);
    }

    private void Travel()
    {
        string why = SlotTravel.GoToSlotMachine(out bool failed);
        if (!failed) return;
        Tell("Gidilemedi", why);
        PhoneApp.Toggle();
    }

    private void DrawLadder()
    {
        LoadSlot();
        var list = SlotList();
        Sheet(79, 433);
        Mid(list.Count + " bahis tutarı", 111, 20, Black);
        Seam(139);
        int rows = Math.Max(10, (list.Count + 1) / 2);
        float step = Math.Min(35f, 350f / rows);
        for (int i = 0; i < list.Count; i++)
        {
            int row = i % rows;
            float x = 23 + 140 * (i / rows), y = 162 + row * step;
            if (row % 2 == 0) _ui.Box(x, y - 15, 134, 31, Sand, 5);
            _ui.Text(PhoneText.Money(list[i]), x + 125, y, 17, Black, 700, Right, 116);
        }
    }
}
#endif
