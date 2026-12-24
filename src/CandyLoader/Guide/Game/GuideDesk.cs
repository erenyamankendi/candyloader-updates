using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Guide.Infrastructure;
using CandyLoader.Logic;
using CandyLoader.Net;
using MelonLoader;

namespace CandyLoader.Guide.Game;

/// <summary>Puts the guide's parts together and says which world is open. The only place that knows all of them.</summary>
internal static class GuideDesk
{
    /// <summary>The guide asks the same table as everything else.</summary>
    private sealed class RoleAccess : IGuideAccess
    {
        public bool CanView => NetRuntime.Can(ScheduleAccess.GuideView);
        public bool CanShare => NetRuntime.Can(ScheduleAccess.GuideGoal);
    }

    private static readonly JsonGoalStore Store = new(NetFiles.GuidePath, text => Melon<CandyLoaderMod>.Logger.Warning("CandyLoader: " + text));
    private static bool _told;

    internal static GuideService Service { get; } = new(new ScheduleRecipes(), new ScheduleStock(), new ScheduleQuests(), Store, new RoleAccess());

    /// <summary>The host's world: its shared goal comes from this computer's file.</summary>
    internal static SharedGoal Host(string world)
    {
        Service.Enter(world);
        var shared = new SharedGoal(Store, world, Service.Recipes);
        Service.Shared = shared.Current;
        return shared;
    }

    /// <summary>What was read, once a game start, so a wrong number can be found in the log. No player names.</summary>
    internal static void TellOnce()
    {
        if (_told || Service.Book is not { } book || Service.Stock is not { } stock) return;
        _told = true;
        var log = Melon<CandyLoaderMod>.Logger;
        log.Msg($"Rehber: {book.Recipes.Count} tarif, {book.Goals.Count} ürün ({string.Join(", ", book.Goals.Select(g => book.Info(g).Name))}).");
        foreach (var r in book.Recipes)
            log.Msg($"Rehber tarif: {r.Makes?.ToString() ?? "?"} {book.Info(r.Item).Name} = " +
                string.Join(" + ", r.Uses.Select(u => $"{u.Count} {book.Info(u.Item).Name}{Price(book.Info(u.Item))}")) + $" · {book.Info(r.Station).Name}");
        log.Msg("Rehber stok: " + string.Join(", ", new[] { Stations.Pot, Stations.Cauldron, Stations.Oven, Stations.Chemistry }
            .Select(s => $"{book.Info(s).Name} {stock.Free(s)}/{stock.Stations(s)} boş")));
    }

    private static string Price(ItemInfo item) => item.Price is { } price ? $" ({price} $, {string.Join("/", item.Shops)})" : "";
}
