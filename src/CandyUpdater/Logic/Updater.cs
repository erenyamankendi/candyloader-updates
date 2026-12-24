#nullable enable
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CandyUpdater.Logic;

/// <summary>Where releases come from. Both throw when it does not work.</summary>
public interface IFeed
{
    /// <summary>Throws when there is more than most bytes.</summary>
    byte[] Get(string name, int most);
    /// <summary>progress: bytes so far. Stops with an exception when there is more than size.</summary>
    void Download(string name, Stream to, long size, Action<long> progress);
}

public enum Outcome { Current, Updated, NotForThisGame, TooOld, Refused, Failed }

/// <summary>
/// Puts a newer, signed version of the mod in place before the game loads it. Whatever goes wrong, the mod that was
/// there stays or comes back, and the game starts.
/// </summary>
public sealed class Updater
{
    private readonly IFeed _feed;
    private readonly byte[] _publicKey;
    private readonly string _mod, _work;
    private readonly Action<string> _say;

    public Updater(IFeed feed, byte[] publicKey, string modPath, string workFolder, Action<string> say)
    {
        _feed = feed;
        _publicKey = publicKey;
        _mod = modPath;
        _work = workFolder;
        _say = say;
    }

    /// <summary>Called between placing the new file and checking it.</summary>
    public Action? Placed { get; init; }

    /// <summary>installed: the version there now, or null.</summary>
    public Outcome Run(string gameVersion, string? installed)
    {
        try
        {
            var manifest = _feed.Get(Release.ManifestName, Release.MaxManifest);
            var signature = Encoding.ASCII.GetString(_feed.Get(Release.SignatureName, Release.MaxSignature));
            var release = Release.Read(manifest, signature, _publicKey);
            if (release == null) return Say(Outcome.Refused, "Güncelleme bilgisi doğrulanamadı, kullanılmadı. Eldeki sürümle devam.");
            if (release.Format > Release.KnownFormat)
                return Say(Outcome.TooOld, "Bu güncelleyici eski kaldı. Arkadaşından yeni kurulum paketini iste.");

            bool missing = !File.Exists(_mod);
            if (!missing && ModVersion.Compare(release.Version, installed) <= 0) return Say(Outcome.Current, "CandyLoader güncel.");
            var file = release.FileFor(gameVersion);
            if (file == null) return Say(Outcome.NotForThisGame, $"CandyLoader {release.Version} bu oyun sürümü ({gameVersion}) için yok.");

            _say($"CandyLoader güncelleniyor: {release.Version} ({file.Size / 1048576.0:0} MB). Bekle...");
            Install(file, missing);
            return Say(Outcome.Updated, $"CandyLoader {release.Version} kuruldu.");
        }
        catch (Exception e)
        {
            // The type only: a message can hold paths and addresses.
            return Say(Outcome.Failed, $"Güncelleme şu an yapılamadı ({e.GetType().Name}). Eldeki sürümle devam.");
        }
    }

    private Outcome Say(Outcome outcome, string text)
    {
        _say(text);
        return outcome;
    }

    private void Install(ReleaseFile file, bool missing)
    {
        Directory.CreateDirectory(_work);
        string incoming = Path.Combine(_work, "inen.tmp"), kept = Path.Combine(_work, "CandyLoader.onceki.dll");
        try
        {
            using (var to = new FileStream(incoming, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                int told = 0;
                _feed.Download(file.Name, to, file.Size, done =>
                {
                    int quarter = (int)(done * 4 / file.Size);
                    if (quarter > told && quarter < 4) _say($"  %{quarter * 25}");
                    told = Math.Max(told, quarter);
                });
                to.Flush(flushToDisk: true);
            }
            if (!Matches(incoming, file)) throw new InvalidDataException();

            if (missing)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_mod)!);
                File.Move(incoming, _mod);
            }
            else File.Replace(incoming, _mod, kept);

            try
            {
                Placed?.Invoke();
                if (!Matches(_mod, file)) throw new InvalidDataException();
            }
            catch
            {
                if (missing) File.Delete(_mod); else File.Copy(kept, _mod, overwrite: true);
                throw;
            }
        }
        finally
        {
            try { File.Delete(incoming); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool Matches(string path, ReleaseFile file)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length != file.Size) return false;
        using var sha = SHA256.Create();
        return string.Equals(Convert.ToHexString(sha.ComputeHash(stream)), file.Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
