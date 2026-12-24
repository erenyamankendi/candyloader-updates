using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Net;
using Il2CppScheduleOne;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Growing;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.ObjectScripts;
using Il2CppScheduleOne.Product;
using Il2CppScheduleOne.StationFramework;
using Il2CppScheduleOne.UI.Shop;
using Il2CppScheduleOne.UI.Stations;
using CandyRecipe = CandyLoader.Guide.Domain.Recipe;

namespace CandyLoader.Guide.Game;

/// <summary>
/// Reads every recipe out of the running game: seeds, cookable items, the chemistry station's list, prices and shops.
/// What cannot be read is left out, never guessed.
/// </summary>
internal sealed class ScheduleRecipes : IRecipeSource
{
    private const string MainPseudo = "pseudo"; // of the three kinds, the one the guide tells to buy

    public RecipeBook? Read()
    {
        try { return Build(); }
        catch (Exception e) { NetRuntime.ErrorOnce("rehber tarifleri", e); return null; }
    }

    private static RecipeBook? Build()
    {
        if (!PersistentSingleton<Registry>.InstanceExists || ShopInterface.AllShops == null || ShopInterface.AllShops.Count == 0) return null;
        var all = PersistentSingleton<Registry>.Instance.GetAllItems();
        if (all == null || all.Count == 0) return null;

        var recipes = new List<CandyRecipe>();
        var same = new List<IReadOnlyList<string>>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var made = new HashSet<string>(StringComparer.Ordinal); // sold as a product, so it can be a goal
        string? leaf = null;
        Cauldron? cauldron = null;

        for (int i = 0; i < all.Count; i++)
        {
            var def = all[i];
            if (def == null || string.IsNullOrEmpty(def.ID)) continue;
            names[def.ID] = NetRuntime.Clean(def.Name);
            if (def.TryCast<ProductDefinition>() != null) made.Add(def.ID);
            // One odd item must not take the others with it.
            NetRuntime.Guard("rehber: " + def.ID, () =>
            {
                if (def.TryCast<SeedDefinition>() is { } seed) Grown(seed, recipes, ref leaf);
                else if (def.TryCast<BuildableItemDefinition>()?.BuiltItem is { } built) Station(built, def.ID, def.Name, names, ref cauldron);
                if (def.TryCast<StorableItemDefinition>() is { StationItem: { } inStation } item) Cooked(item, inStation, recipes);
            });
        }
        if (cauldron != null && leaf != null) NetRuntime.Guard("rehber: kazan", () => Boiled(cauldron, leaf, recipes));
        bool mixed = false;
        NetRuntime.Guard("rehber: kimya", () => mixed = Mixed(recipes, same));

        var shops = Shops();
        names[Stations.Pot] = "Saksı";
        var infos = names.Select(n => new ItemInfo(n.Key, n.Value,
            shops.TryGetValue(n.Key, out var s) ? s.Price : null, shops.TryGetValue(n.Key, out s) ? s.Shops : null)).ToList();
        foreach (var (key, id) in StationItems)
            if (shops.TryGetValue(id, out var s)) infos.Insert(0, new ItemInfo(key, names[key], s.Price, s.Shops));

        // The stations' products first, then what only grows, cheapest seed first.
        int Rank(CandyRecipe r) => !r.Grows ? 0 : shops.TryGetValue(r.Uses[0].Item, out var s) ? 1 + s.Price : int.MaxValue;
        var goals = recipes.Where(r => made.Contains(r.Item)).OrderBy(Rank).ThenBy(r => names[r.Item], StringComparer.Ordinal).Select(r => r.Item).ToList();
        var book = new RecipeBook(recipes, infos, goals, same);
        // Without the station's list its products would look like something to buy.
        if (!mixed) book = new RecipeBook(recipes, infos, goals.Where(g => !book.Broken(g)).ToList(), same);
        return book.Recipes.Count == 0 ? null : book;
    }

    private static readonly Dictionary<string, string> StationItems = new(); // our key -> the game's item

    private static void Station(Il2CppScheduleOne.EntityFramework.BuildableItem built, string id, string name, Dictionary<string, string> names, ref Cauldron? cauldron)
    {
        var pot = built.TryCast<Cauldron>();
        cauldron ??= pot;
        string? key = pot != null ? Stations.Cauldron : built.TryCast<LabOven>() != null ? Stations.Oven
            : built.TryCast<ChemistryStation>() != null ? Stations.Chemistry : null;
        if (key == null) return;
        StationItems[key] = id;
        names[key] = NetRuntime.Clean(name);
    }

    private static void Grown(SeedDefinition seed, List<CandyRecipe> recipes, ref string? leaf)
    {
        var plant = seed.PlantPrefab;
        if (plant == null) return;
        var coca = plant.TryCast<CocaPlant>();
        var fruit = coca != null ? coca.Harvestable : plant.TryCast<WeedPlant>()?.BranchPrefab;
        if (fruit == null || fruit.Product == null) return;
        if (coca != null) leaf = fruit.Product.ID;
        int yield = plant.BaseYieldQuantity * Math.Max(1, fruit.ProductQuantity);
        recipes.Add(new CandyRecipe(fruit.Product.ID, Stations.Pot, yield > 0 ? yield : null, new[] { new Ingredient(seed.ID, 1) }) { Grows = true });
    }

    private static void Cooked(StorableItemDefinition item, StationItem inStation, List<CandyRecipe> recipes)
    {
        var modules = inStation.Modules;
        if (modules == null) return;
        for (int i = 0; i < modules.Count; i++)
        {
            var cook = modules[i] == null ? null : modules[i].TryCast<CookableModule>();
            if (cook == null || cook.Product == null) continue;
            recipes.Add(new CandyRecipe(cook.Product.ID, Stations.Oven, cook.ProductQuantity > 0 ? cook.ProductQuantity : null, new[] { new Ingredient(item.ID, 1) })
            {
                MostPerVisit = cook.CookType == CookableModule.ECookableType.Solid ? Math.Max(1, LabOven.SOLID_INGREDIENT_COOK_LIMIT) : 1,
                Minutes = cook.CookTime > 0 ? cook.CookTime : null,
            });
        }
    }

    private static void Boiled(Cauldron cauldron, string leaf, List<CandyRecipe> recipes)
    {
        var product = cauldron.CocaineBaseDefinition;
        int leaves = Cauldron.COCA_LEAF_REQUIRED;
        if (product == null || leaves <= 0) return;
        recipes.Add(new CandyRecipe(product.ID, Stations.Cauldron, VerifiedNumbers.CauldronMakes(NetRuntime.GameVersion),
            new[] { new Ingredient(leaf, leaves), new Ingredient(VerifiedNumbers.CauldronLiquid, VerifiedNumbers.CauldronLiquidCount) }) { MostPerVisit = 1 });
    }

    private static bool Mixed(List<CandyRecipe> recipes, List<IReadOnlyList<string>> same)
    {
        var screens = UnityEngine.Object.FindObjectsOfType<ChemistryStationInterface>(true);
        if (screens == null || screens.Length == 0 || screens[0].Recipes == null) return false;
        var list = screens[0].Recipes;
        for (int i = 0; i < list.Count; i++)
        {
            var r = list[i];
            if (r == null || r.Product?.Item == null || r.Ingredients == null || r.Ingredients.Count == 0) continue;
            var uses = new List<Ingredient>();
            for (int k = 0; k < r.Ingredients.Count; k++)
            {
                var ids = new List<string>();
                var items = r.Ingredients[k].Items;
                for (int j = 0; items != null && j < items.Count; j++)
                    if (items[j] != null) ids.Add(items[j].ID);
                if (ids.Count == 0 || r.Ingredients[k].Quantity <= 0) { uses.Clear(); break; }
                if (ids.Remove(MainPseudo)) ids.Insert(0, MainPseudo);
                if (ids.Count > 1) same.Add(ids);
                uses.Add(new Ingredient(ids[0], r.Ingredients[k].Quantity));
            }
            if (uses.Count == 0) continue;
            recipes.Add(new CandyRecipe(r.Product.Item.ID, Stations.Chemistry, r.Product.Quantity > 0 ? r.Product.Quantity : null, uses)
                { MostPerVisit = 1, Minutes = r.CookTime_Mins > 0 ? r.CookTime_Mins : null });
        }
        return list.Count > 0;
    }

    /// <summary>The lowest price of each item and the shops that ask it: one price is shown, so it must hold in each of them.</summary>
    private static Dictionary<string, (int Price, List<string> Shops)> Shops()
    {
        var found = new Dictionary<string, (int Price, List<string> Shops)>(StringComparer.Ordinal);
        for (int i = 0; i < ShopInterface.AllShops.Count; i++)
        {
            var shop = ShopInterface.AllShops[i];
            if (shop == null || shop.Listings == null || string.IsNullOrWhiteSpace(shop.ShopName)) continue;
            string name = NetRuntime.Clean(shop.ShopName);
            for (int k = 0; k < shop.Listings.Count; k++)
            {
                var listing = shop.Listings[k];
                if (listing?.Item == null) continue;
                int price = (int)Math.Round(listing.Price);
                if (!found.TryGetValue(listing.Item.ID, out var known) || price < known.Price) found[listing.Item.ID] = (price, new List<string> { name });
                else if (price == known.Price && !known.Shops.Contains(name)) known.Shops.Add(name);
            }
        }
        return found;
    }
}
