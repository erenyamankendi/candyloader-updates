#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CandyLoader.Logic.Net;

public static class Protocol
{
    /// <summary>2: roles and permitted features come from the host's role-feature table.</summary>
    public const int Version = 2;
}

/// <summary>One keyed, revisioned piece of host-authoritative state.</summary>
public sealed record StateEntry(string Key, long Rev, string Value);

// Message bodies. They come from untrusted peers, so every property has a safe default.

public sealed class HiBody
{
    public int Protocol { get; set; }
    /// <summary>What the guest files its key under. Since protocol 2 this is the host's realm, not one save;
    /// the name stays so an older guest still answers and is told about the version.</summary>
    public string WorldId { get; set; } = "";
}

public sealed class HelloBody
{
    public int Protocol { get; set; }
    public string ModVersion { get; set; } = "";
    public string GameVersion { get; set; } = "";
    public string Platform { get; set; } = "";
    public string PlayerCode { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public Dictionary<string, int> Modules { get; set; } = new();
    public string? MemberKey { get; set; }
    public string? InvitePassword { get; set; }
    /// <summary>What else this version understands (RoomNet.Id). An older side ignores the field and sends none.</summary>
    public List<string> Supports { get; set; } = new();
}

public sealed class WelcomeBody
{
    public string RoleId { get; set; } = "";
    public string RoleName { get; set; } = "";
    /// <summary>What this guest may do now. For its screens only: the host checks every message itself.</summary>
    public List<string> Features { get; set; } = new();
    public string MemberKey { get; set; } = "";
    public string WorldId { get; set; } = "";
    public List<StateEntry> Snapshot { get; set; } = new();
}

public sealed class RejectBody
{
    public string Reason { get; set; } = "";
}

public sealed class RequestBody
{
    public long ReqId { get; set; }
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class ResultBody
{
    public long ReqId { get; set; }
    public bool Ok { get; set; }
    public string? Error { get; set; }
}

public sealed class ActionBody
{
    public long ActId { get; set; }
    public string Module { get; set; } = "";
    public string Name { get; set; } = "";
    public string Data { get; set; } = "";
}

public sealed class EventBody
{
    public string Module { get; set; } = "";
    public string Name { get; set; } = "";
    public string Data { get; set; } = "";
}

public sealed class PingBody
{
    public int RttMs { get; set; }
}

/// <summary>System.Text.Json with default options and enums written as strings.</summary>
public static class Json
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions();
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>False on any exception or a null result; never throws.</summary>
    public static bool TryRead<T>(string text, out T? value)
    {
        try
        {
            value = JsonSerializer.Deserialize<T>(text, Options);
            return value != null;
        }
        catch (Exception)
        {
            value = default;
            return false;
        }
    }
}
