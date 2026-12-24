#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Guide.Application;

/// <summary>
/// The only place that puts a step into words, so the card, the row and the step page cannot disagree. Names are the
/// game's own; everything around them is Turkish.
/// </summary>
public static class GuideText
{
    public const string NoShop = "Nerede satıldığı bilinmiyor", UnknownYield = "Bu sürümde bilinmiyor";

    public static string Money(long amount) => amount.ToString("N0", CultureInfo.InvariantCulture).Replace(',', '.') + " $";

    /// <summary>What to do, and the line under it.</summary>
    public static (string Title, string Detail) Say(PlanStep s, RecipeBook book, Stock stock)
    {
        var item = book.Info(s.Item);
        var r = s.Recipe;
        if (r == null)
        {
            string shop = item.Shops.Count > 0 ? item.Shops[0] : NoShop;
            if (s.AtLeast) return ("Satın al: " + item.Name, $"en az {s.Left} adet · {shop}");
            return ($"Satın al: {s.Left} {item.Name}", item.Price is { } price && item.Shops.Count > 0 ? $"{shop} · {Money((long)s.Left * price)}" : shop);
        }
        var station = book.Info(r.Station);
        switch (s.State)
        {
            case StepState.Take: return ($"Topla: {stock.Ripe(s.Item)} {item.Name}", r.Grows ? "Saksıda hazır" : station.Name + " içinde hazır");
            case StepState.Wait: return ("Bekle: " + item.Name, r.Grows ? stock.Busy(s.Item) + " adet büyüyor" : station.Name + " çalışıyor");
            case StepState.Blocked: return ("Bekle: " + item.Name, r.Grows ? "Bütün saksılar dolu" : station.Name + " dolu");
            case StepState.Clear:
                return ("Boşalt: " + station.Name, $"İçinde hazır {book.Info(stock.FullOf(r.Station) ?? "").Name} var");
            case StepState.Build:
                return ("Kur: " + station.Name, r.Grows ? "Mülkünde saksı yok"
                    : station.Shops.Count > 0 && station.Price is { } cost ? station.Shops[0] + " · " + Money(cost) : NoShop);
        }
        if (r.Grows) return ($"Ek: {s.Now} {book.Info(r.Uses[0].Item).Name}", item.Name + " verir");
        return ("Hazırla: " + item.Name, string.Join(" + ", r.Uses.Select(u => $"{u.Count * s.Now} {book.Info(u.Item).Name}")) + " · " + station.Name);
    }

    /// <summary>The one or two words of a row.</summary>
    public static string State(PlanStep s, Plan plan, RecipeBook book) =>
        s == plan.Next && s.State is not (StepState.Wait or StepState.Blocked) ? "Şimdi" : s.State switch
        {
            StepState.Skip => "Gerekmiyor",
            StepState.Done => "Tamam",
            StepState.Take => "Toplanabilir",
            StepState.Wait or StepState.Blocked => "Bekleniyor",
            StepState.Clear => "Yer dolu",
            StepState.Build => book.Info(s.Recipe!.Station).Name + " yok",
            StepState.Later => "Sırada",
            _ => "Yapılabilir",
        };

    /// <summary>Where an item is: the place itself, or the biggest of several.</summary>
    public static string Where(IReadOnlyList<(string Place, int Count)> places)
    {
        if (places.Count == 0) return "Yok";
        var (place, count) = places.OrderByDescending(p => p.Count).First();
        return $"{place} · {count}" + (places.Count > 1 ? $", +{places.Count - 1} yer" : "");
    }

    public static bool Waiting(PlanStep s) => s.State is StepState.Wait or StepState.Blocked;

    public static string From(Goal goal, bool shared) =>
        shared ? "Ortak hedef · " + goal.By : goal.Quest.Length > 0 ? "Görev · " + goal.Quest : "Kendi hedefin";
}
