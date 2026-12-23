using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CandyUpdater;
using CandyUpdater.Logic;

// key <file>                                  makes the signing key if there is none; prints only the public half
// pack <key file> <new folder> <0.4.7=dll>... signs a release and checks it as a player's updater would
if (args is ["key", var keyPath])
{
    if (!File.Exists(keyPath))
    {
        using var made = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var file = new StreamWriter(new FileStream(keyPath, FileMode.CreateNew, FileAccess.Write));
        file.Write(made.ExportPkcs8PrivateKeyPem());
    }
    using var key = Load(keyPath);
    Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    return 0;
}
if (args.Length < 4 || args[0] != "pack") return Fail("key <dosya> | pack <anahtar> <yeni klasör> <oyun sürümü>=<dll> ...");

string folder = args[2];
if (Directory.Exists(folder)) return Fail("Klasör zaten var: " + folder);
var files = new List<ReleaseFile>();
string? version = null;
Directory.CreateDirectory(folder);
foreach (var pair in args[3..])
{
    var (game, dll) = (pair[..pair.IndexOf('=')], pair[(pair.IndexOf('=') + 1)..]);
    string found = (FileVersionInfo.GetVersionInfo(dll).ProductVersion ?? "").Split('+')[0];
    if (!ModVersion.Valid(found) || version != null && version != found) return Fail($"Sürüm okunamadı ya da farklı: {game} = '{found}'");
    version = found;
    var bytes = File.ReadAllBytes(dll);
    string name = $"CandyLoader-{game}.dll";
    File.WriteAllBytes(Path.Combine(folder, name), bytes);
    files.Add(new ReleaseFile(game, name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes))));
}
var manifest = JsonSerializer.SerializeToUtf8Bytes(new Release(Release.KnownFormat, version!, files), new JsonSerializerOptions { WriteIndented = true });
string signature;
using (var key = Load(args[1])) signature = Release.Sign(manifest, key);
if (Release.Read(manifest, signature, Convert.FromBase64String(Channel.PublicKey)) is not { } back || back.Version != version || back.Files.Count != files.Count)
    return Fail("Bu anahtar, güncelleyicinin içindeki anahtarla eşleşmiyor.");
File.WriteAllBytes(Path.Combine(folder, Release.ManifestName), manifest);
File.WriteAllText(Path.Combine(folder, Release.SignatureName), signature);
Console.WriteLine($"{version}: {string.Join(", ", files.Select(f => f.Game))}");
return 0;

static ECDsa Load(string path)
{
    var key = ECDsa.Create();
    key.ImportFromPem(File.ReadAllText(path));
    return key;
}

static int Fail(string text)
{
    Console.Error.WriteLine(text);
    return 1;
}
