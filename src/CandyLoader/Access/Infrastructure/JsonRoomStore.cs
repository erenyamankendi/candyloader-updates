#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using CandyLoader.Files;
using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;

namespace CandyLoader.Access.Infrastructure;

/// <summary>
/// People and bans in one JSON file beside the users' file, which an older version of the mod would rewrite without
/// what it does not know. It can hold account numbers, so its content is never logged.
/// </summary>
public sealed class JsonRoomStore : IRoomStore
{
    // Everything is nullable: the file can be edited by hand.
    private sealed class FileDto
    {
        public List<PersonDto?>? People { get; set; }
        public List<BanDto?>? Bans { get; set; }
    }

    private sealed class PersonDto
    {
        public string? User { get; set; }
        public DateTime First { get; set; }
        public DateTime Last { get; set; }
        public long Seconds { get; set; }
        public string? Note { get; set; }
        public string? Account { get; set; }
        public List<WarningDto?>? Warnings { get; set; }
    }

    private sealed class WarningDto
    {
        public string? Id { get; set; }
        public string? Reason { get; set; }
        public string? By { get; set; }
        public DateTime At { get; set; }
        public bool Seen { get; set; }
    }

    private sealed class BanDto
    {
        public string? Id { get; set; }
        public string? User { get; set; }
        public string? Name { get; set; }
        public string? Reason { get; set; }
        public string? ById { get; set; }
        public string? By { get; set; }
        public DateTime At { get; set; }
        public DateTime? Until { get; set; }
        public string? Account { get; set; }
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private readonly AuditFile _audit;
    private readonly Action<string> _warn;
    private string? _loss;

    public JsonRoomStore(string path, string auditPath, Action<string> warn)
    {
        _path = path;
        _audit = new AuditFile(auditPath);
        _warn = warn;
    }

    public bool ReadOnly { get; private set; }

    /// <summary>In a small file of its own: the damaged one is replaced within a minute, and then nothing else would tell.</summary>
    public string? Loss
    {
        get => _loss;
        set
        {
            _loss = value;
            try
            {
                if (value == null) File.Delete(LossPath); else SafeFile.WriteAtomic(LossPath, value);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _warn("Yasak uyarısı dosyaya yazılamadı, yalnızca bu oturumda görünür.");
            }
        }
    }

    private string LossPath => _path + ".loss";

    public IReadOnlyList<AuditEntry> LoadAudit() => _audit.Load();
    public void AppendAudit(IReadOnlyList<AuditEntry> entries) => _audit.Append(entries);

    public RoomData? Load()
    {
        string? kept = SafeFile.Read(LossPath);
        if (!string.IsNullOrWhiteSpace(kept)) _loss = kept.Trim();
        string? text = SafeFile.Read(_path);
        if (text == null) return null;
        var dto = Parse(text);
        // A ban nobody can be matched with is damage too: it must not vanish quietly.
        if (dto?.People == null || dto.Bans == null || dto.Bans.Any(b => string.IsNullOrEmpty(b?.Id) || string.IsNullOrEmpty(b!.User)))
        {
            Loss = "Yasak listesi bozulmuştu, eski yasaklar geçerli değil.";
            ReadOnly = !SafeFile.SetAside(_path);
            _warn(ReadOnly
                ? "Oda dosyası (room.json) bozuk ve ayrılamadı. Bu oturumda dosyaya yazılmayacak, eski yasaklar geçerli değil."
                : "Bozuk oda dosyası room.json.bad olarak ayrıldı. Eski yasaklar geçerli değil.");
            return null;
        }
        return new RoomData(
            dto.People.Where(p => !string.IsNullOrEmpty(p?.User)).Select(p => new PlayerRecord(p!.User!, Utc(p.First), Utc(p.Last),
                Math.Max(0, p.Seconds), p.Note ?? "", (p.Warnings ?? new()).Where(w => !string.IsNullOrEmpty(w?.Id))
                    .Select(w => new Warning(w!.Id!, w.Reason ?? "", w.By ?? "", Utc(w.At), w.Seen)),
                string.IsNullOrEmpty(p.Account) ? null : p.Account)).ToList(),
            dto.Bans.Select(b => new Ban(b!.Id!, b.User!, b.Name ?? "", b.Reason ?? "", b.ById ?? "", b.By ?? "", Utc(b.At),
                b.Until is { } until ? Utc(until) : null, string.IsNullOrEmpty(b.Account) ? null : b.Account)).ToList());
    }

    private static DateTime Utc(DateTime t) =>
        t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);

    private static FileDto? Parse(string text)
    {
        try { return JsonSerializer.Deserialize<FileDto>(text); }
        catch (JsonException) { return null; }
    }

    public void Save(RoomData data) => SafeFile.WriteAtomic(_path, JsonSerializer.Serialize(new FileDto
    {
        People = data.People.Select(p => (PersonDto?)new PersonDto
        {
            User = p.UserId, First = p.FirstUtc, Last = p.LastUtc, Seconds = p.Seconds, Note = p.Note, Account = p.Account,
            Warnings = p.Warnings.Select(w => (WarningDto?)new WarningDto { Id = w.Id, Reason = w.Reason, By = w.By, At = w.AtUtc, Seen = w.Seen }).ToList(),
        }).ToList(),
        Bans = data.Bans.Select(b => (BanDto?)new BanDto
        {
            Id = b.Id, User = b.UserId, Name = b.Name, Reason = b.Reason, ById = b.ById, By = b.ByName, At = b.AtUtc,
            Until = b.UntilUtc, Account = b.Account,
        }).ToList(),
    }, Indented));
}
