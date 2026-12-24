#nullable enable
using System;
using System.Collections.Generic;

namespace CandyLoader.Guide.Domain;

public sealed record Ingredient(string Item, int Count);

/// <summary>How one item is made at one station. Makes: what a single run gives, null when this game version does not tell.</summary>
public sealed record Recipe(string Item, string Station, int? Makes, IReadOnlyList<Ingredient> Uses)
{
    /// <summary>How many runs fit in one go. Null: no limit known.</summary>
    public int? MostPerVisit { get; init; }
    /// <summary>In game minutes, when known.</summary>
    public int? Minutes { get; init; }
    /// <summary>A plant: one run fills one pot, and what it gives is only about right.</summary>
    public bool Grows { get; init; }
}

/// <summary>What the game calls an item or a station and where it is sold. No price: no shop is known.</summary>
public sealed record ItemInfo(string Id, string Name, int? Price = null, IReadOnlyList<string>? Shops = null)
{
    public IReadOnlyList<string> Shops { get; } = Shops ?? Array.Empty<string>();
}
