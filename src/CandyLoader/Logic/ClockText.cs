#nullable enable
namespace CandyLoader.Logic;

/// <summary>The game stores time of day as a 24-hour number (1830 = 18:30). No game references.</summary>
public static class ClockText
{
    public static string Format(int time24) => $"{time24 / 100:00}:{time24 % 100:00}";
}
