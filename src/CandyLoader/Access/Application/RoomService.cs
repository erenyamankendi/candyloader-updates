#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CandyLoader.Access.Domain;

namespace CandyLoader.Access.Application;

/// <summary>
/// The room's memory and its use cases: visits, warnings, bans, notes and the log. It does not ask who may do what;
/// whoever takes the request does (AccessService, RoomRules). Not thread-safe. Changes stay pending until TrySave.
/// </summary>
public sealed class RoomService
{
    public const int MaxAudit = 1000, AuditCut = 200;
    private const int MaxWarnings = 50;
    private const double RetrySeconds = 5;
    private const double LongestStretch = 300; // counted every minute; more means the computer slept or its clock moved

    private readonly IRoomStore _store;
    private readonly Func<DateTime> _utcNow;
    private readonly Func<string> _newId;
    private readonly Dictionary<string, PlayerRecord> _people = new(StringComparer.Ordinal);
    private readonly List<Ban> _bans = new();
    private readonly List<AuditEntry> _audit = new();      // oldest first
    private readonly List<AuditEntry> _unwritten = new();
    private readonly Dictionary<string, (int Count, DateTime Since)> _here = new(StringComparer.Ordinal);
    private bool _dirty, _failed;
    private double _retryAt;

    public RoomService(IRoomStore store, Func<DateTime> utcNow, Func<string> newId)
    {
        _store = store;
        _utcNow = utcNow;
        _newId = newId;
        var data = store.Load();
        if (data != null)
        {
            foreach (var p in data.People) _people[p.UserId] = p;
            _bans.AddRange(data.Bans);
        }
        _audit.AddRange(store.LoadAudit());
    }

    // ---- people ----

    /// <summary>Never null: a stranger reads as an empty record without dates. Asking writes nothing.</summary>
    public PlayerRecord RecordOf(string userId) =>
        _people.TryGetValue(userId, out var p) ? p : new PlayerRecord(userId, default, default, 0, "");

    private PlayerRecord Keep(string userId)
    {
        if (!_people.TryGetValue(userId, out var p)) _people[userId] = p = RecordOf(userId);
        _dirty = true;
        return p;
    }

    public DateTime UtcNow => _utcNow();

    /// <summary>account: proven by the transport, or null; then the one known before stays.</summary>
    public void Arrived(string userId, string? account = null)
    {
        var p = Keep(userId);
        if (!string.IsNullOrEmpty(account)) p.Account = account;
        p.LastUtc = _utcNow();
        if (p.FirstUtc == default) p.FirstUtc = p.LastUtc;
        _here[userId] = _here.TryGetValue(userId, out var h) ? (h.Count + 1, h.Since) : (1, _utcNow());
    }

    /// <summary>The account was proven only after the visit began.</summary>
    public void Identify(string userId, string account) => Keep(userId).Account = account;

    public void Left(string userId)
    {
        if (!_here.TryGetValue(userId, out var h)) return;
        Count(userId, h);
        if (h.Count > 1) _here[userId] = (h.Count - 1, _utcNow()); else _here.Remove(userId);
    }

    /// <summary>Adds the time since the last call to everybody who is here.</summary>
    public void CountTime()
    {
        foreach (var (id, h) in _here.ToList()) Count(id, h);
    }

    /// <summary>The session is over: nobody is here any more, whatever happens to the file.</summary>
    public void EndVisits()
    {
        CountTime();
        _here.Clear();
    }

    private void Count(string userId, (int Count, DateTime Since) h)
    {
        var now = _utcNow();
        double passed = Math.Clamp((now - h.Since).TotalSeconds, 0, LongestStretch);
        _here[userId] = (h.Count, now);
        var p = Keep(userId);
        p.Seconds += (long)Math.Round(passed);
        if (now > p.LastUtc) p.LastUtc = now;
    }

    public void SetNote(string userId, string note) => Keep(userId).Note = note;

    /// <summary>False while the person is banned: forgetting must not be a hidden way to lift a ban.</summary>
    public bool Forget(string userId)
    {
        if (BanOf(userId, null) != null) return false;
        if (_people.Remove(userId)) _dirty = true;
        return true;
    }

    // ---- warnings ----

    public Warning Warn(string userId, string reason, string by)
    {
        var warning = new Warning(_newId(), reason, by, _utcNow(), false);
        Keep(userId).Add(warning, MaxWarnings);
        return warning;
    }

    /// <summary>False when it is not this person's unseen warning.</summary>
    public bool Seen(string userId, string warningId) =>
        _people.TryGetValue(userId, out var p) && p.See(warningId) && (_dirty = true);

    /// <summary>The oldest warning this person has not confirmed.</summary>
    public Warning? Unseen(string userId) =>
        _people.TryGetValue(userId, out var p) ? p.Warnings.FirstOrDefault(w => !w.Seen) : null;

    // ---- bans ----

    /// <summary>Those in force, newest first.</summary>
    public IReadOnlyList<Ban> Bans
    {
        get
        {
            Expire();
            return Enumerable.Reverse(_bans).ToList();
        }
    }

    /// <summary>Null when that person is banned already.</summary>
    public Ban? BanUser(string userId, string name, string reason, BanSpan span, string byId, string byName, string? account)
    {
        if (BanOf(userId, account) != null) return null;
        var now = _utcNow();
        var ban = new Ban(_newId(), userId, name, reason, byId, byName, now, RoomRules.Until(span, now),
            string.IsNullOrEmpty(account) ? null : account);
        _bans.Add(ban);
        _dirty = true;
        return ban;
    }

    /// <summary>The ban that keeps this user or this proven account out, or null.</summary>
    public Ban? BanOf(string? userId, string? account)
    {
        Expire();
        return _bans.Find(b => !string.IsNullOrEmpty(userId) && b.UserId == userId
            || !string.IsNullOrEmpty(account) && b.Account == account);
    }

    public Ban? FindBan(string banId)
    {
        Expire();
        return _bans.Find(b => b.Id == banId);
    }

    public bool Lift(string banId) => _bans.RemoveAll(b => b.Id == banId) > 0 && (_dirty = true);

    private void Expire()
    {
        var now = _utcNow();
        if (_bans.RemoveAll(b => b.UntilUtc is { } until && until <= now) > 0) _dirty = true;
    }

    // ---- the log ----

    /// <summary>Newest first.</summary>
    public IReadOnlyList<AuditEntry> Audit => Enumerable.Reverse(_audit).ToList();
    public int AuditRevision { get; private set; }

    public void Record(string by, AuditKind kind, string text, string aboutId = "")
    {
        var entry = new AuditEntry(_utcNow(), by, kind, text, aboutId);
        _audit.Add(entry);
        if (_audit.Count > MaxAudit) _audit.RemoveRange(0, AuditCut);
        _unwritten.Add(entry);
        AuditRevision++;
    }

    // ---- keeping it ----

    public bool Pending => _dirty || _unwritten.Count > 0;

    public bool Due(double now) => Pending && !_store.ReadOnly && now >= _retryAt;

    /// <summary>What the admin must know, or null.</summary>
    public string? Problem =>
        _store.Loss ?? (_store.ReadOnly && Pending ? "Oda kayıtları yalnızca bu oturumda geçerli."
        : _failed ? "Oda kayıtları dosyaya yazılamadı. Yeniden denenecek." : null);

    /// <summary>Bans that stopped holding because of a damaged file, until the admin confirms having read it.</summary>
    public string? Loss => _store.Loss;
    public void ConfirmLoss() => _store.Loss = null;

    /// <summary>The users' file was damaged: everybody is somebody new, so only bans on a proven account still hold.</summary>
    public void UsersLost()
    {
        if (_store.Loss == null && Bans.Any(b => b.Account == null))
            _store.Loss = "Kişi listesi bozulmuştu. Yasaklılardan bazıları geri girebilir.";
    }

    /// <summary>True when nothing is left to save.</summary>
    public bool TrySave(double now, out Exception? failure)
    {
        failure = null;
        if (!Pending) return true;
        if (_store.ReadOnly) return false;
        _retryAt = now + RetrySeconds;
        try
        {
            if (_dirty)
            {
                _store.Save(new RoomData(_people.Values.ToList(), _bans.ToList()));
                _dirty = false;
            }
            if (_unwritten.Count > 0)
            {
                _store.AppendAudit(_unwritten.ToList());
                _unwritten.Clear();
            }
            _failed = false;
            return true;
        }
        catch (Exception e)
        {
            _failed = true;
            failure = e;
            return false;
        }
    }
}
