using System.Security.Cryptography;
using System.Text;
using CandyLoader.Access.Infrastructure;
using CandyLoader.Logic.Net;

namespace CandyLoader.Net;

/// <summary>One host's file and one recoverable snapshot beside it. Never touches the game's saves.</summary>
internal sealed class WorldDisk
{
    private sealed record Snapshot(int Version, string Slot, string Previous, string Content);
    private sealed record Envelope(Snapshot Data, string Digest);
    private readonly string _path;
    private string PendingPath => _path + ".pending";
    private string? _original;
    private string? _pending;

    internal WorldDisk(string path) => _path = path;

    // A missing file is distinct from a real file with no content. Hash the whole serialized
    // world, including members. Role changes need not advance any setting revision.
    private static string Fingerprint(string? text) => text == null
        ? "missing" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private string Slot => Fingerprint(Path.GetFullPath(_path).ToUpperInvariant());

    internal static string? Read(string path) => SafeFile.Read(path);

    public WorldSave Open(Action<string> warn)
    {
        _original = Read(_path);
        _pending = Read(PendingPath);
        var state = new WorldState();
        var members = new MemberRegistry();
        bool corrupt = _original != null && !WorldFile.TryDeserialize(_original, out state, out members);
        string how = _original == null ? "oluşturuldu" : "yüklendi";
        if (_pending != null)
        {
            // Do not trust timestamps. An interrupted cleanup after commit is already complete.
            if (!corrupt && TryValidate(_pending, out var snapshot) &&
                (snapshot.Content == _original || snapshot.Previous == Fingerprint(_original)))
            {
                if (snapshot.Content != _original)
                {
                    if (!WorldFile.TryDeserialize(snapshot.Content, out state, out members))
                        throw new InvalidDataException("Kurtarma verisi okunamadı.");
                    how = "bekleyen kopyadan kurtarıldı";
                }
            }
            else
            {
                // A mismatched or malformed copy is evidence, never permission to replace the main file.
                // If it cannot be set aside, throw so the host retries without seeding or overwriting anything.
                File.Move(PendingPath, PendingPath + "." + Guid.NewGuid().ToString("N") + ".conflict");
                _pending = null;
                warn("Bekleyen dünya kopyası eşleşmedi. .conflict olarak ayrıldı ve uygulanmadı.");
            }
        }
        if (corrupt)
        {
            if (!SetAside(_path))
            {
                warn("Dünya dosyası bozuk ve ayrılamadı. Bu oturumda dosyaya yazılmayacak.");
                return new WorldSave(null, state, members) { How = "bozuk, yazılmıyor" };
            }
            _original = Read(_path); // SetAside can copy instead of moving.
            warn("Bozuk dünya dosyası .bad olarak ayrıldı. Boş başlanıyor.");
            how = "yeniden oluşturuldu";
        }
        return new WorldSave(_path, state, members, this) { How = how };
    }

    private bool TryValidate(string text, out Snapshot snapshot)
    {
        snapshot = null!;
        if (!Json.TryRead<Envelope>(text, out var item) ||
            item?.Data is not { Version: 1, Content: not null, Previous: not null } data ||
            data.Slot != Slot || item.Digest != Fingerprint(Json.Write(data)) ||
            !WorldFile.TryDeserialize(data.Content, out var state, out var members) ||
            WorldFile.Serialize(state, members) != data.Content)
            return false;
        snapshot = data;
        return true;
    }

    private void CheckPending()
    {
        if (Read(PendingPath) != _pending)
            throw new IOException("Bekleyen dünya dosyası dışarıdan değişti.");
    }

    public void Stage(string content)
    {
        CheckPending();
        var data = new Snapshot(1, Slot, Fingerprint(_original), content);
        string text = Json.Write(new Envelope(data, Fingerprint(Json.Write(data))));
        if (_pending == text) return;
        WorldSave.WriteAtomic(PendingPath, text);
        _pending = text;
    }

    public void Commit(string content)
    {
        if (Read(_path) != _original)
            throw new IOException("Dünya dosyası dışarıdan değişti. Üzerine yazılmadı.");
        CheckPending();
        if (content != _original)
        {
            WorldSave.WriteAtomic(_path, content);
            _original = content;
        }
        if (_pending == null) return;
        // Clear even when the user has reverted a pending change back to the original value.
        File.Delete(PendingPath);
        _pending = null;
    }

    internal static bool SetAside(string path) => SafeFile.SetAside(path);
}
