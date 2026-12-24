using CandyLoader.Guide.Domain;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>The recipes of 0.4.7f12, as read from the game's files.</summary>
internal static class GuideSample
{
    public static readonly string[] Goals = { "cocaine", "meth", "ogkush", "sourdiesel", "greencrack", "granddaddypurple" };

    private static Recipe Plant(string item, int? makes = 12) =>
        new(item, "pot", makes, new[] { new Ingredient(item == "cocaleaf" ? "cocaseed" : item + "seed", 1) }) { Grows = true };

    public static RecipeBook Book(int? cauldron = 10) => new(
        new[]
        {
            new Recipe("cocaine", "laboven", 1, new[] { new Ingredient("cocainebase", 1) }) { MostPerVisit = 10, Minutes = 360 },
            new Recipe("cocainebase", "cauldron", cauldron, new[] { new Ingredient("cocaleaf", 20), new Ingredient("gasoline", 1) }) { MostPerVisit = 1 },
            Plant("cocaleaf"),
            new Recipe("meth", "laboven", 10, new[] { new Ingredient("liquidmeth", 1) }) { MostPerVisit = 1, Minutes = 360 },
            new Recipe("liquidmeth", "chemistrystation", 1, new[] { new Ingredient("acid", 1), new Ingredient("pseudo", 1), new Ingredient("phosphorus", 1) }) { MostPerVisit = 1, Minutes = 480 },
            Plant("ogkush"), Plant("sourdiesel"), Plant("greencrack"), Plant("granddaddypurple"),
        },
        new[]
        {
            new ItemInfo("cocaine", "Cocaine"), new ItemInfo("cocainebase", "Cocaine Base"), new ItemInfo("cocaleaf", "Coca Leaf"),
            new ItemInfo("cocaseed", "Coca Seed", 150, new[] { "Salvador Moreno" }),
            new ItemInfo("gasoline", "Gasoline", 5, new[] { "Gas-Mart (West)", "Gas-Mart (Central)", "Oscar's Store" }),
            new ItemInfo("meth", "Meth"), new ItemInfo("liquidmeth", "Meth (Liquid)"),
            new ItemInfo("acid", "Acid", 40, new[] { "Oscar's Store" }), new ItemInfo("phosphorus", "Phosphorus", 40, new[] { "Oscar's Store" }),
            new ItemInfo("pseudo", "Pseudo", 80, new[] { "Shirley Watts" }), new ItemInfo("lowpseudo", "Low-Quality Pseudo", 60, new[] { "Shirley Watts" }),
            new ItemInfo("highpseudo", "High-Quality Pseudo", 110, new[] { "Shirley Watts" }),
            new ItemInfo("ogkush", "OG Kush"), new ItemInfo("ogkushseed", "OG Kush Seed", 30, new[] { "Albert Hoover" }),
            new ItemInfo("sourdiesel", "Sour Diesel"), new ItemInfo("sourdieselseed", "Sour Diesel Seed", 35, new[] { "Albert Hoover" }),
            new ItemInfo("greencrack", "Green Crack"), new ItemInfo("greencrackseed", "Green Crack Seed", 40, new[] { "Albert Hoover" }),
            new ItemInfo("granddaddypurple", "Granddaddy Purple"), new ItemInfo("granddaddypurpleseed", "Granddaddy Purple Seed", 45, new[] { "Albert Hoover" }),
            new ItemInfo("pot", "Saksı"), new ItemInfo("cauldron", "Cauldron", 3000, new[] { "Oscar's Store" }),
            new ItemInfo("laboven", "Lab Oven", 1000, new[] { "Oscar's Store" }), new ItemInfo("chemistrystation", "Chemistry Station", 1000, new[] { "Oscar's Store" }),
        },
        Goals, new[] { new[] { "pseudo", "lowpseudo", "highpseudo" } });

    public static readonly string[] Stations = { "pot", "cauldron", "laboven", "chemistrystation" };
}

public class PlannerTests
{
    /// <summary>A game in small: does what the plan says and hands back the stock.</summary>
    private sealed class World
    {
        public readonly Dictionary<string, int> Have = new(), Ripe = new(), Stations = new();
        /// <summary>What each occupied station holds: the item, how many, and whether it is done.</summary>
        public readonly List<(string Station, string Item, int Count, bool Done)> Jobs = new();

        public Stock Stock(RecipeBook book)
        {
            var s = new Stock(book);
            foreach (var (item, n) in Have) s.Add(item, n, "Barn");
            foreach (var (station, n) in Stations) for (int i = 0; i < n; i++) 
            {
                var here = Jobs.Where(j => j.Station == station).Skip(i).Take(1).ToList();
                s.AddStation(station, here.Count == 0, "Barn", here.Count > 0 && here[0].Done ? here[0].Item : "");
            }
            foreach (var j in Jobs) if (j.Done) s.AddRipe(j.Item, j.Count, "Barn"); else s.AddBusy(j.Item, j.Count, "Barn");
            return s;
        }

        public void Follow(PlanStep s, RecipeBook book)
        {
            switch (s.State)
            {
                case StepState.Take:
                    Have[s.Item] = Have.GetValueOrDefault(s.Item) + Jobs.Where(j => j.Done && j.Item == s.Item).Sum(j => j.Count);
                    Jobs.RemoveAll(j => j.Done && j.Item == s.Item);
                    break;
                case StepState.Clear:
                    Assert.Contains(Jobs, j => j.Done && j.Station == s.Recipe!.Station);
                    Jobs.RemoveAll(j => j.Done && j.Station == s.Recipe!.Station);
                    break;
                case StepState.Build: Stations[s.Recipe!.Station] = 1; break;
                case StepState.Wait:
                case StepState.Blocked:
                    Assert.NotEmpty(Jobs);
                    for (int i = 0; i < Jobs.Count; i++) Jobs[i] = Jobs[i] with { Done = true };
                    break;
                case StepState.Do when s.Recipe == null: Have[s.Item] = Have.GetValueOrDefault(s.Item) + s.Left; break;
                case StepState.Do:
                    foreach (var u in s.Recipe.Uses) Have[u.Item] -= u.Count * s.Now;
                    for (int i = 0, visits = s.Recipe.Grows ? s.Now : 1; i < visits; i++)
                        Jobs.Add((s.Recipe.Station, s.Item, s.Recipe.Makes!.Value * s.Now / visits, false));
                    break;
                default: Assert.Fail("not something to do: " + s.State); break;
            }
        }
    }

    private static void Check(Plan p, Goal goal, Stock stock)
    {
        var last = p.Step(goal.Item)!;
        Assert.Equal(goal.Count, last.Need);
        foreach (var s in p.Steps)
        {
            Assert.Equal(Math.Max(0, s.Need - stock.Have(s.Item)), s.Missing);
            Assert.Equal(s.Missing, s.Ripe + s.Coming + s.Left);
            Assert.True(s.Have >= 0 && s.Now >= 0 && s.Now <= s.Runs, s.Item);
            if (s.State == StepState.Do) Assert.True(s.Left > 0 && (s.Recipe == null || s.Now > 0));
            if (s.State == StepState.Done) Assert.True(s.Have >= s.Need);
            if (s.State == StepState.Later) Assert.Contains(s.Recipe!.Uses, u => p.Step(u.Item)!.Missing > 0);
            if (s.State is StepState.Blocked or StepState.Clear) Assert.Equal(0, stock.Free(s.Recipe!.Station));
            if (s.State == StepState.Do && s.Recipe is { Grows: false }) Assert.Equal(s.Now, s.Load);
            // Nothing that stands finished in a station may be waited for.
            if (s.State == StepState.Blocked) Assert.Null(stock.FullOf(s.Recipe!.Station));
            if (p.Done && s != last) Assert.Equal(0, s.Need);
        }
        if (p.Done) Assert.Null(p.Next); else Assert.Contains(p.Next, p.Steps);
    }

    /// <summary>From every start to the goal, one "now" at a time, never contradicting itself.</summary>
    [Theory]
    [InlineData(100)] [InlineData(1)]
    public void Following_the_one_next_step_always_reaches_the_goal(int stations)
    {
        var book = GuideSample.Book();
        int walks = 0;
        foreach (string item in GuideSample.Goals)
            foreach (int count in new[] { 1, 5, 10, 20, 37, 50, 100 })
                for (int start = 0; start < 5; start++)
                {
                    var world = new World();
                    if (start != 3) foreach (string s in GuideSample.Stations) world.Stations[s] = stations;
                    if (start == 1) foreach (var i in book.Items.Where(i => !GuideSample.Stations.Contains(i.Id))) world.Have[i.Id] = 7;
                    if (start == 2) world.Have[item] = count / 2;
                    // Every station holds something finished that the goal does not need.
                    if (start == 4) foreach (string s in GuideSample.Stations) for (int i = 0; i < stations; i++)
                        world.Jobs.Add((s, item == "ogkush" ? "greencrack" : "ogkush", 5, true));
                    var goal = new Goal(item, count);
                    var bought = new Dictionary<string, int>();
                    int moves = 0;
                    while (true)
                    {
                        var stock = world.Stock(book);
                        var plan = Planner.Make(goal, book, stock);
                        Check(plan, goal, stock);
                        if (plan.Done) break;
                        Assert.True(++moves < 1500, $"{item} {count} {start}");
                        if (plan.Next!.State == StepState.Do && plan.Next.Recipe == null)
                            bought[plan.Next.Item] = bought.GetValueOrDefault(plan.Next.Item) + plan.Next.Left;
                        world.Follow(plan.Next, book);
                        Assert.All(world.Have.Values, n => Assert.True(n >= 0));
                    }
                    if (item == "cocaine" && count == 20 && start == 0)
                        Assert.Equal(new Dictionary<string, int> { ["cocaseed"] = 4, ["gasoline"] = 2 }, bought);
                    walks++;
                }
        Assert.Equal(210, walks);
    }

    private static Stock Empty(RecipeBook book, bool stations = true)
    {
        var s = new Stock(book);
        if (stations) foreach (string id in GuideSample.Stations) s.AddStation(id, true);
        return s;
    }

    private static Plan Cocaine(Stock stock, RecipeBook book, int count = 20) => Planner.Make(new Goal("cocaine", count), book, stock);

    [Fact]
    public void Twenty_cocaine_from_nothing_reads_as_agreed()
    {
        var book = GuideSample.Book();
        var plan = Cocaine(Empty(book), book);
        Assert.Equal(new[] { "gasoline", "cocaseed", "cocaleaf", "cocainebase", "cocaine" }.OrderBy(x => x), plan.Steps.Select(s => s.Item).OrderBy(x => x));
        Assert.Equal("cocaine", plan.Steps[^1].Item);
        Assert.Equal("cocaseed", plan.Next!.Item);
        Assert.Equal((4, 40, 2, 20, 2), (plan.Step("cocaseed")!.Need, plan.Step("cocaleaf")!.Need, plan.Step("gasoline")!.Need,
            plan.Step("cocainebase")!.Need, plan.Step("cocainebase")!.Runs));
        Assert.DoesNotContain(plan.Steps, s => s.AtLeast);
    }

    [Fact]
    public void An_unknown_yield_makes_everything_before_it_at_least()
    {
        var book = GuideSample.Book(cauldron: null);
        var plan = Cocaine(Empty(book), book);
        Assert.True(plan.Step("cocaleaf")!.AtLeast && plan.Step("cocaseed")!.AtLeast && plan.Step("gasoline")!.AtLeast);
        Assert.False(plan.Step("cocainebase")!.AtLeast || plan.Step("cocaine")!.AtLeast);
        Assert.NotNull(plan.Next);
    }

    [Fact]
    public void A_busy_oven_is_waited_for_and_not_offered()
    {
        var book = GuideSample.Book();
        var stock = new Stock(book);
        stock.AddStation("laboven", free: false);
        stock.AddBusy("cocaine", 10, "Barn");
        stock.Add("cocainebase", 10, "Barn");
        var plan = Cocaine(stock, book);
        var step = plan.Step("cocaine")!;
        Assert.Equal((StepState.Blocked, 10, 10, 0), (step.State, step.Coming, step.Left, step.Now));
        Assert.Same(step, plan.Next);
        stock.AddStation("laboven", free: true);
        Assert.Equal((StepState.Do, 10), (Cocaine(stock, book).Next!.State, Cocaine(stock, book).Next!.Now));
    }

    [Fact]
    public void A_station_full_of_something_else_is_to_be_emptied()
    {
        var book = GuideSample.Book();
        var stock = new Stock(book);
        stock.AddStation("laboven", false, "Barn");
        stock.Add("cocainebase", 10, "Barn");
        Assert.Equal(StepState.Blocked, Cocaine(stock, book, 10).Next!.State);
        stock.AddStation("laboven", false, "Bungalow", "meth");
        Assert.Equal(("cocaine", StepState.Clear), (Cocaine(stock, book, 10).Next!.Item, Cocaine(stock, book, 10).Next!.State));
        Assert.Equal(("meth", "Bungalow"), (stock.FullOf("laboven"), stock.StationPlace("laboven")));
    }

    [Fact]
    public void One_visit_is_the_same_number_on_the_card_and_on_the_page()
    {
        var book = GuideSample.Book();
        var stock = Empty(book);
        stock.Add("cocainebase", 7, "Barn");
        var next = Cocaine(stock, book).Next!;
        Assert.Equal((7, 7, 3), (next.Now, next.Load, next.Visits)); // 7 now, then 10 and 3
        var later = Cocaine(Empty(book), book).Step("cocaine")!;
        Assert.Equal((10, 2), (later.Load, later.Visits));
    }

    [Fact]
    public void Seeds_go_into_the_free_pots_only()
    {
        var book = GuideSample.Book();
        var stock = new Stock(book);
        stock.Add("ogkushseed", 9, "Barn");
        foreach (bool free in new[] { true, false, true }) stock.AddStation("pot", free);
        Assert.Equal(2, Planner.Make(new Goal("ogkush", 100), book, stock).Next!.Now);
    }

    [Fact]
    public void Ripe_comes_before_everything_else()
    {
        var book = GuideSample.Book();
        var stock = Empty(book);
        stock.Add("cocainebase", 10, "Barn");
        stock.AddRipe("cocaleaf", 12, "Barn");
        var next = Cocaine(stock, book).Next!;
        Assert.Equal(("cocaleaf", StepState.Take, 12), (next.Item, next.State, next.Ripe));
    }

    [Fact]
    public void Every_kind_of_pseudo_counts_as_pseudo()
    {
        var book = GuideSample.Book();
        var stock = Empty(book);
        stock.Add("lowpseudo", 1, "Barn"); stock.Add("highpseudo", 2, "Bungalow");
        Assert.Equal(3, stock.Have("pseudo"));
        Assert.Equal(new[] { "lowpseudo", "highpseudo" }, book.Others("pseudo").Select(o => o.Id));
        var plan = Planner.Make(new Goal("meth", 30), book, stock);
        Assert.Equal(StepState.Done, plan.Step("pseudo")!.State);
        Assert.Equal(new[] { ("Barn", 1), ("Bungalow", 2) }, stock.Places("pseudo"));
    }

    [Fact]
    public void Recipes_that_go_in_circles_are_left_out()
    {
        Recipe R(string to, string from) => new(to, "x", 1, new[] { new Ingredient(from, 1) });
        var book = new RecipeBook(new[] { R("a", "b"), R("b", "c"), R("c", "a"), R("d", "d"), R("a", "z") }, Array.Empty<ItemInfo>(), new[] { "a", "c", "d" });
        Assert.Equal("b", book.For("a")!.Uses[0].Item);
        Assert.Null(book.For("c"));
        Assert.Null(book.For("d"));
        Assert.Equal(new[] { "a" }, book.Goals);
        Assert.Equal(3, Planner.Make(new Goal("a", 1), book, new Stock(book)).Steps.Count);
    }

    [Theory]
    [InlineData("Acquire 20x cocaine", "cocaine", 20)]
    [InlineData("Deliver 5x OG Kush to Thomas.", "ogkush", 5)]
    [InlineData("20 x Meth", "meth", 20)]
    [InlineData("20x Meth (Liquid)", null, 0)]
    [InlineData("10x OG Kush Seed", null, 0)]
    [InlineData("Get 20x cocaine base", null, 0)]
    [InlineData("20x cocaines", null, 0)]
    [InlineData("Cocaine", null, 0)]
    [InlineData("0x cocaine", null, 0)]
    [InlineData("5000x cocaine", null, 0)]
    public void Only_an_exact_product_name_with_a_count_becomes_a_suggestion(string text, string? item, int count)
    {
        var goal = QuestMatch.Find(new[] { new QuestLine("The Cartel", text) }, GuideSample.Book());
        Assert.Equal(item, goal?.Item);
        if (item != null) Assert.Equal((count, "The Cartel"), (goal!.Count, goal.Quest));
    }
}
