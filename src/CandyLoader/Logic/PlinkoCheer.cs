#nullable enable
using System;
using System.Linq;
using System.Text.Json.Serialization;
using CandyLoader.Logic.Net;

namespace CandyLoader.Logic;

/// <summary>What everybody is told when a ball lands in a 20× slot. The host decides it with the round.</summary>
public sealed record PlinkoCheer(Guid RoundId, string Name, int Win, int Count)
{
    public const string Event = "jackpot";
    /// <summary>One for the whole room in this time, so easy odds do not turn it into noise. The banner stays 9 s.</summary>
    public const double PauseSeconds = 12;
    private const int MaxName = 32;
    private const int Top = 2000; // hundredths: the 20× slots

    public static bool Deserves(PlinkoNet.Result result) =>
        Enumerable.Range(0, result.Count).Any(i => PlinkoNet.Multipliers[result.SlotAt(i)] == Top);

    /// <summary>Seconds after the result until every ball has landed: the news must not run ahead of the balls.</summary>
    public double Delay => PlinkoRound.Duration(Count) + .4;

    public string Text => Name + " " + PhoneText.Money(Win) + " kazandı!";

    private sealed class Wire
    {
        [JsonPropertyName("roundId")] public Guid RoundId { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("win")] public int Win { get; set; }
        [JsonPropertyName("count")] public int Count { get; set; }
    }

    public string Encode() => Json.Write(new Wire { RoundId = RoundId, Name = Name, Win = Win, Count = Count });

    /// <summary>Null for anything that is not a complete, sensible message. Never throws.</summary>
    public static PlinkoCheer? Decode(string? data)
    {
        if (string.IsNullOrWhiteSpace(data) || data.Length > 1024) return null;
        if (!Json.TryRead<Wire>(data, out var w) || w == null || w.RoundId == Guid.Empty || w.Win <= 0
            || !PlinkoNet.Counts.Contains(w.Count)) return null;
        string name = Access.Domain.RoomRules.Clean(w.Name, MaxName);
        return name.Length == 0 ? null : new PlinkoCheer(w.RoundId, name, w.Win, w.Count);
    }
}
