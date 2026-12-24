#nullable enable
using System;
using System.Linq;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Guide.Application;

/// <summary>The room's goal, on the host. Who may change it is asked before this; what it may become is decided here.</summary>
public sealed class SharedGoal
{
    public const string NotReady = "Tarifler henüz okunamadı.", NoProduct = "Bu ürünün tarifi yok.", BadCount = "Adet 1 ile 999 arasında olmalı.";

    private readonly IGoalStore _store;
    private readonly string _world;
    private readonly Func<RecipeBook?> _book;

    public SharedGoal(IGoalStore store, string world, Func<RecipeBook?> book)
    {
        _store = store;
        _world = world;
        _book = book;
        Current = store.Load(world, GoalKind.Shared);
    }

    public Goal? Current { get; private set; }

    /// <summary>Null when it was set, else why not.</summary>
    public string? Set(string? item, int count, string by)
    {
        var book = _book();
        if (book == null) return NotReady;
        if (item == null || !book.Goals.Contains(item)) return NoProduct;
        if (!Goal.Fits(count)) return BadCount;
        Keep(new Goal(item, count, By: by));
        return null;
    }

    /// <summary>False when there was none.</summary>
    public bool Clear()
    {
        if (Current == null) return false;
        Keep(null);
        return true;
    }

    /// <summary>"20 Cocaine", for the log.</summary>
    public string Describe() => Current == null ? "yok" : $"{Current.Count} {_book()?.Info(Current.Item).Name ?? Current.Item}";

    private void Keep(Goal? goal)
    {
        Current = goal;
        _store.Save(_world, GoalKind.Shared, goal);
    }
}
