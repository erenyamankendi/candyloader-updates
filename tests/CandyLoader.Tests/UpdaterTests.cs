using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CandyUpdater.Logic;
using Xunit;

namespace CandyLoader.Tests;

public sealed class UpdaterTests : IDisposable
{
    private sealed class Feed : IFeed
    {
        public readonly Dictionary<string, byte[]> Files = new();
        public readonly List<string> Asked = new();
        public byte[] Get(string name, int most)
        {
            Asked.Add(name);
            return Files.TryGetValue(name, out var b) ? b : throw new IOException("404");
        }
        public void Download(string name, Stream to, long size, Action<long> progress)
        {
            var b = Get(name, int.MaxValue);
            to.Write(b);
            progress(b.Length);
        }
    }

    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CandyUpd-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Feed _feed = new();
    private readonly List<string> _said = new();
    private string Mod => Path.Combine(_dir, "Mods", "CandyLoader.dll");
    private string Work => Path.Combine(_dir, "Work");
    private string Kept => Path.Combine(Work, "CandyLoader.onceki.dll");
    private static readonly byte[] Old = Encoding.UTF8.GetBytes("old mod"), New = Encoding.UTF8.GetBytes("the new mod");

    public UpdaterTests()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Mod)!);
        File.WriteAllBytes(Mod, Old);
    }

    public void Dispose() { _key.Dispose(); Directory.Delete(_dir, recursive: true); }

    private void Publish(string version, byte[]? content = null, string game = "0.4.7", int format = 1, string name = "CandyLoader-0.4.7.dll",
        long? size = null, ECDsa? key = null)
    {
        content ??= New;
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Format = format, Version = version,
            Files = new[] { new { Game = game, Name = name, Size = size ?? content.Length, Sha256 = Convert.ToHexString(SHA256.HashData(content)) } },
        });
        _feed.Files[Release.ManifestName] = json;
        _feed.Files[Release.SignatureName] = Encoding.ASCII.GetBytes(Release.Sign(json, key ?? _key));
        _feed.Files[name] = content;
    }

    private Outcome Run(string? installed = "0.1.1-fixlab.14", string game = "0.4.7f12", Action? placed = null) =>
        new Updater(_feed, _key.ExportSubjectPublicKeyInfo(), Mod, Work, _said.Add) { Placed = placed }.Run(game, installed);

    private void Untouched()
    {
        Assert.Equal(Old, File.ReadAllBytes(Mod));
        Assert.False(File.Exists(Kept));
        Assert.True(!Directory.Exists(Work) || Directory.GetFiles(Work).Length == 0);
    }

    [Theory]
    [InlineData("0.1.1-fixlab.9", "0.1.1-fixlab.10", -1)]
    [InlineData("0.1.1-fixlab.14", "0.1.1-fixlab.14", 0)]
    [InlineData("0.1.1-fixlab.14+abc", "0.1.1-fixlab.14", 0)]
    [InlineData("0.1.1", "0.1.1-fixlab.14", 1)]
    [InlineData("0.1.10", "0.1.9", 1)]
    [InlineData("0.2.0-fixlab.1", "0.1.1", 1)]
    [InlineData("", "0.0.1", -1)]
    [InlineData("garbage", "0.0.1", -1)]
    public void Versions_are_compared_by_number(string a, string b, int expected)
    {
        Assert.Equal(expected, ModVersion.Compare(a, b));
        Assert.Equal(-expected, ModVersion.Compare(b, a));
    }

    [Fact]
    public void A_newer_version_replaces_the_mod_and_keeps_the_old_one()
    {
        Publish("0.1.1-fixlab.15");
        Assert.Equal(Outcome.Updated, Run());
        Assert.Equal(New, File.ReadAllBytes(Mod));
        Assert.Equal(Old, File.ReadAllBytes(Kept));
        Assert.Single(Directory.GetFiles(Work));
        Publish("0.1.1-fixlab.16", Encoding.UTF8.GetBytes("third"));
        Assert.Equal(Outcome.Updated, Run("0.1.1-fixlab.15"));
        Assert.Equal(New, File.ReadAllBytes(Kept));
    }

    [Theory]
    [InlineData("0.1.1-fixlab.14")]
    [InlineData("0.1.1-fixlab.13")]
    public void Nothing_older_or_equal_is_installed(string offered)
    {
        Publish(offered);
        Assert.Equal(Outcome.Current, Run());
        Untouched();
        Assert.DoesNotContain("CandyLoader-0.4.7.dll", _feed.Asked);
    }

    [Fact]
    public void A_missing_mod_is_installed()
    {
        File.Delete(Mod);
        Publish("0.1.1-fixlab.14");
        Assert.Equal(Outcome.Updated, Run(installed: null));
        Assert.Equal(New, File.ReadAllBytes(Mod));
    }

    [Fact]
    public void A_wrong_signature_installs_nothing()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Publish("9.0.0", key: other);
        Assert.Equal(Outcome.Refused, Run());
        Publish("9.0.0");
        _feed.Files[Release.ManifestName][^3] ^= 1;
        Assert.Equal(Outcome.Refused, Run());
        Publish("9.0.0");
        _feed.Files[Release.SignatureName] = Encoding.ASCII.GetBytes("not base64 !");
        Assert.Equal(Outcome.Refused, Run());
        Untouched();
    }

    [Fact]
    public void A_file_that_does_not_match_installs_nothing()
    {
        Publish("9.0.0");
        _feed.Files["CandyLoader-0.4.7.dll"] = Encoding.UTF8.GetBytes("the nEw mod");
        Assert.Equal(Outcome.Failed, Run());
        Untouched();
        Publish("9.0.0", size: 5);
        Assert.Equal(Outcome.Failed, Run());
        Untouched();
        Publish("9.0.0");
        _feed.Files.Remove("CandyLoader-0.4.7.dll");
        Assert.Equal(Outcome.Failed, Run());
        Untouched();
    }

    [Fact]
    public void Without_a_connection_the_game_goes_on()
    {
        Assert.Equal(Outcome.Failed, Run());
        Untouched();
        Assert.Single(_said);
    }

    [Theory]
    [InlineData("0.4.7f12", true)] [InlineData("0.4.7", true)] [InlineData("0.4.70f1", false)] [InlineData("0.4.8f8", false)] [InlineData("", false)]
    public void Only_a_file_for_this_game_version_is_taken(string game, bool taken)
    {
        Publish("9.0.0");
        Assert.Equal(taken ? Outcome.Updated : Outcome.NotForThisGame, Run(game: game));
        if (!taken) Untouched();
    }

    [Theory]
    [InlineData("..\\evil.dll")] [InlineData("a/b.dll")] [InlineData("C:x.dll")] [InlineData("")] [InlineData("..")]
    public void A_name_that_is_a_path_is_refused(string name)
    {
        Publish("9.0.0", name: name);
        Assert.Equal(Outcome.Refused, Run());
        Untouched();
    }

    [Fact]
    public void A_newer_format_asks_for_the_new_package()
    {
        Publish("9.0.0", format: 2);
        Assert.Equal(Outcome.TooOld, Run());
        Untouched();
        Assert.Contains(_said, s => s.Contains("paket"));
    }

    [Fact]
    public void When_the_new_file_disappears_the_old_one_comes_back()
    {
        Publish("9.0.0");
        Assert.Equal(Outcome.Failed, Run(placed: () => File.Delete(Mod)));
        Assert.Equal(Old, File.ReadAllBytes(Mod));
        Assert.Equal(Outcome.Failed, Run(placed: () => File.WriteAllText(Mod, "changed")));
        Assert.Equal(Old, File.ReadAllBytes(Mod));
    }

    [Fact]
    public void A_locked_mod_is_left_alone()
    {
        Publish("9.0.0");
        using (File.Open(Mod, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.Equal(Outcome.Failed, Run());
        Untouched();
    }

    [Fact]
    public void A_bad_file_is_not_left_where_there_was_none()
    {
        File.Delete(Mod);
        Publish("9.0.0");
        Assert.Equal(Outcome.Failed, Run(installed: null, placed: () => File.WriteAllText(Mod, "changed")));
        Assert.False(File.Exists(Mod));
    }
}
