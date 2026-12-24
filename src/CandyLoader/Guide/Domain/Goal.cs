#nullable enable
namespace CandyLoader.Guide.Domain;

/// <summary>So many of one product. Quest: the quest it came from. By: who set it, for a shared goal.</summary>
public sealed record Goal(string Item, int Count, string Quest = "", string By = "")
{
    public const int Most = 999;
    public static bool Fits(int count) => count is >= 1 and <= Most;
}
