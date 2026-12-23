#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CandyUpdater.Logic;

/// <summary>Game: the game version it was built for, such as 0.4.7, without the f-number.</summary>
public sealed record ReleaseFile(string Game, string Name, long Size, string Sha256);

/// <summary>What the newest release offers. Only ever made from text that the owner's key signed.</summary>
public sealed record Release(int Format, string Version, IReadOnlyList<ReleaseFile> Files)
{
    public const string ManifestName = "candy-update.json", SignatureName = "candy-update.sig";
    public const int KnownFormat = 1, MaxManifest = 64 * 1024, MaxSignature = 1024;
    public const long MaxFile = 200L * 1024 * 1024;

    private static readonly Regex PlainName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", RegexOptions.CultureInvariant);

    public static string Sign(byte[] manifest, ECDsa key) => Convert.ToBase64String(key.SignData(manifest, HashAlgorithmName.SHA256));

    /// <summary>Null when the signature or the content is not right. A newer format is returned with no files.</summary>
    public static Release? Read(byte[] manifest, string signature, byte[] publicKey)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(publicKey, out _);
            if (!key.VerifyData(manifest, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256)) return null;

            using var doc = JsonDocument.Parse(manifest);
            int format = doc.RootElement.GetProperty("Format").GetInt32();
            if (format > KnownFormat) return new Release(format, "", Array.Empty<ReleaseFile>());
            var r = doc.RootElement.Deserialize<Release>();
            return r?.Files != null && ModVersion.Valid(r.Version) && r.Files.All(Sound) ? r : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or CryptographicException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static bool Sound(ReleaseFile? f) =>
        f is { Game.Length: > 0, Size: > 0 and <= MaxFile, Sha256.Length: 64 } && f.Name != null && PlainName.IsMatch(f.Name);

    /// <summary>0.4.7 serves 0.4.7f12, but not 0.4.70.</summary>
    public ReleaseFile? FileFor(string gameVersion) => Files.FirstOrDefault(f =>
        gameVersion.StartsWith(f.Game, StringComparison.Ordinal)
        && (gameVersion.Length == f.Game.Length || !char.IsDigit(gameVersion[f.Game.Length]) && gameVersion[f.Game.Length] != '.'));
}
