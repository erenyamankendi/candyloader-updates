#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CandyLoader.Logic.Net;

/// <summary>Direction of a CandyNet message. Written on the wire as S or C.</summary>
public enum Dir { ToServer, ToClient }

/// <summary>CandyNet message type. Written on the wire as the enum name.</summary>
public enum MsgType { Hi, Hello, Welcome, Reject, State, Request, Result, Action, Event, Ping }

public sealed record NetMessage(Dir Dir, MsgType Type, long Seq, string Body);

/// <summary>
/// Wire format of one chunk: cn1|&lt;S|C&gt;|&lt;Type&gt;|&lt;seq&gt;|&lt;part&gt;/&lt;total&gt;|&lt;payload slice&gt;.
/// part is 1-based. Only the first six '|' are separators, so a payload may contain '|'. No game references.
/// </summary>
public static class Envelope
{
    public const string VariableName = "candynet";
    public const string Prefix = "cn1|";
    public const int DefaultChunkChars = 900;

    /// <summary>
    /// The longest chunk a receiver queues; a longer one is dropped unread. Encode's chunks (DefaultChunkChars of
    /// payload plus a short header) stay well under it.
    /// </summary>
    public const int MaxChunkChars = 2000;

    /// <summary>True when a VariableDatabase variable name belongs to CandyNet (ordinal prefix match).</summary>
    public static bool IsOurs(string? variableName) =>
        variableName != null && variableName.StartsWith(VariableName, StringComparison.Ordinal);

    public static IReadOnlyList<string> Encode(NetMessage m, int chunkChars = DefaultChunkChars)
    {
        if (chunkChars < 1) throw new ArgumentOutOfRangeException(nameof(chunkChars));
        var body = m.Body ?? "";
        int total = Math.Max(1, (body.Length + chunkChars - 1) / chunkChars);
        var head = Prefix + (m.Dir == Dir.ToServer ? "S" : "C") + "|" + m.Type + "|" +
                   m.Seq.ToString(CultureInfo.InvariantCulture) + "|";
        var result = new List<string>(total);
        for (int i = 0; i < total; i++)
        {
            int start = i * chunkChars;
            int len = Math.Min(chunkChars, body.Length - start);
            result.Add(head + (i + 1).ToString(CultureInfo.InvariantCulture) + "/" +
                       total.ToString(CultureInfo.InvariantCulture) + "|" + body.Substring(start, len));
        }
        return result;
    }
}

/// <summary>
/// Reassembles chunks per sender. Anything malformed, oversized or stale is ignored without throwing.
/// </summary>
public sealed class ChunkAssembler
{
    private const int MaxPendingPerSender = 16;

    private sealed class Pending
    {
        public Dir Dir;
        public MsgType Type;
        public long Seq;
        public int Total;
        public double Started;
        public int Received;
        public string?[] Parts = Array.Empty<string?>();
    }

    private readonly int _maxParts;
    private readonly double _staleSeconds;
    // sender key -> (message key -> partial message)
    private readonly Dictionary<string, Dictionary<string, Pending>> _pending = new();

    public ChunkAssembler(int maxParts = 64, double staleSeconds = 30)
    {
        _maxParts = maxParts;
        _staleSeconds = staleSeconds;
    }

    /// <summary>Returns the complete message when this chunk finishes one, otherwise null.</summary>
    public NetMessage? Accept(string senderKey, string chunk, double now)
    {
        try
        {
            return AcceptCore(senderKey, chunk, now);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Forget(string senderKey) => _pending.Remove(senderKey);

    private NetMessage? AcceptCore(string senderKey, string chunk, double now)
    {
        if (senderKey == null || chunk == null || !chunk.StartsWith(Envelope.Prefix, StringComparison.Ordinal))
            return null;

        var f = chunk.Split(new[] { '|' }, 6);
        if (f.Length != 6) return null; // f[0] is "cn1"

        Dir dir;
        if (f[1] == "S") dir = Dir.ToServer;
        else if (f[1] == "C") dir = Dir.ToClient;
        else return null;

        if (!TryParseType(f[2], out var type)) return null;
        if (!long.TryParse(f[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var seq)) return null;

        var pt = f[4].Split('/');
        if (pt.Length != 2) return null;
        if (!int.TryParse(pt[0], NumberStyles.None, CultureInfo.InvariantCulture, out var part)) return null;
        if (!int.TryParse(pt[1], NumberStyles.None, CultureInfo.InvariantCulture, out var total)) return null;
        if (total < 1 || total > _maxParts || part < 1 || part > total) return null;

        var payload = f[5];
        if (total == 1) return new NetMessage(dir, type, seq, payload);

        Purge(now);
        if (!_pending.TryGetValue(senderKey, out var mine))
            _pending[senderKey] = mine = new Dictionary<string, Pending>();

        var key = f[1] + "|" + f[2] + "|" + f[3];
        if (!mine.TryGetValue(key, out var p))
        {
            if (mine.Count >= MaxPendingPerSender) return null;
            p = new Pending { Dir = dir, Type = type, Seq = seq, Total = total, Started = now, Parts = new string?[total] };
            mine[key] = p;
        }
        else if (p.Total != total)
        {
            return null; // conflicting total for the same message: ignore this chunk
        }

        if (p.Parts[part - 1] == null)
        {
            p.Parts[part - 1] = payload;
            p.Received++;
        }
        if (p.Received < p.Total) return null;

        mine.Remove(key);
        if (mine.Count == 0) _pending.Remove(senderKey);
        var sb = new StringBuilder();
        foreach (var s in p.Parts) sb.Append(s);
        return new NetMessage(p.Dir, p.Type, p.Seq, sb.ToString());
    }

    private void Purge(double now)
    {
        List<string>? emptySenders = null;
        foreach (var sender in _pending)
        {
            List<string>? stale = null;
            foreach (var m in sender.Value)
                if (now - m.Value.Started > _staleSeconds) (stale ??= new List<string>()).Add(m.Key);
            if (stale != null) foreach (var k in stale) sender.Value.Remove(k);
            if (sender.Value.Count == 0) (emptySenders ??= new List<string>()).Add(sender.Key);
        }
        if (emptySenders != null) foreach (var s in emptySenders) _pending.Remove(s);
    }

    private static bool TryParseType(string s, out MsgType type)
    {
        // Enum.TryParse would also accept numbers and comma lists; only exact names are valid.
        foreach (var name in Enum.GetNames(typeof(MsgType)))
        {
            if (name == s)
            {
                type = (MsgType)Enum.Parse(typeof(MsgType), name);
                return true;
            }
        }
        type = default;
        return false;
    }
}
