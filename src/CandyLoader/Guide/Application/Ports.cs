#nullable enable
using System.Collections.Generic;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Guide.Application;

/// <summary>The game's recipes, names and shops. Null while they cannot be read yet.</summary>
public interface IRecipeSource { RecipeBook? Read(); }

/// <summary>What the player has right now. Null when it could not be read: that is not the same as nothing.</summary>
public interface IStockReader { Stock? Read(RecipeBook book); }

/// <summary>The open lines of the active quests.</summary>
public interface IQuestReader { IReadOnlyList<QuestLine> Read(); }

public enum GoalKind { Own, Shared }

/// <summary>Goals outlive the game session. Neither call throws: a goal that cannot be kept still holds for this session.</summary>
public interface IGoalStore
{
    Goal? Load(string world, GoalKind kind);
    /// <summary>Null removes it.</summary>
    void Save(string world, GoalKind kind, Goal? goal);
}

/// <summary>What the role-feature table allows the player here.</summary>
public interface IGuideAccess
{
    bool CanView { get; }
    bool CanShare { get; }
}
