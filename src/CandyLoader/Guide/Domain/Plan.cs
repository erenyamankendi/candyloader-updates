#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Guide.Domain;

public enum StepState
{
    /// <summary>The goal no longer needs it.</summary>
    Skip,
    Done,
    /// <summary>Finished and waiting to be collected.</summary>
    Take,
    /// <summary>Enough is growing or cooking.</summary>
    Wait,
    /// <summary>The station is not owned yet.</summary>
    Build,
    /// <summary>Its ingredients come first.</summary>
    Later,
    /// <summary>The ingredients are there, but every station is at work.</summary>
    Blocked,
    /// <summary>As Blocked, but one of them only holds something finished that this goal does not need.</summary>
    Clear,
    /// <summary>To be made, or bought when it has no recipe.</summary>
    Do,
}

/// <summary>One item on the way to the goal. Missing = Ripe + Coming + Left, always.</summary>
public sealed record PlanStep(string Item, Recipe? Recipe, StepState State)
{
    public int Need { get; init; }
    public int Have { get; init; }
    public int Missing { get; init; }
    public int Ripe { get; init; }
    public int Coming { get; init; }
    /// <summary>What still has to be made or bought.</summary>
    public int Left { get; init; }
    /// <summary>How many runs Left takes, and how many of them can be started now.</summary>
    public int Runs { get; init; }
    public int Now { get; init; }
    /// <summary>How many runs go into one visit: what can be started now, else as many as will fit. A plant: one pot.</summary>
    public int Load => Recipe == null || Recipe.Grows ? 1 : Now > 0 ? Now : Math.Clamp(Runs, 1, Most);
    /// <summary>How many visits Runs takes, the first with Load in it.</summary>
    public int Visits => Runs == 0 ? 0 : 1 + (Runs - Load + Most - 1) / Most;
    private int Most => Math.Max(1, Recipe?.MostPerVisit ?? 1);
    /// <summary>A yield after it is unknown, so Need is the least it can be.</summary>
    public bool AtLeast { get; init; }
}

/// <summary>The way to the goal, first material first. Next is the one thing to do now; null when the goal is reached.</summary>
public sealed record Plan(Goal Goal, IReadOnlyList<PlanStep> Steps, PlanStep? Next)
{
    public PlanStep? Step(string item) => Steps.FirstOrDefault(s => s.Item == item);
    public PlanStep Last => Steps[^1];
    public bool Done => Last.State == StepState.Done;
}
