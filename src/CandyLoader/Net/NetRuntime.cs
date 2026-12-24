using System.Diagnostics;
using System.Globalization;
using System.Text;
using CandyLoader.Access.Application;
using CandyLoader.Access.Infrastructure;
using CandyLoader.Guide.Application;
using CandyLoader.Guide.Domain;
using CandyLoader.Guide.Game;
using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Modules;
using Il2CppFishNet;
using Il2CppFishNet.Managing.Logging;
using Il2CppFishNet.Managing.Server;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using MelonLoader.Utils;

namespace CandyLoader.Net;

internal enum HostSetOutcome { NoSession, Applied, Unchanged, Refused, SessionOnly }

/// <summary>
/// Runs CandyNet in the game. It polls FishNet for guest connections and player spawns, feeds the pure
/// HostSession / ClientSession, and carries out the commands they return. Main thread only. Every game call is
/// guarded, and each kind of error is logged once. Member keys and invite passwords are never logged.
/// </summary>
internal static class NetRuntime
{
    private const double HostRetry = 5; // after a world file that could not be read
    private const double NameWait = 2;  // a guest's player name can arrive just after its spawn
    private const int MaxChunks = 64;  // the receiver's ChunkAssembler drops longer messages
    private const int MaxRecent = 10;
    private const int MaxLine = 200;
    private const int MaxInbox = 4096;
    private const string HostSender = "host";
    private const string DroppedText = "Sunucuyla bağlantı kesildi.";

    private readonly record struct Inbound(bool ToServer, int From, string Chunk);

    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<string> Recent = new();
    private static readonly HashSet<string> LoggedErrors = new();
    private static readonly HashSet<MsgType> OversizeWarned = new();
    private static readonly Queue<Inbound> Inbox = new();
    private static ChunkAssembler _assembler = new();
    private static readonly SessionFrame Frames = new();
    private static string? _platform;
    private static bool _longChunkLogged;
    private static bool _channelChecked; // GameChannel.Enabled is decided on the first frame (EnableChannel)

    // Host
    private static ServerFacts? _facts;
    private static WorldSave? _worldSave;
    private static AccessService? _access;
    public static string? AccessWarning => _access?.Warning;
    private static string? _startProblem; // why this save has no session yet
    private static RoomService? _room;
    private static bool _usersLost; // until the room book has taken note of it
    private static string? _banTrouble; // already told in the game
    private static double _nextTrouble;
    /// <summary>Host only: notes, times, bans and the log of what was done. Null without a session.</summary>
    public static RoomService? RoomBook => Host == null ? null : _room;
    public static string? SaveWarning => _startProblem ?? _room?.Problem ?? _worldSave?.Warning ?? AccessWarning;
    private static string? _worldFolder;
    private static double _nextHostTry;
    // Remote client id -> its NetworkConnection's native object: the same id on another object is another connection.
    private static readonly Dictionary<int, IntPtr> GuestIds = new();
    private static readonly HashSet<int> Spawned = new();
    private static readonly Dictionary<int, IntPtr> Remote = new();
    private static readonly List<int> Gone = new();
    private static readonly Dictionary<int, double> NamelessSince = new();

    // Guest
    private static HelloBody? _hello;
    private static bool _localSpawned;
    private static bool _leaveAsked; // this player chose to leave the host's world (LeaveGuard)

    public static HostSession? Host { get; private set; }
    public static ClientSession? Client { get; private set; }

    /// <summary>Guest: what the host told about the room. A new one with every session.</summary>
    public static RoomView GuestRoom { get; private set; } = new();

    /// <summary>
    /// Set by IpGate.JoinFromClipboard; the next ClientSession takes it and it is cleared. IpGate also clears it when
    /// that connection fails or ends, so it never reaches another host.
    /// </summary>
    public static string? PendingInvitePassword { get; set; }

    /// <summary>Host: every state change, and the world's values when the session starts. Guest: applied state.</summary>
    public static event Action<StateEntry>? StateApplied;

    /// <summary>The host has no CandyLoader, or the session ended: modded features go back to the game's own.</summary>
    public static event Action? Vanilla;

    /// <summary>Guest: an event from the host. Host: an event for the host's own player.</summary>
    public static event Action<EventBody>? EventArrived;

    /// <summary>Guest: a request or action ended (answered, timed out, or not sent because not joined).</summary>
    public static event Action<RequestFinished>? RequestDone;

    /// <summary>The last 10 CandyNet lines, oldest first.</summary>
    public static IReadOnlyList<string> RecentEvents => _recentCopy ??= Recent.ToArray();
    private static string[]? _recentCopy;

    /// <summary>Grows whenever a session, its players, roles, settings or events may have changed; screens redraw on it.</summary>
    public static int Revision { get; private set; }

    /// <summary>This player's own name, or "Sen" while there is no player.</summary>
    public static string LocalName
    {
        get
        {
            try
            {
                var local = Player.Local;
                string name = local == null ? "" : Clean(local.PlayerName);
                return name.Length > 0 ? name : "Sen";
            }
            catch (Exception e) { ErrorOnce("oyuncu adı", e); return "Sen"; }
        }
    }

    /// <summary>Host only: the display name behind an action's MemberKey ("" is the host). The key itself never leaves.</summary>
    internal static string MemberName(string memberKey)
    {
        if (memberKey.Length == 0) return LocalName;
        if (_access != null)
            foreach (var user in _access.Users)
                if (string.Equals(user.Key, memberKey, StringComparison.Ordinal))
                    return user.Name.Length > 0 ? Clean(user.Name) : "?";
        return "?";
    }

    public static string Platform => _platform ??= DetectPlatform();

    public static string GameVersion => UnityEngine.Application.version;

    private static double Now => Clock.Elapsed.TotalSeconds;
    private static MelonLogger.Instance Log => Melon<CandyLoaderMod>.Logger;

    public static void Init()
    {
        GameChannel.OnServerChunk = (id, chunk) => Enqueue(new Inbound(true, id, chunk));
        GameChannel.OnClientChunk = chunk => Enqueue(new Inbound(false, 0, chunk));
        LeaveGuard.Apply();
        IpGate.Init();
        if (NetSettings.TestJoinOnly)
            Log.Warning("CandyNet kapalı: NetTestJoinOnly deneme ayarı açık, bu kopya modsuz misafir gibi davranır.");
    }

    /// <summary>
    /// The first frame turns the channel on, once MelonLoader has surely applied GameChannel's attribute patches
    /// (whatever its order around OnInitializeMelon). Until then it is off; no session exists before a frame anyway.
    /// </summary>
    private static void EnableChannel()
    {
        _channelChecked = true;
        GameChannel.Enabled = !NetSettings.TestJoinOnly && ChannelPatched();
    }

    /// <summary>
    /// With one of GameChannel's three patches missing, a guest's chunk could reach the game's code, which relays it to
    /// every player, so the channel stays off. One error line says so.
    /// </summary>
    private static bool ChannelPatched()
    {
        try
        {
            if (GameChannel.PatchesInPlace(out string missing)) return true;
            Log.Error($"CandyNet kapalı: oyunun mesaj kancaları takılamadı ({missing}); çok oyunculu özellikler bu açılışta çalışmayacak.");
        }
        catch (Exception e)
        {
            Log.Error($"CandyNet kapalı: oyunun mesaj kancaları denetlenemedi ({e.GetType().Name}); çok oyunculu özellikler bu açılışta çalışmayacak.");
        }
        return false;
    }

    /// <summary>Called every frame. Received chunks are handled at once; polling runs every 0.25 s.</summary>
    public static void Tick()
    {
        if (!_channelChecked) Guard("kanal denetimi", EnableChannel);
        Frames.Tick(Now, PollConnections, ProcessInbox, PollDeadlines);
    }

    private static void PollConnections(double now)
    {
        Guard("oturum", UpdateSessions, now);
        Guard("IP kapısı", IpGate.Poll);
        if (Host != null) Guard("sunucu yoklama", PollHost, now);
        if (Client != null) Guard("misafir yoklama", PollClient, now);
    }

    private static void ProcessInbox(double now)
    {
        if (Inbox.Count > 0)
            Guard("gelen mesaj", DrainInbox, now);
    }

    private static void PollDeadlines(double now)
    {
        if (Host != null) Guard("sunucu süreleri", TickHost, now);
        if (Client != null) Guard("misafir süreleri", TickClient, now);
        if (Host != null) Guard("dünya kaydını yineleme", RetryWorldSave, now);
        if (_access?.Due(now) == true) Guard("kullanıcı kaydını yineleme", SaveAccess);
        if (_room?.Due(now) == true) Guard("oda kaydı", SaveRoom);
        TellBanTrouble(now);
    }

    private static void TickHost(double now) => RunHost(Host!.Tick(now));
    private static void TickClient(double now) => RunClient(Client!.Tick(now, RoundTripMs()));

    /// <summary>
    /// The host's own change, validated as the admin. NoSession: nothing was done. Applied: the value changed.
    /// Unchanged: the world already had it. Refused: the validator said no (error holds its text, cleaned).
    /// </summary>
    public static HostSetOutcome HostSet(string key, string value, out string? error)
    {
        error = null;
        var host = Host;
        if (host == null) return HostSetOutcome.NoSession;
        var outcome = HostSetOutcome.Unchanged;
        string? refusal = null;
        try
        {
            var cmds = host.SetByHost(key, value);
            foreach (var c in cmds)
            {
                if (c is StateChanged) outcome = HostSetOutcome.Applied;
                else if (c is LogLine l && outcome != HostSetOutcome.Applied)
                {
                    outcome = HostSetOutcome.Refused;
                    refusal = Clean(l.Text);
                }
            }
            RunHost(cmds);
            if (outcome == HostSetOutcome.Unchanged && _worldSave?.Pending == true)
                SaveWorld();
            if (outcome != HostSetOutcome.Refused && _worldSave?.Pending == true)
                return HostSetOutcome.SessionOnly;
        }
        catch (Exception e)
        {
            ErrorOnce("sunucu ayarı", e);
            error = "Ayar uygulanamadı.";
            return HostSetOutcome.Refused;
        }
        error = outcome == HostSetOutcome.Refused ? refusal ?? "Ayar uygulanamadı." : null;
        return outcome;
    }

    /// <summary>What this player may do now: everything in their own game, and what the host allows in somebody else's.</summary>
    public static bool Can(string feature) => !IsGuest || Client?.Can(feature) == true;

    /// <summary>In somebody else's game, also while CandyNet is off and there is no guest session.</summary>
    public static bool IsGuest
    {
        get
        {
            if (Host != null) return false;
            if (Client != null) return true;
            try { return InstanceFinder.NetworkManager != null && InstanceFinder.IsClientOnly; }
            catch (Exception e) { ErrorOnce("misafir denetimi", e); return false; }
        }
    }

    /// <summary>Host only: gives a known user a guest role. True when something changed.</summary>
    public static bool HostAssignRole(string userId, string roleId) =>
        ChangeAccess("rol değiştirme", h => h.AssignRole(userId, roleId));

    /// <summary>Host only: opens or closes a feature for a role. True when something changed.</summary>
    public static bool HostSetFeature(string roleId, string featureId, bool allowed) =>
        ChangeAccess("izin değiştirme", h => h.SetFeature(roleId, featureId, allowed));

    /// <summary>Host only: forgets a user who is not in the game. True when something changed.</summary>
    public static bool HostForgetUser(string userId) =>
        ChangeAccess("kullanıcı silme", h => h.ForgetUser(userId));

    private static bool ChangeAccess(string kind, Func<HostSession, IReadOnlyList<HostCommand>> change)
    {
        var host = Host;
        if (host == null) return false;
        try
        {
            var cmds = change(host);
            RunHost(cmds);
            return cmds.Count > 0 && !(cmds.Count == 1 && cmds[0] is LogLine); // a single line is a refusal
        }
        catch (Exception e)
        {
            ErrorOnce(kind, e);
            return false;
        }
    }

    /// <summary>
    /// Keeping order in the room. The host's own request is done at once; a guest's goes to the host, which decides, and
    /// its answer comes through RequestDone. Null when done or sent, otherwise why not.
    /// </summary>
    public static string? Room(string name, RoomRequest request) => Room(name, request, out _);

    public static string? Room(string name, RoomRequest request, out long actId)
    {
        actId = 0;
        var host = Host;
        if (host == null)
            return ClientAction(RoomNet.Id, name, Json.Write(request), out actId) ? null : "İstek gönderilemedi.";
        try
        {
            var cmds = host.RoomByHost(name, request, Now, out string? error);
            RunHost(cmds);
            Revision++;
            return error;
        }
        catch (Exception e)
        {
            ErrorOnce("oda işlemi", e);
            return "İşlem yapılamadı.";
        }
    }

    /// <summary>The room's goal, with the same answers as Room: the host decides, also for itself.</summary>
    public static string? Guide(string name, GuideRequest request, out long actId)
    {
        actId = 0;
        var host = Host;
        if (host == null)
            return ClientAction(GuideNet.Id, name, Json.Write(request), out actId) ? null : "İstek gönderilemedi.";
        try
        {
            RunHost(host.GuideByHost(name, request, out string? error));
            Revision++;
            return error;
        }
        catch (Exception e)
        {
            ErrorOnce("ortak hedef", e);
            return "İşlem yapılamadı.";
        }
    }

    /// <summary>Opens the guide for the world this guest has joined. Until then there is nothing to keep a goal under.</summary>
    private static void EnterGuide()
    {
        if (!GuideDesk.Service.Open && Client is { Phase: ClientPhase.Joined, WorldId: { } world }) GuideDesk.Service.Enter("guest:" + world);
    }

    private static void ShowGoal(EventBody e)
    {
        if (Host == null) EnterGuide();
        if (GuideNet.ReadGoal(e, out Goal? goal)) GuideDesk.Service.Shared = goal;
    }

    /// <summary>Guest: "Anladım". The card goes at once; the host learns it with the next message.</summary>
    public static void ConfirmWarning(string id)
    {
        GuestRoom.Confirmed(id);
        Revision++;
        ClientAction(RoomNet.Id, RoomNet.Seen, Json.Write(new RoomRequest { Id = id }), out _);
    }

    /// <summary>Host only: ends a guest connection two seconds after telling why. By person, not by number, once known.</summary>
    public static bool HostKick(int connId)
    {
        var host = Host;
        if (host == null) return false;
        try
        {
            string? user = host.UserIdOf(connId);
            if (user != null) return Room(RoomNet.Kick, new RoomRequest { User = user }) == null;
            return HostKickPending(connId);
        }
        catch (Exception e)
        {
            ErrorOnce("oyuncu çıkarma", e);
            return false;
        }
    }

    /// <summary>Host only: sends away a connection that has not joined. False when it joined meanwhile or is gone.</summary>
    public static bool HostKickPending(int connId, long? serial = null) =>
        ChangeAccess("oyuncu çıkarma", h => h.KickPending(connId, Now, serial));

    /// <summary>The loaded save's folder name for the panel, or null without a host session.</summary>
    public static string? WorldName
    {
        get
        {
            string? folder = _worldFolder;
            if (Host == null || string.IsNullOrEmpty(folder)) return null;
            string trimmed = folder.TrimEnd('\\', '/');
            int cut = trimmed.LastIndexOfAny(new[] { '\\', '/' });
            return Clean(cut >= 0 ? trimmed.Substring(cut + 1) : trimmed);
        }
    }

    /// <summary>
    /// The host's own action. True when it ran: its events for the host's own player have then already been raised
    /// through EventArrived, inside this call. False when there is no host session or the action was refused;
    /// error holds the Turkish reason (cleaned). A refusal is also noted in RecentEvents.
    /// </summary>
    public static bool HostAction(string module, string name, string data, out string? error)
    {
        error = null;
        var host = Host;
        if (host == null)
        {
            error = "Sunucu oturumu yok.";
            return false;
        }
        try
        {
            var cmds = host.ActByHost(module, name, data);
            // ActByHost answers a refusal or a module fault with exactly one LogLine; an action that ran never has one.
            if (cmds.Count == 1 && cmds[0] is LogLine line) error = Clean(line.Text);
            RunHost(cmds);
            return error == null;
        }
        catch (Exception e)
        {
            ErrorOnce("sunucu işlemi", e);
            error = "İşlem yapılamadı.";
            return false;
        }
    }

    /// <summary>
    /// True when the request went to the host; its answer or timeout arrives later through RequestDone. False
    /// when it was not sent: no guest session, or not joined (RequestDone has then already been raised).
    /// </summary>
    public static bool ClientRequest(string key, string value, out long reqId)
    {
        long id = 0;
        bool sent = ClientSend("istek", c => c.RequestChange(key, value, Now, out id));
        reqId = id;
        return sent;
    }

    /// <summary>Like ClientRequest, for a module action.</summary>
    public static bool ClientAction(string module, string name, string data, out long actId)
    {
        long id = 0;
        bool sent = ClientSend("işlem", c => c.SendAction(module, name, data, Now, out id));
        actId = id;
        return sent;
    }

    internal static void ErrorOnce(string kind, Exception e)
    {
        if (LoggedErrors.Add(kind))
            Log.Error($"CandyNet hatası ({kind}): {e}");
    }

    /// <summary>
    /// IpGate's password changed (null while the gate is closed): the host session now requires the new one. The
    /// player limit is read again too, since only IP guests are held to it and they arrive only while the gate is open.
    /// </summary>
    internal static void InvitePasswordChanged()
    {
        var host = Host;
        if (host == null || _facts == null) return;
        _facts = _facts with { InvitePassword = IpGate.Password, PlayerLimit = IpGate.PlayerLimit() };
        host.UpdateFacts(_facts);
    }

    /// <summary>
    /// A guest's voluntary exit only counts while still connected.
    /// </summary>
    internal static void LeavingToMenu()
    {
        if (Client != null && InstanceFinder.IsClient) _leaveAsked = true;
    }

    private static bool ClientSend(string kind, Func<ClientSession, IReadOnlyList<ClientCommand>> call)
    {
        var client = Client;
        if (client == null) return false;
        try
        {
            var cmds = call(client);
            RunClient(cmds);
            return cmds.Any(c => c is SendToServer);
        }
        catch (Exception e)
        {
            ErrorOnce(kind, e);
            return false;
        }
    }

    // ---- Sessions ----

    private static void UpdateSessions(double now)
    {
        bool network = GameChannel.Enabled && InstanceFinder.NetworkManager != null;
        bool server = network && InstanceFinder.IsServer;
        bool guest = network && !server && InstanceFinder.IsClientOnly;
        if (!server)
        {
            EndHost();
            _startProblem = null;
        }
        if (!guest) EndClient();
        if (!server && !guest) Inbox.Clear();

        if (server)
        {
            // A folder that reads as null for a moment never ends a running session: that would make every
            // joined guest look new, get a Hi it ignores, and be kicked as modless. Only another save does.
            string? folder = LoadedWorldFolder();
            if (folder != null && folder != _worldFolder) EndHost();
            if (Host == null && folder != null && now >= _nextHostTry) StartHost(folder, now);
        }
        else if (!GameChannel.Enabled && !NetSettings.TestJoinOnly && _channelChecked && InstanceFinder.IsServer && LoadedWorldFolder() != null)
        {
            _startProblem = "CandyNet bu açılışta kapalı. Yasaklar şu an geçerli değil.";
        }
        else if (guest && Client == null)
        {
            StartClient();
        }
    }

    /// <summary>Bans that do not hold are told in the game itself; the owner may never open the phone's page.</summary>
    private static void TellBanTrouble(double now)
    {
        string? trouble = _startProblem ?? _room?.Loss;
        if (trouble == _banTrouble || now < _nextTrouble) return;
        _nextTrouble = now + 2;
        if (trouble == null || Notice.Show("Yasaklar geçerli değil", "Ayrıntı telefonda, CandyLoader'da.")) _banTrouble = trouble;
    }

    /// <summary>The loaded save's folder, or null while no save is fully loaded.</summary>
    private static string? LoadedWorldFolder()
    {
        if (!Singleton<LoadManager>.InstanceExists) return null;
        var loader = Singleton<LoadManager>.Instance;
        if (loader == null || !loader.IsGameLoaded) return null;
        string? path = loader.LoadedGameFolderPath;
        return string.IsNullOrEmpty(path) ? null : path;
    }

    /// <summary>
    /// Opens the world and starts the host session. When the file cannot be read, nothing is set and nothing is
    /// written; the next attempt comes after HostRetry seconds.
    /// </summary>
    private static void StartHost(string folder, double now)
    {
        _nextHostTry = now + HostRetry;
        string fileName = WorldFile.NameFor(folder);
        string path = NetFiles.WorldPath(fileName);
        WorldSave world;
        try
        {
            world = WorldSave.Open(path, message => Log.Warning("CandyNet: " + message));
        }
        catch (Exception e)
        {
            ErrorOnce("dünya dosyası okuma", e); // e.g. locked by another program: left alone, retried later
            _startProblem = "Dünya dosyası okunamadı. Sunucu açılmadı, yasaklar şu an geçerli değil. Yeniden denenecek.";
            return;
        }
        AccessService access;
        try
        {
            // Changes the last session could not save are newer than the file.
            if (_access is { Pending: true } unsaved) access = unsaved;
            else
            {
                var users = new JsonUserStore(NetFiles.UsersPath, message => Log.Warning("CandyNet: " + message));
                access = new AccessService(ScheduleAccess.Catalog, users, Keys.NewMemberKey);
                _usersLost |= users.Lost;
            }
        }
        catch (Exception e)
        {
            // Starting without the file would forget every role, so this waits as the world file does.
            ErrorOnce("kullanıcı dosyası okuma", e);
            _startProblem = "Kullanıcı dosyası (users.json) okunamadı. Sunucu açılmadı, yasaklar şu an geçerli değil. Yeniden denenecek.";
            return;
        }
        RoomService room;
        try
        {
            room = _room is { Pending: true } unsaved ? unsaved : new RoomService(
                new JsonRoomStore(NetFiles.RoomPath, NetFiles.AuditPath, message => Log.Warning("CandyNet: " + message)),
                () => DateTime.UtcNow, () => Guid.NewGuid().ToString("N"));
        }
        catch (Exception e)
        {
            // Starting without it would let everybody banned back in.
            ErrorOnce("oda dosyası okuma", e);
            _startProblem = "Yasak listesi okunamadı, yasaklar şu an geçerli değil. Yeniden denenecek.";
            return;
        }

        if (_usersLost) room.UsersLost();
        _usersLost = false;

        var modules = Modules(true);
        modules.SeedDefaults(world.State); // keys added by newer modules appear in older files too

        var facts = new ServerFacts(Protocol.Version, GameVersion, modules.Versions(), modules.Names(), IpGate.Password,
            IpGate.PlayerLimit());
        SharedGoal? goal = null;
        // The room opens without the guide rather than not at all.
        Guard("rehber açılışı", () => goal = GuideDesk.Host("host:" + fileName));
        var host = new HostSession(modules, world.State, access, facts, room) { HostName = LocalName, Guide = goal };
        _facts = facts;
        _worldSave = world;
        _access = access;
        _room = room;
        _worldFolder = folder;
        Host = host;
        Revision++;
        _startProblem = null;
        SaveWorld();
        SaveAccess();
        Log.Msg($"CandyNet: dünya dosyası {world.How}: worlds/{fileName} " +
                $"({world.State.Snapshot().Count} ayar, {access.Users.Count} kullanıcı)");
        foreach (var entry in world.State.Snapshot())
            Raise(StateApplied, entry, "StateApplied");
    }

    private static void EndHost()
    {
        IpGate.Close(); // the gate lives only as long as the host session; does nothing while closed
        _worldFolder = null;
        if (Host == null) return;
        _room?.EndVisits();
        GuideDesk.Service.Leave();
        Guard("kapanışta kayıt", FlushPendingWorld);
        Host = null;
        _facts = null;
        _worldSave = null;
        if (_access?.Pending != true) _access = null; // unsaved changes go on being retried
        if (_room?.Pending != true) _room = null;
        GuestIds.Clear();
        Spawned.Clear();
        NamelessSince.Clear();
        ResetChannel();
        Log.Msg("CandyNet: sunucu oturumu bitti.");
        RaiseVanilla();
    }

    private static void StartClient()
    {
        _hello = new HelloBody
        {
            Protocol = Protocol.Version,
            ModVersion = Melon<CandyLoaderMod>.Instance?.Info.Version ?? "",
            GameVersion = GameVersion,
            Platform = Platform,
        };
        Client = new ClientSession(_hello, NetFiles.MemberKeyForWorld, PendingInvitePassword);
        Revision++;
        PendingInvitePassword = null;
        GuestRoom = new RoomView();
        _localSpawned = false;
        _leaveAsked = false;
        Log.Msg("CandyNet: misafir oturumu başladı.");
    }

    /// <summary>A joined guest that did not ask to leave (kicked, or the host left or was lost) is told so.</summary>
    private static void EndClient()
    {
        var client = Client;
        if (client == null) return;
        bool dropped = client.Phase == ClientPhase.Joined && !_leaveAsked;
        Client = null;
        _hello = null;
        GuideDesk.Service.Leave();
        GuestRoom = new RoomView();
        _localSpawned = false;
        _leaveAsked = false;
        ResetChannel();
        Log.Msg("CandyNet: misafir oturumu bitti.");
        if (dropped) Note(DroppedText);
        RaiseVanilla();
    }

    /// <summary>Drops queued chunks and every partial message (T1-m2).</summary>
    private static void ResetChannel()
    {
        Inbox.Clear();
        _assembler = new ChunkAssembler();
    }

    private static ModuleSet Modules(bool forHost = false) => new(new[] { SlotModule.Spec(forHost), PlinkoModule.Spec(forHost) });

    /// <summary>
    /// The guest session starts before the local player exists. ClientSession copies this template when a Hi
    /// arrives, so the name, player code and module list are filled in here as soon as they are known.
    /// </summary>
    private static void FillHello()
    {
        var hello = _hello;
        if (hello == null) return;
        if (hello.Modules.Count == 0) hello.Modules = Modules().Versions();
        if (hello.PlayerName.Length > 0) return;
        var local = Player.Local;
        if (local == null) return;
        hello.PlayerName = local.PlayerName ?? "";
        hello.PlayerCode = local.PlayerCode ?? "";
    }

    // ---- Polling ----

    private static void PollHost(double now)
    {
        var host = Host!;
        host.HostName = LocalName;
        // Unreadable for a moment is not "everyone left": the diff waits for the next poll.
        var current = RemoteClients();
        if (current != null)
        {
            foreach (var (id, conn) in current)
            {
                if (GuestIds.TryGetValue(id, out var known))
                {
                    if (known == conn) continue;
                    // The id was given to another connection between two polls: the old one left, a new one came.
                    Disconnected(host, id);
                }
                GuestIds[id] = conn;
                RunHost(host.OnConnected(id, now, IpGate.IsViaIpGate(id), SteamIdentity.Of(id)));
            }
            Gone.Clear();
            foreach (int id in GuestIds.Keys)
                if (!current.ContainsKey(id)) Gone.Add(id);
            foreach (int id in Gone) Disconnected(host, id);
        }
        if (Spawned.Count < GuestIds.Count) CheckSpawns(host, now);
    }

    private static void Disconnected(HostSession host, int id)
    {
        GuestIds.Remove(id);
        Spawned.Remove(id);
        NamelessSince.Remove(id);
        _assembler.Forget(SenderKey(id));
        Revision++;
        RunHost(host.OnDisconnected(id));
    }

    /// <summary>
    /// Connected clients without the host's own local client, each with its connection's native object, or null when
    /// the list cannot be read.
    /// </summary>
    private static Dictionary<int, IntPtr>? RemoteClients()
    {
        var clients = InstanceFinder.ServerManager?.Clients;
        if (clients == null) return null;
        // One reused book: this runs four times a second for the whole session.
        var found = Remote;
        found.Clear();
        var own = InstanceFinder.ClientManager;
        int ownId = own != null && own.Started && own.Connection != null ? own.Connection.ClientId : int.MinValue;
        // Playing alone: the only entry is the host itself, so the game's list is not walked at all.
        int count = clients.Count;
        if (count == 0 || count == 1 && ownId != int.MinValue && clients.ContainsKey(ownId)) return found;
        foreach (var pair in clients)
        {
            var conn = pair.Value;
            if (conn == null || conn.IsLocalClient || pair.Key == ownId) continue;
            found[pair.Key] = conn.Pointer;
        }
        return found;
    }

    private static void CheckSpawns(HostSession host, double now)
    {
        var players = Player.PlayerList;
        if (players == null) return;
        for (int i = 0; i < players.Count; i++)
        {
            var player = players[i];
            var conn = player == null ? null : player.Connection;
            if (conn == null) continue;
            int id = conn.ClientId;
            if (!GuestIds.ContainsKey(id) || Spawned.Contains(id)) continue;
            string name = player!.PlayerName ?? "";
            if (name.Length == 0)
            {
                if (!NamelessSince.TryGetValue(id, out double since)) NamelessSince[id] = since = now;
                if (now - since < NameWait) continue;
            }
            Spawned.Add(id);
            NamelessSince.Remove(id);
            RunHost(host.OnPlayerSpawned(id, name, now, SteamIdentity.Of(id)));
        }
    }

    private static void PollClient(double now)
    {
        var client = Client!;
        EnterGuide();
        if (!_localSpawned && Player.Local != null)
        {
            _localSpawned = true;
            FillHello();
            RunClient(client.OnLocalPlayerSpawned(now));
        }
    }

    private static int RoundTripMs()
    {
        try
        {
            var time = InstanceFinder.TimeManager;
            return time == null ? 0 : (int)Math.Clamp(time.RoundTripTime, 0, int.MaxValue);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // ---- Messages ----

    /// <summary>Called from the channel's patches. A chunk longer than Envelope.MaxChunkChars is dropped before queueing.</summary>
    private static void Enqueue(Inbound chunk)
    {
        int length = chunk.Chunk?.Length ?? 0;
        if (length > Envelope.MaxChunkChars)
        {
            if (!_longChunkLogged)
            {
                _longChunkLogged = true; // sizes only: a chunk can carry the invite password
                Log.Warning($"CandyNet: çok uzun mesaj parçası bırakıldı ({length} karakter, en çok {Envelope.MaxChunkChars}).");
            }
            return;
        }
        if (Inbox.Count >= MaxInbox) Inbox.Dequeue();
        Inbox.Enqueue(chunk);
    }

    private static void DrainInbox(double now)
    {
        while (Inbox.Count > 0)
        {
            var x = Inbox.Peek();
            if (x.ToServer ? Host == null : Client == null) return; // the session starts at the next poll
            Inbox.Dequeue();
            if (x.ToServer)
            {
                if (!GuestIds.ContainsKey(x.From)) continue;
                var msg = _assembler.Accept(SenderKey(x.From), x.Chunk, now);
                if (msg != null) RunHost(Host!.OnMessage(x.From, msg, viaIpGate: IpGate.IsViaIpGate(x.From), now));
            }
            else
            {
                var msg = _assembler.Accept(HostSender, x.Chunk, now);
                if (msg == null) continue;
                FillHello();
                RunClient(Client!.OnMessage(msg, now));
            }
        }
    }

    private static string SenderKey(int clientId) => clientId.ToString(CultureInfo.InvariantCulture);

    private static void RunHost(IReadOnlyList<HostCommand> cmds)
    {
        if (cmds.Count == 0) return;
        Revision++;
        bool save = false, saveAccess = false;
        foreach (var c in cmds)
        {
            switch (c)
            {
                case SendTo s: Send(s.Msg, chunk => GameChannel.SendToClient(s.ConnId, chunk)); break;
                case Kick k: KickGuest(k.ConnId, k.Reason); break;
                case LogLine l: Note(l.Text); break;
                case StateChanged sc: save = true; Raise(StateApplied, sc.Entry, "StateApplied"); break;
                case UsersChanged: saveAccess = true; break;
                case LocalEvent le when le.Event.Module == RoomNet.Id: Announce(le.Event.Name, HostRoom.Apply(le.Event)); break;
                case LocalEvent le when le.Event.Module == GuideNet.Id: ShowGoal(le.Event); break;
                case LocalEvent le: Raise(EventArrived, le.Event, "EventArrived"); break;
                case RenewInvite: IpGate.NewPassword(); break; // does nothing while the gate is closed
                case CloseGate: CloseGateAfterAttempts(); break;
            }
        }
        if (save) SaveWorld();
        if (saveAccess) SaveAccess();
    }

    /// <summary>GateAttempts said so: the gate closes as with the panel's button, and the panel's events say why.</summary>
    private static void CloseGateAfterAttempts()
    {
        if (!IpGate.IsOpen) return;
        IpGate.Close();
        Note(GateAttempts.ClosedNote);
    }

    private static void RunClient(IReadOnlyList<ClientCommand> cmds)
    {
        if (cmds.Count == 0) return;
        Revision++;
        foreach (var c in cmds)
        {
            switch (c)
            {
                case SendToServer s: Send(s.Msg, GameChannel.SendToServer); break;
                case ApplyState a: Raise(StateApplied, a.Entry, "StateApplied"); break;
                case ShowStatus st: Note(st.Text); break;
                case ResetToVanilla: RaiseVanilla(); break;
                case StoreMemberKey k: NetFiles.SaveMemberKey(k.WorldId, k.MemberKey); IpGate.HostAccepted(); break;
                case RequestFinished r: Raise(RequestDone, r, "RequestDone"); break;
                case EventReceived e when e.Event.Module == RoomNet.Id: Announce(e.Event.Name, GuestRoom.Apply(e.Event)); break;
                case EventReceived e when e.Event.Module == GuideNet.Id: ShowGoal(e.Event); break;
                case Refused r: Notice.Show("Bu odaya giremezsin", r.Reason); break;
                case EventReceived e: Raise(EventArrived, e.Event, "EventArrived"); break;
                case AccessChanged a:
                    GuestRoom.ClearLists();
                    GuideDesk.Service.Shared = null; // the host sends it again to whoever may still see it
                    Note(a.NewRole ? "Rolün değişti: " + a.RoleName : "İzinlerin değişti.");
                    break;
            }
        }
    }

    private static readonly RoomView HostRoom = new(); // for announcements on the owner's own screen

    /// <summary>An announcement gets the banner; a warning or a farewell is for one player and stays in the box.</summary>
    private static void Announce(string kind, NoticeBody? notice)
    {
        if (notice == null) return;
        if (kind != RoomNet.Notice || !Attention.Show(notice.Text)) Notice.Show(notice.Title, notice.Text);
        Note(notice.Title + ": " + notice.Text);
    }

    /// <summary>A message longer than 64 chunks would be dropped by the receiver, so it is not sent (T1-m1).</summary>
    private static void Send(NetMessage msg, Action<string> send)
    {
        var chunks = Envelope.Encode(msg);
        if (chunks.Count > MaxChunks)
        {
            if (OversizeWarned.Add(msg.Type))
                Log.Warning($"CandyNet: mesaj çok büyük, gönderilmedi ({msg.Type})");
            return;
        }
        foreach (var chunk in chunks) send(chunk);
    }

    private static void KickGuest(int id, string reason)
    {
        try
        {
            var server = InstanceFinder.ServerManager;
            var clients = server?.Clients;
            if (server == null || clients == null || !clients.ContainsKey(id)) return;
            server.Kick(clients[id], KickReason.Unset, LoggingType.Common, Clean(reason));
        }
        catch (Exception e)
        {
            ErrorOnce("çıkarma", e);
        }
    }

    private static void Raise<T>(Action<T>? handler, T arg, string kind)
    {
        if (handler == null) return;
        try { handler(arg); }
        catch (Exception e) { ErrorOnce(kind, e); }
    }

    private static void RaiseVanilla()
    {
        Revision++;
        try { Vanilla?.Invoke(); }
        catch (Exception e) { ErrorOnce("Vanilla", e); }
    }

    /// <summary>A line for the MelonLoader log and RecentEvents. Lines may carry peer text, so they are cleaned.</summary>
    internal static void Note(string text)
    {
        string line = Clean(text);
        Log.Msg("CandyNet: " + line);
        Recent.Add(line);
        _recentCopy = null;
        Revision++;
        if (Recent.Count > MaxRecent) Recent.RemoveAt(0);
    }

    /// <summary>Control characters and line separators become spaces; at most 200 characters (T4).</summary>
    internal static string Clean(string? text)
    {
        var sb = new StringBuilder();
        foreach (char ch in text ?? "")
        {
            if (sb.Length >= MaxLine) break;
            sb.Append(char.IsControl(ch) || ch == '\u2028' || ch == '\u2029' ? ' ' : ch);
        }
        return sb.ToString();
    }

    private static string DetectPlatform()
    {
        try
        {
            return File.Exists(Path.Combine(MelonEnvironment.GameRootDirectory, "MicrosoftGame.config")) ? "Xbox" : "Steam";
        }
        catch (Exception)
        {
            return "Steam";
        }
    }

    // The time is passed along instead of captured: these run many times a second and must not allocate.
    private static void Guard(string kind, Action<double> action, double now)
    {
        try { action(now); }
        catch (Exception e) { ErrorOnce(kind, e); }
    }

    internal static void Guard(string kind, Action action)
    {
        try { action(); }
        catch (Exception e) { ErrorOnce(kind, e); }
    }

    private static void RetryWorldSave(double now)
    {
        if (_worldSave?.Due(now) == true) SaveWorld();
    }

    internal static void FlushPendingWorld()
    {
        if (Host != null) _room?.CountTime();
        SaveRoom();
        SaveAccess();
        if (_access?.Warning is { } unsaved)
            Log.Warning(unsaved + " Oyun şimdi kapanırsa son rol ve izin değişiklikleri kaybolur.");
        if (_worldSave?.Pending != true) return;
        SaveWorld();
        if (_worldSave.Pending)
            Log.Warning(_worldSave.RecoveryAvailable
                ? "Oturum kapandı. Bekleyen kopya sonraki açılışta ana dosyayla karşılaştırılacak."
                : "Oturum kapandı. Son dünya değişiklikleri korunamadı.");
    }

    private static void SaveRoom()
    {
        if (_room == null || _room.TrySave(Now, out var failure)) return;
        if (failure != null) ErrorOnce("oda dosyası yazma", failure); // carries the path, never an account
    }

    private static void SaveAccess()
    {
        if (_access == null || _access.TrySave(Now, out var failure)) return;
        // IO messages carry the path, never a key.
        if (failure != null) ErrorOnce("kullanıcı dosyası yazma", failure);
    }

    private static void SaveWorld()
    {
        var save = _worldSave;
        if (save == null) return;
        bool wasPending = save.Pending;
        if (save.TryWrite(Now, out var failure))
        {
            if (wasPending) Note("Bekleyen dünya değişiklikleri kaydedildi.");
            return;
        }
        if (failure != null) ErrorOnce("dünya dosyası yazma", failure);
        if (!wasPending && save.Warning != null) Note(save.Warning);
    }
}
