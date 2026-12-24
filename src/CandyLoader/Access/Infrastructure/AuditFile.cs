#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using CandyLoader.Files;
using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;

namespace CandyLoader.Access.Infrastructure;

/// <summary>One JSON object a line. Adding never rewrites earlier lines, except when the oldest are cut away.</summary>
public sealed class AuditFile
{
    private sealed class LineDto
    {
        public DateTime At { get; set; }
        public string? By { get; set; }
        public string? Kind { get; set; }
        public string? Text { get; set; }
        public string? About { get; set; }
    }

    private readonly string _path;

    public AuditFile(string path) => _path = path;

    public IReadOnlyList<AuditEntry> Load() =>
        (SafeFile.Read(_path) ?? "").Split('\n').Select(Parse).Where(e => e != null).Select(e => e!).ToList();

    private static AuditEntry? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            var d = JsonSerializer.Deserialize<LineDto>(line);
            if (d?.Text == null) return null;
            return new AuditEntry(DateTime.SpecifyKind(d.At, DateTimeKind.Utc), d.By ?? "",
                d.Kind == nameof(AuditKind.Settings) ? AuditKind.Settings : AuditKind.People, d.Text, d.About ?? "");
        }
        catch (JsonException) { return null; }
    }

    private static string Line(AuditEntry e) => JsonSerializer.Serialize(new LineDto
        { At = e.AtUtc, By = e.By, Kind = e.Kind.ToString(), Text = e.Text, About = e.AboutId }) + "\n";

    public void Append(IReadOnlyList<AuditEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        using (var file = new FileStream(_path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
        {
            long before = file.Length;
            var text = new StringBuilder();
            if (before > 0)
            {
                file.Seek(-1, SeekOrigin.End);
                if (file.ReadByte() != '\n') text.Append('\n'); // a line cut short by a crash spoils only itself
            }
            foreach (var e in entries) text.Append(Line(e));
            try
            {
                file.Seek(0, SeekOrigin.End);
                file.Write(Encoding.UTF8.GetBytes(text.ToString()));
                file.Flush(flushToDisk: true);
            }
            catch
            {
                try { file.SetLength(before); } catch (IOException) { }
                throw;
            }
        }
        try { Cut(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the lines are kept; cut next time
    }

    private void Cut()
    {
        var lines = Load();
        if (lines.Count <= RoomService.MaxAudit) return;
        int drop = Math.Max(RoomService.AuditCut, lines.Count - RoomService.MaxAudit);
        SafeFile.WriteAtomic(_path, string.Concat(lines.Skip(drop).Select(Line)));
    }
}
