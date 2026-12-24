#nullable enable
using CandyLoader.Access.Domain;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Logic.Net;

/// <summary>
/// The room's goal on the wire. As with RoomNet, it is in no module list, so a version without the guide can still
/// join, and Hello's Supports says who has it. Only the goal travels: everybody plans from their own game.
/// </summary>
public static class GuideNet
{
    public const string Id = "guide";

    // Asked of the host
    public const string Set = "set", Clear = "clear";
    // Told to a guest who may see the guide
    public const string GoalIs = "goal";

    public const string NoGuide = "Rehber şu an kullanılamıyor.";

    public static EventBody Tell(Goal? goal) => new()
    {
        Module = Id, Name = GoalIs,
        Data = Json.Write(new GoalBody { Item = goal?.Item, Count = goal?.Count ?? 0, By = goal?.By }),
    };

    /// <summary>False: not a goal message, or a malformed one. A goal of null says there is none.</summary>
    public static bool ReadGoal(EventBody e, out Goal? goal)
    {
        goal = null;
        if (e.Module != Id || e.Name != GoalIs || !Json.TryRead<GoalBody>(e.Data, out var body) || body == null) return false;
        string item = RoomRules.Clean(body.Item, 64);
        if (item.Length == 0) return true;
        if (!Goal.Fits(body.Count)) return false;
        goal = new Goal(item, body.Count, By: RoomRules.Clean(body.By, 64));
        return true;
    }
}

public sealed class GuideRequest
{
    public string? Item { get; set; }
    public int Count { get; set; }
}

public sealed class GoalBody
{
    public string? Item { get; set; }
    public int Count { get; set; }
    public string? By { get; set; }
}
