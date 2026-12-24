using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Guide.Infrastructure;
using Xunit;

namespace CandyLoader.Tests;

internal sealed class MemoryGoals : IGoalStore
{
    public readonly Dictionary<(string World, GoalKind Kind), Goal> Kept = new();
    public Goal? Load(string world, GoalKind kind) => Kept.GetValueOrDefault((world, kind));
    public void Save(string world, GoalKind kind, Goal? goal)
    {
        if (goal == null) Kept.Remove((world, kind)); else Kept[(world, kind)] = goal;
    }
}

public sealed class GuideServiceTests : IDisposable
{
    /// <summary>Stands for the game, the roles and the disk.</summary>
    private sealed class Fake : IRecipeSource, IStockReader, IQuestReader, IGuideAccess
    {
        public RecipeBook? Book = GuideSample.Book();
        public Action<Stock>? Fill;
        public bool NoStock;
        public List<QuestLine> Lines = new();
        public int Reads;
        public bool CanView { get; set; } = true;
        public bool CanShare { get; set; } = true;
        public int BookReads;
        RecipeBook? IRecipeSource.Read() { BookReads++; return Book; }
        Stock? IStockReader.Read(RecipeBook book)
        {
            Reads++;
            if (NoStock) return null;
            var s = new Stock(book);
            foreach (string id in GuideSample.Stations) s.AddStation(id, true);
            Fill?.Invoke(s);
            return s;
        }
        IReadOnlyList<QuestLine> IQuestReader.Read() => Lines;
    }

    private readonly Fake _game = new();
    private readonly MemoryGoals _store = new();
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CandyGuide-" + Guid.NewGuid().ToString("N"))).FullName;
    private GuideService New() => new(_game, _game, _game, _store, _game);
    public void Dispose() => Directory.Delete(_dir, true);

    private GuideService In(string world = "w1") { var g = New(); g.Enter(world); g.Refresh(); return g; }

    [Fact]
    public void Own_goal_goes_before_the_shared_one_and_gives_way_to_it()
    {
        var g = In();
        Assert.Null(g.Goal);
        g.Shared = new Goal("meth", 20, By: "Yaman");
        Assert.Equal(("meth", true), (g.Goal!.Item, g.IsShared));
        g.SetOwn(new Goal("cocaine", 5));
        Assert.Equal(("cocaine", false), (g.Goal!.Item, g.IsShared));
        Assert.Equal("cocaine", g.Plan!.Goal.Item);
        g.SetOwn(null);
        Assert.Equal(("meth", true), (g.Goal!.Item, g.IsShared));
        Assert.Equal("meth", g.Plan!.Goal.Item);
    }

    [Fact]
    public void Each_world_keeps_its_own_goal()
    {
        In("w1").SetOwn(new Goal("cocaine", 5));
        var g = In("w2");
        Assert.Null(g.Goal);
        g.SetOwn(new Goal("meth", 10));
        g.Enter("w1");
        Assert.Equal(("cocaine", 5), (g.Goal!.Item, g.Goal.Count));
        g.Leave();
        Assert.Null(g.Goal);
        Assert.Null(g.Plan);
    }

    [Fact]
    public void Nothing_is_read_before_a_world_or_without_the_right()
    {
        var g = New();
        Assert.False(g.Refresh());
        g.Enter("w1");
        _game.CanView = false;
        Assert.False(g.Refresh());
        Assert.Equal(0, _game.Reads);
    }

    [Fact]
    public void Refresh_tells_only_real_changes()
    {
        var g = In();
        g.SetOwn(new Goal("cocaine", 20));
        g.Refresh();
        Assert.False(g.Refresh());
        _game.Fill = s => s.Add("cocaseed", 4, "Barn");
        Assert.True(g.Refresh());
        Assert.Equal("cocaleaf", g.Plan!.Next!.Item);
        Assert.False(g.Refresh());
        _game.Fill = s => s.Add("cocaseed", 4, "Bungalow");
        Assert.True(g.Refresh());
    }

    [Fact]
    public void Unread_stock_is_said_and_never_taken_for_zero()
    {
        var g = In();
        g.SetOwn(new Goal("cocaine", 20));
        _game.NoStock = true;
        Assert.True(g.Refresh());
        Assert.Null(g.Plan);
        Assert.Equal("Stok okunamadı", g.Trouble);
        _game.NoStock = false;
        g.Refresh();
        Assert.Null(g.Trouble);
        Assert.NotNull(g.Plan);
    }

    [Fact]
    public void A_goal_without_a_recipe_says_so()
    {
        _game.Book = null;
        var g = In();
        g.SetOwn(new Goal("cocaine", 20));
        Assert.Equal("Tarifler okunamadı", g.Trouble);
        for (int i = 0; i < 30; i++) g.Refresh();
        Assert.InRange(_game.BookReads, 2, 5); // a costly read, not to be repeated each second
        _game.Book = GuideSample.Book();
        for (int i = 0; i < 11; i++) g.Refresh();
        Assert.Null(g.Trouble);
        g.SetOwn(new Goal("shroom", 1));
        Assert.Equal("Tarifi okunamadı", g.Trouble);
    }

    [Fact]
    public void A_quest_is_only_offered()
    {
        _game.Lines.Add(new QuestLine("Finishing the Job", "Get 20x cocaine"));
        var g = In();
        Assert.Null(g.Goal);
        Assert.Equal(("cocaine", 20, "Finishing the Job"), (g.Suggestion!.Item, g.Suggestion.Count, g.Suggestion.Quest));
    }

    // ---- the shared goal, on the host ----

    [Fact]
    public void Shared_goal_takes_known_products_and_sane_counts_only()
    {
        RecipeBook? book = null;
        var s = new SharedGoal(_store, "w1", () => book);
        Assert.Equal(SharedGoal.NotReady, s.Set("cocaine", 5, "Ada"));
        book = GuideSample.Book();
        foreach (string? item in new[] { null, "", "cocaleaf", "x" }) Assert.Equal(SharedGoal.NoProduct, s.Set(item, 5, "Ada"));
        foreach (int count in new[] { 0, -1, 1000 }) Assert.Equal(SharedGoal.BadCount, s.Set("cocaine", count, "Ada"));
        Assert.Null(s.Current);
        Assert.Null(s.Set("cocaine", 999, "Ada"));
        Assert.Equal(new Goal("cocaine", 999, By: "Ada"), new SharedGoal(_store, "w1", () => book).Current);
        Assert.Null(new SharedGoal(_store, "w2", () => book).Current);
        Assert.True(s.Clear());
        Assert.False(s.Clear());
        Assert.Empty(_store.Kept);
    }

    // ---- the file ----

    private string FilePath => Path.Combine(_dir, "guide.json");
    private readonly List<string> _warnings = new();
    private JsonGoalStore File2() => new(FilePath, _warnings.Add);

    [Fact]
    public void The_file_keeps_both_goals_of_every_world()
    {
        var f = File2();
        f.Save("w1", GoalKind.Own, new Goal("cocaine", 20, "Finishing the Job"));
        f.Save("w1", GoalKind.Shared, new Goal("meth", 10, By: "Ada"));
        f.Save("w2", GoalKind.Own, new Goal("ogkush", 1));
        f.Save("w2", GoalKind.Own, null);
        f = File2();
        Assert.Equal(new Goal("cocaine", 20, "Finishing the Job"), f.Load("w1", GoalKind.Own));
        Assert.Equal(new Goal("meth", 10, By: "Ada"), f.Load("w1", GoalKind.Shared));
        Assert.Null(f.Load("w2", GoalKind.Own));
        Assert.DoesNotContain("w2", File.ReadAllText(FilePath));
        Assert.Empty(_warnings);
    }

    [Theory]
    [InlineData("{ broken")] [InlineData("null")] [InlineData("[]")]
    public void A_damaged_file_is_set_aside(string text)
    {
        File.WriteAllText(FilePath, text);
        var f = File2();
        Assert.Null(f.Load("w1", GoalKind.Own));
        Assert.Equal(text, File.ReadAllText(FilePath + ".bad"));
        Assert.Single(_warnings);
        f.Save("w1", GoalKind.Own, new Goal("meth", 1));
        Assert.NotNull(File2().Load("w1", GoalKind.Own));
    }

    [Theory]
    [InlineData("""{"Worlds":{"w1":null}}""")]
    [InlineData("""{"Worlds":{"w1":{"Own":{"Item":"","Count":5}}}}""")]
    [InlineData("""{"Worlds":{"w1":{"Own":{"Item":"meth","Count":0}}}}""")]
    [InlineData("""{"Worlds":{"w1":{"Own":{"Item":"meth","Count":100000}}}}""")]
    [InlineData("{}")]
    public void Nonsense_written_by_hand_is_no_goal(string text)
    {
        File.WriteAllText(FilePath, text);
        Assert.Null(File2().Load("w1", GoalKind.Own));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void A_file_that_cannot_be_written_warns_and_the_goal_still_works()
    {
        var f = File2();
        Directory.CreateDirectory(FilePath);
        f.Save("w1", GoalKind.Own, new Goal("meth", 1));
        f.Save("w1", GoalKind.Own, new Goal("meth", 5));
        Assert.Equal(5, f.Load("w1", GoalKind.Own)!.Count);
        Assert.Single(_warnings);
        Directory.Delete(FilePath);
    }

    // ---- the one sentence ----

    private (string, string) Say(string item, int count, Action<Stock>? fill = null, RecipeBook? book = null, bool stations = true)
    {
        book ??= GuideSample.Book();
        var stock = new Stock(book);
        if (stations) foreach (string id in GuideSample.Stations) stock.AddStation(id, true);
        fill?.Invoke(stock);
        return GuideText.Say(Planner.Make(new Goal(item, count), book, stock).Next!, book, stock);
    }

    [Fact]
    public void Sentences_read_as_in_the_approved_design()
    {
        Assert.Equal(("Satın al: 4 Coca Seed", "Salvador Moreno · 600 $"), Say("cocaine", 20));
        Assert.Equal(("Satın al: Coca Seed", "en az 2 adet · Salvador Moreno"), Say("cocaine", 20, book: GuideSample.Book(null)));
        Assert.Equal(("Ek: 1 Coca Seed", "Coca Leaf verir"), Say("cocaine", 20, s => s.Add("cocaseed", 4, "")));
        Assert.Equal(("Bekle: Coca Leaf", "48 adet büyüyor"), Say("cocaine", 20, s => { s.AddBusy("cocaleaf", 48, ""); s.Add("gasoline", 2, ""); }));
        Assert.Equal(("Topla: 48 Coca Leaf", "Saksıda hazır"), Say("cocaine", 20, s => s.AddRipe("cocaleaf", 48, "")));
        Assert.Equal(("Hazırla: Cocaine Base", "20 Coca Leaf + 1 Gasoline · Cauldron"), Say("cocaine", 20, s => { s.Add("cocaleaf", 48, ""); s.Add("gasoline", 2, ""); }));
        Assert.Equal(("Topla: 10 Cocaine Base", "Cauldron içinde hazır"), Say("cocaine", 20, s => s.AddRipe("cocainebase", 10, "")));
        Assert.Equal(("Bekle: Cocaine", "Lab Oven çalışıyor"), Say("cocaine", 20, s => s.AddBusy("cocaine", 20, "")));
        Assert.Equal(("Kur: Lab Oven", "Oscar's Store · 1.000 $"), Say("cocaine", 20, s => s.Add("cocainebase", 20, ""), stations: false));
        Assert.Equal(("Kur: Saksı", "Mülkünde saksı yok"), Say("ogkush", 5, s => s.Add("ogkushseed", 20, ""), stations: false));
        Assert.Equal(("Bekle: OG Kush", "Bütün saksılar dolu"), Say("ogkush", 5, s => { s.Add("ogkushseed", 20, ""); s.AddStation("pot", false); }, stations: false));
        Assert.Equal(("Bekle: Meth", "Lab Oven dolu"), Say("meth", 10, s => { s.Add("liquidmeth", 1, ""); s.AddStation("laboven", false); }, stations: false));
        Assert.Equal(("Boşalt: Lab Oven", "İçinde hazır Meth var"), Say("cocaine", 20, s => { s.Add("cocainebase", 20, ""); s.AddStation("laboven", false, "Barn", "meth"); }, stations: false));
        Assert.Equal(("Boşalt: Saksı", "İçinde hazır OG Kush var"), Say("cocaine", 20, s => { s.Add("cocaseed", 4, ""); s.Add("gasoline", 2, ""); s.AddStation("cauldron", true); s.AddStation("laboven", true); s.AddStation("pot", false, "Barn", "ogkush"); }, stations: false));
        var unsold = new RecipeBook(GuideSample.Book().Recipes, new[] { new ItemInfo("ogkushseed", "OG Kush Seed") }, GuideSample.Goals);
        Assert.Equal(("Satın al: 1 OG Kush Seed", "Nerede satıldığı bilinmiyor"), Say("ogkush", 5, book: unsold));
    }

    [Fact]
    public void State_words_name_the_next_step_apart()
    {
        var book = GuideSample.Book();
        var stock = new Stock(book);
        stock.AddStation("pot", true);
        var plan = Planner.Make(new Goal("cocaine", 20), book, stock);
        string Word(string item) => GuideText.State(plan.Step(item)!, plan, book);
        Assert.Equal(("Şimdi", "Yapılabilir", "Sırada", "Cauldron yok"), (Word("cocaine"), Word("gasoline"), Word("cocaleaf"), Word("cocainebase")));
    }

    [Fact]
    public void Places_stay_readable_however_many_there_are()
    {
        Assert.Equal("Yok", GuideText.Where(Array.Empty<(string, int)>()));
        Assert.Equal("Barn · 7", GuideText.Where(new[] { ("Barn", 7) }));
        Assert.Equal("Barn · 7, +2 yer", GuideText.Where(new[] { ("Üstünde", 1), ("Barn", 7), ("Bungalow", 2) }));
    }

    [Fact]
    public void A_chain_that_ends_in_the_unknown_is_seen()
    {
        var full = GuideSample.Book();
        Assert.False(full.Broken("meth"));
        var half = new RecipeBook(full.Recipes.Where(r => r.Item != "liquidmeth"), full.Items, full.Goals);
        Assert.True(half.Broken("meth"));
        Assert.False(half.Broken("cocaine"));
    }

    [Fact]
    public void Where_a_goal_comes_from()
    {
        Assert.Equal("Görev · Finishing the Job", GuideText.From(new Goal("cocaine", 20, "Finishing the Job"), false));
        Assert.Equal("Ortak hedef · Ada", GuideText.From(new Goal("cocaine", 20, By: "Ada"), true));
        Assert.Equal("Kendi hedefin", GuideText.From(new Goal("cocaine", 20), false));
    }
}
