#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CandyLoader.Files;
using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;

namespace CandyLoader.Guide.Infrastructure;

/// <summary>guide.json: the goals of every world on this computer. Nothing goes into the game's own save.</summary>
public sealed class JsonGoalStore : IGoalStore
{
    // Everything is nullable: the file can be edited by hand.
    private sealed class FileDto { public Dictionary<string, WorldDto?>? Worlds { get; set; } }
    private sealed class WorldDto
    {
        public GoalDto? Own { get; set; }
        public GoalDto? Shared { get; set; }
    }
    private sealed class GoalDto
    {
        public string? Item { get; set; }
        public int Count { get; set; }
        public string? Quest { get; set; }
        public string? By { get; set; }
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Action<string> _warn;
    private Dictionary<string, WorldDto?>? _worlds;
    private bool _locked, _warned;

    public JsonGoalStore(string path, Action<string> warn)
    {
        _path = path;
        _warn = warn;
    }

    public Goal? Load(string world, GoalKind kind)
    {
        if (!Worlds().TryGetValue(world, out var w) || w == null) return null;
        var g = kind == GoalKind.Own ? w.Own : w.Shared;
        return string.IsNullOrWhiteSpace(g?.Item) || !Goal.Fits(g!.Count) ? null : new Goal(g.Item!, g.Count, g.Quest ?? "", g.By ?? "");
    }

    public void Save(string world, GoalKind kind, Goal? goal)
    {
        var worlds = Worlds();
        var w = worlds.TryGetValue(world, out var known) && known != null ? known : new WorldDto();
        var g = goal == null ? null : new GoalDto { Item = goal.Item, Count = goal.Count, Quest = goal.Quest, By = goal.By };
        if (kind == GoalKind.Own) w.Own = g; else w.Shared = g;
        if (w.Own == null && w.Shared == null) worlds.Remove(world); else worlds[world] = w;
        if (_locked) return;
        try { SafeFile.WriteAtomic(_path, JsonSerializer.Serialize(new FileDto { Worlds = worlds }, Indented)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_warned) _warn("Rehber hedefi dosyaya yazılamadı. Hedef yalnızca bu oturumda geçerli.");
            _warned = true;
        }
    }

    private Dictionary<string, WorldDto?> Worlds()
    {
        if (_worlds != null) return _worlds;
        string? text;
        try { text = SafeFile.Read(_path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It may be a good file that something else holds open: never write over it.
            _locked = true;
            _warn("Rehber dosyası okunamadı. Hedef yalnızca bu oturumda geçerli.");
            return _worlds = new();
        }
        if (text == null) return _worlds = new();
        try
        {
            if (JsonSerializer.Deserialize<FileDto>(text) is { } file) return _worlds = file.Worlds ?? new();
        }
        catch (JsonException) { }
        _locked = !SafeFile.SetAside(_path);
        _warn(_locked ? "Rehber dosyası bozuk ve ayrılamadı. Hedef yalnızca bu oturumda geçerli."
            : "Bozuk rehber dosyası .bad olarak ayrıldı. Hedefler boş başlıyor.");
        return _worlds = new();
    }
}
