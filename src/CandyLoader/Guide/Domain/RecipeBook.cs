#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Guide.Domain;

/// <summary>
/// Every recipe the guide knows, one per item and never in a circle, with the names around them. Items that can stand
/// in for each other are one item here, under the first of their group.
/// </summary>
public sealed class RecipeBook
{
    private readonly Dictionary<string, Recipe> _recipes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ItemInfo> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _main = new(StringComparer.Ordinal);

    public RecipeBook(IEnumerable<Recipe> recipes, IEnumerable<ItemInfo> items, IEnumerable<string> goals,
        IEnumerable<IReadOnlyList<string>>? sameItems = null)
    {
        foreach (var group in sameItems ?? Array.Empty<IReadOnlyList<string>>())
            foreach (string id in group.Skip(1)) _main.TryAdd(id, group[0]);
        foreach (var i in items) _items.TryAdd(i.Id, i);
        foreach (var r in recipes)
            if (!_recipes.ContainsKey(r.Item) && !r.Uses.Any(u => Needs(u.Item, r.Item))) _recipes.Add(r.Item, r);
        Goals = goals.Where(_recipes.ContainsKey).Distinct().ToList();
    }

    /// <summary>The products a goal can name.</summary>
    public IReadOnlyList<string> Goals { get; }
    public IReadOnlyCollection<ItemInfo> Items => _items.Values;
    public IReadOnlyCollection<Recipe> Recipes => _recipes.Values;

    public Recipe? For(string item) => _recipes.TryGetValue(item, out var r) ? r : null;
    public ItemInfo Info(string id) => _items.TryGetValue(id, out var i) ? i : new ItemInfo(id, id);
    public string Main(string item) => _main.TryGetValue(item, out string? main) ? main : item;
    /// <summary>What can be used in place of this item.</summary>
    public IReadOnlyList<ItemInfo> Others(string item) => _main.Where(m => m.Value == item).Select(m => Info(m.Key)).ToList();

    /// <summary>Something on the way to it is neither made nor sold, as far as could be read.</summary>
    public bool Broken(string item) => For(item) is { } r ? r.Uses.Any(u => Broken(u.Item)) : Info(item).Shops.Count == 0;

    private bool Needs(string item, string wanted) =>
        item == wanted || _recipes.TryGetValue(item, out var r) && r.Uses.Any(u => Needs(u.Item, wanted));
}
