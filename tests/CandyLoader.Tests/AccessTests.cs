using System.Text.RegularExpressions;
using CandyLoader.Access.Application;
using CandyLoader.Access.Domain;
using CandyLoader.Access.Infrastructure;
using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

/// <summary>A user store in memory, for tests that are not about files.</summary>
internal sealed class MemoryStore : IUserStore
{
    public AccessData? Data;
    public bool Broken;
    public bool ReadOnly { get; set; }
    public bool Lost => false;
    public AccessData? Load() => Data;
    public void Save(AccessData data)
    {
        if (Broken) throw new IOException("locked");
        Data = data;
    }
}

public sealed class AccessTests : IDisposable
{
    // An imaginary other game: the core must work without a word about Schedule I.
    private static readonly AccessCatalog Catalog = new(
        new RoleDefinition("boss", "Boss"),
        new[] { new RoleDefinition("crew", "Crew", "fly"), new RoleDefinition("visitor", "Visitor") },
        "visitor",
        new[] { new Feature("fly", "Fly planes"), new Feature("build", "Build") });

    private readonly string _dir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "CandyAccessTests-" + Guid.NewGuid().ToString("N"))).FullName;
    private string FilePath => Path.Combine(_dir, "users.json");
    private readonly List<string> _warnings = new();
    private int _keys;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private AccessService Service(IUserStore store) => new(Catalog, store, () => "secret-" + ++_keys);
    private AccessService Open() => Service(new JsonUserStore(FilePath, _warnings.Add));

    [Fact]
    public void New_user_gets_the_default_role_and_only_its_features()
    {
        var access = Service(new MemoryStore());
        var user = access.SignIn(null, "konuk");
        Assert.Equal("visitor", access.RoleOf(user).Id);
        Assert.False(access.Allows(user.Key, "fly"));
        Assert.True(access.AssignRole(user.Id, "crew"));
        Assert.True(access.Allows(user.Key, "fly"));
        Assert.False(access.Allows(user.Key, "build"));
        Assert.Equal(new[] { "fly" }, access.FeaturesOf("crew"));
    }

    [Fact]
    public void Nobody_unknown_gets_anything()
    {
        var access = Service(new MemoryStore());
        access.SetFeature("visitor", "fly", true);
        Assert.False(access.Allows(null, "fly"));
        Assert.False(access.Allows("", "fly"));
        Assert.False(access.Allows("guessed", "fly"));
        var user = access.SignIn("guessed", "Eve");
        Assert.NotEqual("guessed", user.Key);
        Assert.True(access.Allows(user.Key, "fly"));
        Assert.False(access.Allows(user.Key, ""));
        Assert.False(access.Allows(user.Key, null));
        Assert.False(access.Allows(user.Key, "launch"));
    }

    [Fact]
    public void Same_name_is_not_the_same_user()
    {
        var access = Service(new MemoryStore());
        var real = access.SignIn(null, "konuk");
        access.AssignRole(real.Id, "crew");
        var other = access.SignIn(null, "konuk");
        Assert.NotEqual(real.Id, other.Id);
        Assert.False(access.Allows(other.Key, "fly"));
        Assert.Same(real, access.SignIn(real.Key, "yeni ad"));
        Assert.Equal("yeni ad", real.Name);
    }

    [Fact]
    public void Admin_has_every_feature_and_cannot_be_given_or_cut()
    {
        var access = Service(new MemoryStore());
        var user = access.SignIn(null, "konuk");
        Assert.False(access.AssignRole(user.Id, "boss"));
        Assert.False(access.AssignRole(user.Id, "nobody"));
        Assert.False(access.AssignRole("nobody", "crew"));
        Assert.False(access.SetFeature("boss", "fly", false));
        Assert.Equal(new[] { "fly", "build" }, access.FeaturesOf("boss"));
        Assert.DoesNotContain(Catalog.GuestRoles, r => r.Id == "boss");
        Assert.Equal("visitor", access.RoleOf(user).Id);
    }

    [Fact]
    public void Role_button_walks_the_guest_roles_and_never_reaches_admin()
    {
        Assert.Equal("visitor", Catalog.NextGuestRole("crew").Id);
        Assert.Equal("crew", Catalog.NextGuestRole("visitor").Id);
        Assert.Equal("crew", Catalog.NextGuestRole("unknown").Id);
        Assert.Equal("Boss", Catalog.RoleName("boss"));
        Assert.Equal("Visitor", Catalog.RoleName("unknown"));
    }

    [Fact]
    public void Id_on_screen_never_reveals_the_key()
    {
        var user = Service(new MemoryStore()).SignIn(null, "konuk");
        Assert.DoesNotContain(user.Key, user.Id);
        Assert.DoesNotContain(user.Key, user.ToString());
    }

    [Fact]
    public void Roles_permissions_and_realm_survive_a_restart()
    {
        var first = Open();
        var user = first.SignIn(null, "erkuş");
        first.AssignRole(user.Id, "crew");
        first.SetFeature("crew", "build", true);
        first.SetFeature("crew", "fly", false);
        Assert.True(first.TrySave(0, out _));
        Assert.Empty(Directory.EnumerateFiles(_dir, "*.tmp"));

        var second = Open();
        Assert.False(second.Pending);
        Assert.Equal(first.RealmId, second.RealmId);
        var back = second.SignIn(user.Key, "erkuş");
        Assert.False(second.Pending);
        Assert.Equal("crew", second.RoleOf(back).Id);
        Assert.True(second.Allows(user.Key, "build"));
        Assert.False(second.Allows(user.Key, "fly"));
        Assert.Empty(_warnings);
    }

    [Fact]
    public void Forgotten_user_comes_back_as_a_stranger()
    {
        var access = Open();
        var user = access.SignIn(null, "konuk");
        access.AssignRole(user.Id, "crew");
        Assert.True(access.Forget(user.Id));
        Assert.False(access.Forget(user.Id));
        var again = access.SignIn(user.Key, "konuk");
        Assert.NotEqual(user.Key, again.Key);
        Assert.Equal("visitor", access.RoleOf(again).Id);
    }

    [Theory]
    [InlineData("boss")] [InlineData("king")] [InlineData("")]
    public void Role_written_by_hand_gives_nothing_extra(string role)
    {
        File.WriteAllText(FilePath, "{\"RealmId\":\"r\",\"Users\":[null,{\"Key\":\"\"},{\"Key\":\"k\",\"Name\":null,\"Role\":\"" + role + "\"}],"
            + "\"Grants\":[null,{\"Role\":\"boss\",\"Feature\":\"fly\",\"Allowed\":false},{\"Role\":\"king\",\"Feature\":\"fly\",\"Allowed\":true}]}");
        var access = Open();
        Assert.Equal("r", access.RealmId);
        Assert.Equal("visitor", access.RoleOf(Assert.Single(access.Users)).Id);
        Assert.False(access.Allows("k", "fly"));
        Assert.True(access.RoleAllows("boss", "fly"));
        Assert.False(access.RoleAllows("king", "fly"));
    }

    [Fact]
    public void Feature_added_by_an_update_starts_from_its_default()
    {
        var store = new MemoryStore();
        var old = Service(store);
        old.SetFeature("crew", "fly", false);
        old.TrySave(0, out _);
        var updated = new AccessCatalog(Catalog.Admin,
            new[] { new RoleDefinition("crew", "Crew", "fly", "race"), new RoleDefinition("visitor", "Visitor") },
            "visitor", Catalog.Features.Append(new Feature("race", "Race")));
        var access = new AccessService(updated, store, () => "x");
        Assert.False(access.RoleAllows("crew", "fly"));
        Assert.True(access.RoleAllows("crew", "race"));
    }

    [Theory]
    [InlineData("{broken")] [InlineData("")] [InlineData("null")] [InlineData("{}")] [InlineData("[]")]
    public void Damaged_file_is_kept_aside_and_everybody_starts_from_the_default(string content)
    {
        File.WriteAllText(FilePath, content);
        var access = Open();
        Assert.Empty(access.Users);
        Assert.Equal(content, File.ReadAllText(FilePath + ".bad"));
        Assert.Single(_warnings);
        Assert.True(access.TrySave(0, out _));
        Assert.Equal(access.RealmId, Open().RealmId);
    }

    [Fact]
    public void Locked_file_stops_the_start_instead_of_forgetting_everybody()
    {
        if (!OperatingSystem.IsWindows()) return;
        Open().TrySave(0, out _);
        string before = File.ReadAllText(FilePath);
        using (File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.ThrowsAny<IOException>(() => Open());
        Assert.Equal(before, File.ReadAllText(FilePath));
    }

    [Fact]
    public void Failed_save_stays_pending_warns_and_is_retried()
    {
        var store = new MemoryStore { Broken = true };
        var access = Service(store);
        Assert.False(access.TrySave(1, out var failure));
        Assert.IsType<IOException>(failure);
        Assert.NotNull(access.Warning);
        Assert.False(access.Due(5.9));
        Assert.True(access.Due(6));
        store.Broken = false;
        Assert.True(access.TrySave(6, out _));
        Assert.Null(access.Warning);
        Assert.False(access.Due(100));

        var guarded = Service(new MemoryStore { ReadOnly = true });
        Assert.False(guarded.TrySave(0, out var none));
        Assert.Null(none);
        Assert.False(guarded.Due(100));
        Assert.Contains("yalnızca bu oturumda", guarded.Warning);
    }

    [Fact]
    public void Second_damaged_file_does_not_replace_the_first_backup()
    {
        File.WriteAllText(FilePath, "{real roles");
        Open();
        File.WriteAllText(FilePath, "{typo");
        Open();
        Assert.Equal(new[] { "{real roles", "{typo" },
            Directory.EnumerateFiles(_dir, "*.bad").Select(File.ReadAllText).OrderBy(t => t));
    }

    [Fact]
    public void Long_names_are_cut()
    {
        var access = Service(new MemoryStore());
        var user = access.SignIn(null, new string('x', 5000));
        Assert.Equal(64, user.Name.Length);
        Assert.False(access.Rename(user.Key, new string('x', 6000)));
    }

    [Fact]
    public void Catalog_refuses_mistakes()
    {
        var admin = new RoleDefinition("a", "A");
        var guest = new RoleDefinition("g", "G");
        var none = Array.Empty<Feature>();
        Assert.Throws<ArgumentException>(() => new AccessCatalog(admin, new[] { guest }, "a", none));
        Assert.Throws<ArgumentException>(() => new AccessCatalog(admin, new[] { admin, guest }, "g", none));
        Assert.Throws<ArgumentException>(() => new AccessCatalog(admin, new[] { new RoleDefinition("g", "G", "typo") }, "g", none));
        Assert.Throws<ArgumentException>(() => new AccessCatalog(admin, new[] { guest }, "g", new[] { new Feature("f", "1"), new Feature("f", "2") }));
    }

    [Fact]
    public void Schedule_table_matches_the_agreed_one()
    {
        var access = new AccessService(ScheduleAccess.Catalog, new MemoryStore(), () => "k");
        Assert.Equal("Oyuncu", ScheduleAccess.Catalog.DefaultRole.Name);
        Assert.Equal(new[] { "plinko.play", "guide.view" }, access.FeaturesOf(ScheduleAccess.PlayerRole));
        Assert.Equal(new[] { "plinko.play", "slot.bets.edit", "room.warn", "room.kick", "guide.view", "guide.goal.edit" }, access.FeaturesOf(ScheduleAccess.ManagerRole));
        Assert.Equal(new[] { "plinko.play", "plinko.limits.edit", "plinko.odds.edit", "plinko.kiosk.edit", "slot.bets.edit",
            "room.warn", "room.kick", "room.ban", "room.announce", "guide.view", "guide.goal.edit" },
            access.FeaturesOf(ScheduleAccess.AdminRole));
    }

    /// <summary>Whoever may set the shared goal sees the guide too, whichever switch was touched and whatever a file says.</summary>
    [Theory]
    [InlineData(ScheduleAccess.PlayerRole)] [InlineData(ScheduleAccess.ManagerRole)]
    public void A_feature_and_the_one_it_needs_move_together(string role)
    {
        var table = new RoleFeatureTable(ScheduleAccess.Catalog);
        bool See() => table.Allows(role, "guide.view");
        bool Share() => table.Allows(role, "guide.goal.edit");
        table.Set(role, "guide.view", false);
        Assert.Equal((false, false), (See(), Share()));
        Assert.True(table.Set(role, "guide.goal.edit", true));
        Assert.Equal((true, true), (See(), Share()));
        Assert.True(table.Set(role, "guide.view", false));
        Assert.True(table.Set(role, "guide.view", true));
        Assert.Equal((true, false), (See(), Share()));
        table.Set(role, "guide.goal.edit", true);
        Assert.True(table.Set(role, "guide.goal.edit", false));
        Assert.Equal((true, false), (See(), Share()));
        table.Restore(role, "guide.goal.edit", true); table.Restore(role, "guide.view", false);
        Assert.Equal((false, false), (See(), Share()));
        Assert.True(table.Allows(role, "plinko.play"));
    }

    /// <summary>Clean architecture: each layer names only itself, the layers inside it and the shared file helper.</summary>
    [Theory]
    [InlineData("Access", "Domain", "Domain")]
    [InlineData("Access", "Application", "Domain|Application")]
    [InlineData("Access", "Infrastructure", "Domain|Application|Infrastructure")]
    [InlineData("Guide", "Domain", "Domain")]
    [InlineData("Guide", "Application", "Domain|Application")]
    [InlineData("Guide", "Infrastructure", "Domain|Application|Infrastructure")]
    public void Layers_only_look_inwards(string part, string layer, string allowed)
    {
        string root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "CandyLoader", "Access"))) root = Path.GetDirectoryName(root)!;
        var files = Directory.GetFiles(Path.Combine(root, "src", "CandyLoader", part, layer), "*.cs");
        Assert.NotEmpty(files);
        string shared = layer == "Infrastructure" ? "|CandyLoader\\.Files" : "";
        foreach (string file in files)
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\b(CandyLoader|MelonLoader|UnityEngine|Il2Cpp)\w*(\.\w+)*"))
                Assert.Matches("^(CandyLoader\\." + part + "\\.(" + allowed + ")" + shared + ")$", m.Value);
    }
}
