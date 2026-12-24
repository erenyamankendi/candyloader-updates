#nullable enable
using System;
using System.Linq;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Guide.Application;

/// <summary>What the guide pages show: the one goal, the plan to it and the quest that could become a goal.</summary>
public sealed class GuideService
{
    public const string NoBook = "Tarifler okunamadı", NoRecipe = "Tarifi okunamadı", NoStock = "Stok okunamadı";

    private readonly IRecipeSource _recipes;
    private readonly IStockReader _reader;
    private readonly IQuestReader _quests;
    private readonly IGoalStore _store;
    private readonly IGuideAccess _access;
    private string? _world;
    private string _shown = "";
    private int _rest; // refreshes to go before unreadable recipes are tried again

    private const int RestAfterFailure = 10;

    public GuideService(IRecipeSource recipes, IStockReader stock, IQuestReader quests, IGoalStore store, IGuideAccess access)
    {
        _recipes = recipes;
        _reader = stock;
        _quests = quests;
        _store = store;
        _access = access;
    }

    /// <summary>There is a world to keep a goal for.</summary>
    public bool Open => _world != null;
    public bool CanView => _access.CanView;
    public bool CanShare => _access.CanShare;

    public Goal? Own { get; private set; }

    private Goal? _shared;
    /// <summary>The room's goal, as the host last told it.</summary>
    public Goal? Shared
    {
        get => _shared;
        set { _shared = value; Think(); }
    }

    /// <summary>One goal at a time: the player's own, else the room's.</summary>
    public Goal? Goal => Own ?? Shared;
    public bool IsShared => Own == null && Shared != null;

    public RecipeBook? Book { get; private set; }
    public Stock? Stock { get; private set; }
    public Goal? Suggestion { get; private set; }
    public Plan? Plan { get; private set; }
    /// <summary>Why there is a goal but no plan.</summary>
    public string? Trouble => Goal == null || Plan != null ? null : Book == null ? NoBook : Book.For(Goal.Item) == null ? NoRecipe : NoStock;

    public void Enter(string world)
    {
        if (_world == world) return;
        Leave();
        _world = world;
        Own = _store.Load(world, GoalKind.Own);
    }

    public void Leave()
    {
        _world = null;
        Own = _shared = Suggestion = null;
        Book = null;
        Stock = null;
        Plan = null;
        _shown = "";
        _rest = 0;
    }

    /// <summary>Null drops it, and the room's goal shows again.</summary>
    public void SetOwn(Goal? goal)
    {
        if (_world == null) return;
        Own = goal;
        _store.Save(_world, GoalKind.Own, goal);
        Think();
    }

    /// <summary>The recipes, read when they are first asked for. They do not change while a world is open.</summary>
    public RecipeBook? Recipes() => _world == null ? null : Book ??= _recipes.Read();

    /// <summary>Reads the game again. True when something on the pages is different now.</summary>
    public bool Refresh()
    {
        if (_world == null || !CanView) return false;
        // Reading the recipes goes through every item of the game: not each second when it fails.
        var book = Book == null && _rest > 0 ? null : Recipes();
        _rest = book != null ? 0 : _rest > 0 ? _rest - 1 : RestAfterFailure;
        Stock = book == null ? null : _reader.Read(book);
        Suggestion = book == null ? null : QuestMatch.Find(_quests.Read(), book);
        Think();
        string now = Print();
        if (now == _shown) return false;
        _shown = now;
        return true;
    }

    private void Think() => Plan = Goal == null || Book?.For(Goal.Item) == null || Stock == null ? null : Planner.Make(Goal, Book, Stock);

    /// <summary>Everything the pages take from the game, as one text to compare.</summary>
    private string Print() => Trouble + "|" + Suggestion + "|" + (Book == null) + "|" + Goal + "|" + (Plan == null ? "" : string.Join(";",
        Plan.Steps.Select(s => $"{s.Item},{s.State},{s.Need},{s.Have},{s.Ripe},{s.Coming},{s.Left},{s.Now},{Stock!.Ripe(s.Item)},{Stock.Busy(s.Item)}," +
            (s.Recipe is { } r ? $"{Stock.Stations(r.Station)},{Stock.Free(r.Station)},{Stock.FullOf(r.Station)},{Stock.StationPlace(r.Station)}," : "") +
            string.Join(",", Stock.Places(s.Item)))));
}
