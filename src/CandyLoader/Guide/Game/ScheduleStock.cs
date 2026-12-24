using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Net;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.EntityFramework;
using Il2CppScheduleOne.Growing;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.ObjectScripts;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Product;
using GameProperty = Il2CppScheduleOne.Property.Property;
using Business = Il2CppScheduleOne.Property.Business;
using Slots = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.ItemFramework.ItemSlot>;

namespace CandyLoader.Guide.Game;

/// <summary>
/// Counts what the player carries and what stands in the owned properties: shelves, pots and stations. Only reads.
/// Null when any part could not be read, because half a count would send the player shopping for nothing.
/// </summary>
internal sealed class ScheduleStock : IStockReader
{
    private const string OnPlayer = "Üstünde";

    public Stock? Read(RecipeBook book)
    {
        try
        {
            if (!PlayerSingleton<PlayerInventory>.InstanceExists || GameProperty.OwnedProperties == null) return null;
            var stock = new Stock(book);
            foreach (var slot in Each(PlayerSingleton<PlayerInventory>.Instance.GetAllInventorySlots())) Add(stock, slot, OnPlayer);
            var seen = new HashSet<IntPtr>();
            for (int i = 0; i < GameProperty.OwnedProperties.Count; i++) Walk(stock, book, GameProperty.OwnedProperties[i], seen);
            for (int i = 0; Business.OwnedBusinesses != null && i < Business.OwnedBusinesses.Count; i++) Walk(stock, book, Business.OwnedBusinesses[i], seen);
            return stock;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("rehber stoku", e);
            return null;
        }
    }

    private static void Walk(Stock stock, RecipeBook book, GameProperty? property, HashSet<IntPtr> seen)
    {
        if (property == null || !seen.Add(property.Pointer) || property.BuildableItems == null) return;
        string place = NetRuntime.Clean(property.PropertyName);
        for (int i = 0; i < property.BuildableItems.Count; i++)
        {
            var item = property.BuildableItems[i];
            if (item == null || item.IsDestroyed || item.isGhost || !seen.Add(item.Pointer)) continue;
            Count(stock, book, item, place);
        }
    }

    private static void Count(Stock stock, RecipeBook book, BuildableItem item, string place)
    {
        if (item.TryCast<PlaceableStorageEntity>() is { } shelf)
        {
            if (shelf.StorageEntity != null) Add(stock, shelf.StorageEntity.ItemSlots, place);
        }
        else if (item.TryCast<SurfaceStorageEntity>() is { } onWall)
        {
            if (onWall.StorageEntity != null) Add(stock, onWall.StorageEntity.ItemSlots, place);
        }
        else if (item.TryCast<DryingRack>() is { } rack)
        {
            Add(stock, rack.ItemSlots, place);
            // What hangs has left its slot, and stays the same item.
            for (int i = 0; rack.DryingOperations != null && i < rack.DryingOperations.Count; i++)
                if (rack.DryingOperations[i] is { } hanging && !string.IsNullOrEmpty(hanging.ItemID)) stock.Add(hanging.ItemID, hanging.Quantity, place);
        }
        else if (item.TryCast<Pot>() is { } pot) Grow(stock, pot, place);
        else if (item.TryCast<Cauldron>() is { } cauldron)
        {
            bool cooking = cauldron.RemainingCookTime > 0;
            var product = cauldron.CocaineBaseDefinition;
            if (cooking && product != null) stock.AddBusy(product.ID, book.For(product.ID)?.Makes ?? 1, place);
            Station(stock, Stations.Cauldron, cauldron.ItemSlots, cauldron.OutputSlot, cooking, "", place);
        }
        else if (item.TryCast<LabOven>() is { } oven)
        {
            var op = oven.CurrentOperation;
            string done = "";
            if (op != null && !string.IsNullOrEmpty(op.ProductID))
            {
                int count = Math.Max(1, op.Cookable == null ? 1 : op.Cookable.ProductQuantity) * op.IngredientQuantity;
                if (op.IsReady()) stock.AddRipe(done = op.ProductID, count, place); else stock.AddBusy(op.ProductID, count, place);
            }
            Station(stock, Stations.Oven, oven.ItemSlots, oven.OutputSlot, op != null, done, place);
        }
        else if (item.TryCast<ChemistryStation>() is { } chemistry)
        {
            var op = chemistry.CurrentCookOperation;
            string done = "";
            if (op?.Recipe?.Product?.Item is { } product)
            {
                if (op.IsComplete()) stock.AddRipe(done = product.ID, op.Recipe.Product.Quantity, place);
                else stock.AddBusy(product.ID, op.Recipe.Product.Quantity, place);
            }
            Station(stock, Stations.Chemistry, chemistry.ItemSlots, chemistry.OutputSlot, op != null, done, place);
        }
        else
            Add(stock, item.TryCast<MixingStation>()?.ItemSlots ?? item.TryCast<PackagingStation>()?.ItemSlots
                ?? item.TryCast<BrickPress>()?.ItemSlots, place);
    }

    private static void Grow(Stock stock, Pot pot, string place)
    {
        var plant = pot.Plant;
        if (plant == null)
        {
            stock.AddStation(Stations.Pot, true, place);
            return;
        }
        var fruit = plant.TryCast<CocaPlant>()?.Harvestable ?? plant.TryCast<WeedPlant>()?.BranchPrefab;
        var product = fruit == null ? null : fruit.Product;
        bool ripe = plant.IsFullyGrown;
        stock.AddStation(Stations.Pot, false, place, ripe && product != null ? product.ID : "");
        if (fruit == null || product == null) return;
        int each = Math.Max(1, fruit.ProductQuantity);
        if (ripe) stock.AddRipe(product.ID, (plant.ActiveHarvestables?.Count ?? 0) * each, place);
        else stock.AddBusy(product.ID, (int)Math.Round(plant.BaseYieldQuantity * plant.YieldMultiplier) * each, place);
    }

    /// <summary>
    /// What lies in the output is ready to be collected; a station is free when it neither works nor holds any.
    /// Done: the finished job that still has to be taken out of it.
    /// </summary>
    private static void Station(Stock stock, string key, Slots? slots, ItemSlot? output, bool working, string done, string place)
    {
        bool full = output != null && output.ItemInstance != null && output.Quantity > 0;
        stock.AddStation(key, !working && !full, place, done.Length > 0 ? done : full && !working ? output!.ItemInstance!.ID : "");
        if (full) stock.AddRipe(output!.ItemInstance!.ID, Amount(output), place);
        foreach (var slot in Each(slots))
            if (output == null || slot.Pointer != output.Pointer) Add(stock, slot, place);
    }

    private static void Add(Stock stock, Slots? slots, string place)
    {
        foreach (var slot in Each(slots)) Add(stock, slot, place);
    }

    private static void Add(Stock stock, ItemSlot slot, string place)
    {
        if (slot.ItemInstance != null && slot.Quantity > 0) stock.Add(slot.ItemInstance.ID, Amount(slot), place);
    }

    /// <summary>A packaged product counts for what is in it: a brick is twenty.</summary>
    private static int Amount(ItemSlot slot) => slot.ItemInstance.TryCast<ProductItemInstance>()?.GetTotalAmount() ?? slot.Quantity;

    private static IEnumerable<ItemSlot> Each(Slots? slots)
    {
        for (int i = 0; slots != null && i < slots.Count; i++)
            if (slots[i] != null) yield return slots[i];
    }
}
