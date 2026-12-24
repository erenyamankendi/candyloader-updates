#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Guide.Domain;

/// <summary>What is there right now: items in hand, items ready in a station, items still being made, and the stations.</summary>
public sealed class Stock
{
    private readonly RecipeBook _book;
    private readonly List<(string Item, int Count, string Place)> _have = new(), _ripe = new(), _busy = new();
    private readonly List<(string Id, bool Free, string Place, string Holds)> _stations = new();

    public Stock(RecipeBook book) => _book = book;

    public void Add(string item, int count, string place) => Put(_have, item, count, place);
    /// <summary>Finished, but still in the pot or station.</summary>
    public void AddRipe(string item, int count, string place) => Put(_ripe, item, count, place);
    /// <summary>Growing or cooking.</summary>
    public void AddBusy(string item, int count, string place) => Put(_busy, item, count, place);
    /// <summary>Free: a new run can start in it. Holds: the finished item that keeps it occupied until it is taken out.</summary>
    public void AddStation(string id, bool free, string place = "", string holds = "") => _stations.Add((id, free, place, holds));

    public int Have(string item) => Sum(_have, item);
    public int Ripe(string item) => Sum(_ripe, item);
    public int Busy(string item) => Sum(_busy, item);
    public int Stations(string id) => _stations.Count(s => s.Id == id);
    public int Free(string id) => _stations.Count(s => s.Id == id && s.Free);

    /// <summary>The finished item in the first station of this kind that only has to be emptied, or null.</summary>
    public string? FullOf(string id) => _stations.Where(s => s.Id == id && !s.Free && s.Holds.Length > 0).Select(s => s.Holds).FirstOrDefault();
    /// <summary>Where to go for this station: to a free one, else to one that can be emptied, else to any.</summary>
    public string StationPlace(string id) => _stations.Where(s => s.Id == id).OrderBy(s => s.Free ? 0 : s.Holds.Length > 0 ? 1 : 2)
        .Select(s => s.Place).FirstOrDefault() ?? "";

    /// <summary>Where the item in hand is, in the order it was found.</summary>
    public IReadOnlyList<(string Place, int Count)> Places(string item) => ByPlace(_have, item);
    /// <summary>Where the finished item waits.</summary>
    public IReadOnlyList<(string Place, int Count)> RipePlaces(string item) => ByPlace(_ripe, item);

    private void Put(List<(string, int, string)> list, string item, int count, string place)
    {
        if (count > 0) list.Add((_book.Main(item), count, place));
    }

    private static int Sum(List<(string Item, int Count, string Place)> list, string item) =>
        list.Where(e => e.Item == item).Sum(e => e.Count);

    private static IReadOnlyList<(string, int)> ByPlace(List<(string Item, int Count, string Place)> list, string item) =>
        list.Where(e => e.Item == item).GroupBy(e => e.Place).Select(g => (g.Key, g.Sum(e => e.Count))).ToList();
}
