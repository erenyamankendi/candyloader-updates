using System;
using System.Collections.Generic;

namespace CandyLoader.Logic;

/// <summary>
/// What an ATM hands out. The game's buttons are 20, 50, 100, 500, 1,000 and "Max", and "Max" is the last number of
/// that list, 5,000. With larger numbers in the list the same screen gives larger amounts.
/// </summary>
public static class WithdrawRule
{
    /// <summary>The most cash a player can hold in the game; anything above it is lost.</summary>
    public const float MostCash = 1_000_000_000f;

    /// <summary>One for each button; the last is the most "Max" gives.</summary>
    public static IReadOnlyList<int> Amounts { get; } = new[] { 100, 1_000, 10_000, 100_000, 1_000_000, (int)MostCash };

    public static float Allowed(float asked, float cash) => Math.Min(asked, Math.Max(0f, MostCash - cash));
}
