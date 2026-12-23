using CandyLoader.Access.Infrastructure;
using CandyLoader.Logic.Net;

namespace CandyLoader.Net;

/// <summary>One host session. Always retry the newest snapshot, never a previous world's data.</summary>
internal sealed class WorldSave
{
    private const double RetrySeconds = 5;
    private readonly WorldDisk? _disk;
    internal WorldState State { get; }
    internal MemberRegistry Members { get; }
    internal string How { get; init; } = "oluşturuldu";
    private double _retryAt;

    public WorldSave(string? path, WorldState state, MemberRegistry members, WorldDisk? disk = null)
    {
        _disk = disk ?? (path == null ? null : new WorldDisk(path));
        State = state;
        Members = members;
    }

    public static WorldSave Open(string path, Action<string> warn) => new WorldDisk(path).Open(warn);

    public bool Pending { get; private set; }
    public bool RecoveryAvailable { get; private set; }
    public string? Warning => !Pending ? null : _disk == null
        ? "Dünya dosyası korunuyor. Değişiklikler yalnızca bu oturumda geçerli."
        : RecoveryAvailable
            ? "Ana dosyaya kaydedilemedi. Kurtarma kopyası var. Yeniden denenecek."
            : "Ayarlar kaydedilemedi. Kurtarma kopyası da yazılamadı. Yeniden denenecek.";

    public bool Due(double now) => Pending && _disk != null && now >= _retryAt;

    // A null path means the damaged original could not be set aside. Never replace it.
    public bool TryWrite(double now, out Exception? failure)
    {
        failure = null;
        Pending = true;
        RecoveryAvailable = false;
        if (_disk == null) return false;
        _retryAt = now + RetrySeconds;
        string? content = null;
        try
        {
            content = WorldFile.Serialize(State, Members);
            _disk.Commit(content);
            Pending = false;
            return true;
        }
        catch (Exception ex)
        {
            failure = ex;
            if (content != null)
            {
                try
                {
                    _disk.Stage(content);
                    RecoveryAvailable = true;
                }
                catch (Exception other) { failure = new AggregateException(ex, other); }
            }
            return false;
        }
    }

    internal static void WriteAtomic(string path, string text) => SafeFile.WriteAtomic(path, text);
}
