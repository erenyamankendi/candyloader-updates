using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CandyLoader.Logic.Net;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppFishNet.Component.Scenes;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Managing.Client;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Networking;
using Il2CppScheduleOne.Persistence;
using MelonLoader;
using MultipassTransport = Il2CppFishNet.Transporting.Multipass.Multipass;
using TugboatTransport = Il2CppFishNet.Transporting.Tugboat.Tugboat;

namespace CandyLoader.Net;

/// <summary>
/// The IP gate (cross-play). The host also runs the game's Tugboat transport (LiteNetLib UDP) inside FishNet's
/// Multipass, next to the platform transport, so a player on another store can join by address with an invite code.
/// The gate starts closed every launch, opens only on the host's request and closes with the host session; while it
/// is closed the port is not listened on. Connections through it must present the invite password (HandshakeRules).
/// A guest joins from the main menu with an invite code on the clipboard.
/// FishNet's DefaultScene loads the main menu on any server transport's Stopped, even while the platform transport
/// still runs the world; the gate's own listener stopping is kept from doing that (see SceneGuard). The game's
/// HostAuthenticator empties its host hash on such a change; the world then goes on, so it is seeded again
/// (see HostHashGuard).
/// Main thread only. Never throws: every game call is guarded and each kind of error is logged once. The password,
/// and so any full invite code, is never logged. Tugboat settings changed here are put back when no longer needed.
/// </summary>
internal static class IpGate
{
    public const string Connecting = "Bağlanıyor…";
    public const string Unreachable = "Sunucuya ulaşılamadı.";
    public const string BackToMenu = "Önce ana menüye dön.";
    public const string OpenText = "Çapraz oyun açık.";
    public const string ClosedText = "Çapraz oyun kapalı.";
    public const string NoIpTransport = "Bu oyun sürümünde IP bağlantısı bulunamadı.";
    public const string NoCodeJoin = "Bu oyun sürümünde davet koduyla katılma yok; Steam lobisini kullan.";
    // The plan gives no text for these three cases.
    public const string HostOnly = "Çapraz oyunu yalnızca sunucu açabilir.";
    public const string OpenFailed = "Çapraz oyun açılamadı.";
    public const string CopyFailed = "Panoya kopyalanamadı.";
    public const string NoSafeClose = "Çapraz oyunu açamazsın: güvenle kapatılamıyor. Oyunu yeniden başlat.";
    private const string HashUnsafeNote = "Sunucu doğrulama kodu yenilenemedi: başka kimseyi davet etmeden önce oyunu yeniden başlat.";

    private const int FallbackPlayerLimit = 4;

    // Loading: the game's own join routine is running and has not started the connection yet.
    private enum JoinPhase { Idle, Loading, Connecting, Connected }

    private const long LoadingTimeoutMs = 90_000; // the game's routine never reached its connection start

    private sealed record ServerSettings(ushort Port, int MaxClients);

    private sealed record ClientSettings(Transport? Transport, string? Address, ushort Port);

    private static ushort _port;                 // the port the open gate listens on
    private static ServerSettings? _serverBefore; // the host's Tugboat as found
    private static ClientSettings? _clientBefore; // the guest's client transport and Tugboat as found
    private static JoinPhase _join;
    private static string? _joinAddress;         // where the join under way connects, for JoinStartGuard
    private static ushort _joinPort;
    private static long _joinAskedMs;            // when the game's join routine was started (Environment.TickCount64)
    private static bool _joinHooked;             // JoinStartGuard's patch is in place; without it the join is direct
    // The game's own join routine, LoadManager.JoinGame(string). It exists from game 0.4.8 on (0.4.7 has none), so it
    // is looked up by name: the mod then builds and loads on both, and a join by invite code is refused where it is absent.
    private static readonly System.Reflection.MethodInfo? JoinGameMethod =
        typeof(LoadManager).GetMethod("JoinGame", new[] { typeof(string) });

    /// <summary>Whether this game version can join by invite code at all (it needs the game's own join routine).</summary>
    public static bool CodeJoinSupported => JoinGameMethod != null;
    private static bool _sceneGuarded;           // SceneGuard's patch is in place; without it the gate never opens
    private static bool _hashGuarded;            // HostHashGuard's patch is in place; without it the gate never opens
    private static bool _hashUnsafe;             // a host hash the gate's run emptied may be left empty: never open again
    private static int _runIndex = -1;           // Tugboat's index while a server run the gate started is not over
    private static long _stopAskedMs = -1;       // when the gate asked that run to stop (Environment.TickCount64)

    private static MelonLogger.Instance Log => Melon<CandyLoaderMod>.Logger;

    public static bool IsOpen { get; private set; }

    /// <summary>The 6-digit invite password while the gate is open, otherwise null.</summary>
    public static string? Password { get; private set; }

    /// <summary>The main menu's status line for a join from the clipboard: null when there is nothing to say.</summary>
    public static string? JoinStatus { get; private set; }

    // ---- Host ----

    /// <summary>
    /// Called once at start-up: puts SceneGuard and HostHashGuard in place. If either fails it is logged once and
    /// Open refuses.
    /// </summary>
    public static void Init()
    {
        _sceneGuarded = TryPatch("IP kapısı sahne koruması", SceneGuard.Apply);
        _hashGuarded = TryPatch("IP kapısı sunucu kodu koruması", HostHashGuard.Apply);
        _joinHooked = TryPatch("IP ile katılma kancası", JoinStartGuard.Apply);
    }

    private static bool TryPatch(string kind, Action apply)
    {
        try
        {
            apply(); // also catches a JIT-time TypeLoadException from missing interop types
            return true;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce(kind, e);
            return false;
        }
    }

    /// <summary>
    /// Host only: starts the Tugboat server on NetSettings.IpPort and makes a new password. Already open is success.
    /// The password is in force before the port is listened on.
    /// </summary>
    public static bool Open(out string? error)
    {
        error = null;
        if (IsOpen) return true;
        try
        {
            error = OpenCore();
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP kapısını açma", e);
            error = OpenFailed;
        }
        if (error != null) Shut(announce: false); // withdraws a password set too early and undoes our Tugboat changes
        return error == null;
    }

    public static void Close()
    {
        if (IsOpen) Shut(announce: true);
    }

    /// <summary>
    /// "Kodu yenile": a new password while the gate is open. The old code admits nobody new; guests already in stay.
    /// Returns the new password, or "" (and changes nothing) while the gate is closed.
    /// </summary>
    public static string NewPassword()
    {
        if (!IsOpen) return "";
        string password;
        do password = Keys.NewInvitePassword();
        while (password == Password);
        Password = password;
        NetRuntime.InvitePasswordChanged();
        NetRuntime.Note("Davet şifresi yenilendi.");
        return password;
    }

    /// <summary>
    /// Whether a host-side connection came through Tugboat and so must present the invite password. The game
    /// facts are gathered here; the decision is IpGateRules.ViaIpGate, which fails closed while the gate is open
    /// (any fault or missing Tugboat then counts as via the gate).
    /// </summary>
    public static bool IsViaIpGate(int clientId)
    {
        var seen = (Found: false, Stopped: false, LookupOk: false, TransportIndex: -1, TugboatIndex: -1);
        bool faulted = false;
        try
        {
            seen = LookUpTransport(clientId); // also catches a JIT-time TypeLoadException from missing interop types
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP kapısı bağlantı türü", e);
            faulted = true;
        }
        return IpGateRules.ViaIpGate(IsOpen, seen.Found, seen.Stopped, seen.LookupOk,
            seen.TransportIndex, seen.TugboatIndex, faulted);
    }

    /// <summary>Up, non-loopback IPv4 addresses of this machine; Tailscale (100.64.0.0/10) first.</summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        try
        {
            var found = new List<IPAddress?>();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                        if (unicast.Address.AddressFamily == AddressFamily.InterNetwork) found.Add(unicast.Address);
                }
                catch (Exception e)
                {
                    NetRuntime.ErrorOnce("ağ bağdaştırıcısı", e); // one unreadable adapter does not hide the others
                }
            }
            return IpGateRules.OrderLocalAddresses(found);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("yerel adresler", e);
            return Array.Empty<string>();
        }
    }

    /// <summary>Puts CANDY:address:port:password on the clipboard, with the open gate's port.</summary>
    public static bool CopyInvite(string address, out string? error) => CopyCode(address, _port, out error);

    /// <summary>
    /// Reads host:port from the clipboard (e.g. a playit.gg tunnel address that leads to this gate) and puts
    /// CANDY:host:port:password there instead.
    /// </summary>
    public static bool CopyInviteFromClipboardAddress(out string? error)
    {
        if (!IsOpen)
        {
            error = ClosedText;
            return false;
        }
        if (!IpGateRules.TryParseHostPort(Clipboard.GetText(), out var host, out var port, out error))
            return false;
        return CopyCode(host, port, out error);
    }

    // ---- Guest ----

    /// <summary>
    /// Main menu only: reads the invite code on the clipboard, makes Tugboat the client transport aimed at its
    /// address and starts the client connection. The password waits in NetRuntime.PendingInvitePassword for the
    /// guest session; it is cleared when the connection fails or ends. Later outcomes show in JoinStatus.
    /// </summary>
    public static bool JoinFromClipboard(out string status)
    {
        bool started;
        try
        {
            started = JoinCore(out status);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP ile katılma", e);
            EndJoin(); // safe when no join is under way; never leaves the password waiting
            started = false;
            status = Unreachable;
        }
        JoinStatus = status;
        return started;
    }

    /// <summary>
    /// NetRuntime calls this every 0.25 s: follows the gate's listener run until it is over, notices a listener
    /// that stopped and follows a join.
    /// </summary>
    public static void Poll()
    {
        if (_runIndex >= 0) FollowRun();
        if (IsOpen) PollGate();
        if (_join != JoinPhase.Idle) PollJoin();
    }

    // ---- Internals ----

    /// <summary>Null on success, otherwise the reason. On any failure Open calls Shut, which undoes what was done here.</summary>
    private static string? OpenCore()
    {
        if (NetRuntime.Host == null || !InstanceFinder.IsServer) return HostOnly;
        // Without both guards, closing would throw the host to the main menu or leave the host hash empty.
        if (!_sceneGuarded || !_hashGuarded || _hashUnsafe) return NoSafeClose;
        if (!TryFind(out var multipass, out var tugboat, out int index)) return NoIpTransport;
        if (tugboat.GetConnectionState(true) != LocalConnectionState.Stopped)
        {
            Log.Warning("CandyNet: Tugboat sunucusu zaten çalışıyor; IP kapısı ona dokunmuyor.");
            return OpenFailed;
        }

        ushort port = NetSettings.IpPort;
        _serverBefore = new ServerSettings(tugboat.GetPort(), tugboat.GetMaximumClients());
        multipass.SetPort(port, index);
        multipass.SetMaximumClients(MaxGuests(), index);

        _port = port;
        Password = Keys.NewInvitePassword();
        IsOpen = true;
        NetRuntime.InvitePasswordChanged();

        // From here until its Stopped is seen this run is the gate's: SceneGuard keeps that Stopped from the game.
        _runIndex = index;
        _stopAskedMs = -1;
        if (!multipass.StartConnection(true, index) || tugboat.GetConnectionState(true) == LocalConnectionState.Stopped)
        {
            Log.Warning($"CandyNet: IP kapısı UDP {PortText(port)} üzerinde açılamadı; port kullanımda olabilir.");
            return OpenFailed;
        }
        NetRuntime.Note(OpenText);
        Log.Msg($"CandyNet: IP kapısı UDP {NetRuntime.Clean(tugboat.GetServerBindAddress(IPAddressType.IPv4))}:{PortText(port)} dinliyor.");
        return null;
    }

    /// <summary>
    /// Withdraws the password, then stops the listener and puts the Tugboat settings back, but only when this gate
    /// changed them (_serverBefore set): a Tugboat server the game runs itself is never touched.
    /// </summary>
    private static void Shut(bool announce)
    {
        IsOpen = false;
        Password = null;
        NetRuntime.InvitePasswordChanged();
        var before = _serverBefore;
        _serverBefore = null;
        if (before != null)
        {
            try
            {
                StopServer(before);
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("IP kapısını kapatma", e);
            }
        }
        if (announce) NetRuntime.Note(ClosedText);
    }

    private static void StopServer(ServerSettings before)
    {
        if (!TryFind(out var multipass, out var tugboat, out int index))
        {
            EndRun(); // nothing left to follow
            return;
        }
        if (tugboat.GetConnectionState(true) != LocalConnectionState.Stopped)
        {
            // Tugboat stops on a worker thread; its Stopped reaches FishNet on a later frame, inside the grace.
            if (_runIndex >= 0) _stopAskedMs = Environment.TickCount64;
            multipass.StopServerConnection(true, index); // tells the guests on this transport, then stops it
        }
        else
        {
            EndRun(); // reads Stopped: its Stopped was already reported
        }
        tugboat.SetPort(before.Port);
        tugboat.SetMaximumClients(before.MaxClients);
    }

    /// <summary>Drops the gate's run once it is over or can no longer be followed (IpGateRules.GateRunOver).</summary>
    private static void FollowRun()
    {
        bool faulted = false, found = false, stopped = false;
        try
        {
            if (TryFind(out _, out var tugboat, out int index) && index == _runIndex)
            {
                found = true;
                stopped = tugboat.GetConnectionState(true) == LocalConnectionState.Stopped;
            }
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP kapısı dinleyici takibi", e);
            faulted = true;
        }
        if (IpGateRules.GateRunOver(faulted, found, stopped, _stopAskedMs, Environment.TickCount64)) EndRun();
    }

    private static void EndRun()
    {
        _runIndex = -1;
        _stopAskedMs = -1;
    }

    /// <summary>
    /// A prefix on FishNet's DefaultScene.ServerManager_OnServerConnectionState, which loads the offline (main
    /// menu) scene on any server transport's Stopped. It skips that only for the Stopped of the gate's own run
    /// (IpGateRules.SkipOfflineScene); FishNet's ServerManager and every other listener still get the event. Applied
    /// by hand rather than by MelonLoader's PatchAll, so a failure here leaves the other patches alone and is known.
    /// </summary>
    private static class SceneGuard
    {
        public static void Apply()
        {
            var original = AccessTools.Method(typeof(DefaultScene),
                nameof(DefaultScene.ServerManager_OnServerConnectionState), new[] { typeof(ServerConnectionStateArgs) })
                ?? throw new MissingMethodException(nameof(DefaultScene), nameof(DefaultScene.ServerManager_OnServerConnectionState));
            var prefix = AccessTools.Method(typeof(SceneGuard), nameof(Prefix))
                ?? throw new MissingMethodException(nameof(SceneGuard), nameof(Prefix));
            Melon<CandyLoaderMod>.Instance.HarmonyInstance.Patch(original, prefix: new HarmonyMethod(prefix));
        }

        private static bool Prefix(ServerConnectionStateArgs __0)
        {
            try
            {
                int index = __0.TransportIndex;
                bool stopped = __0.ConnectionState == LocalConnectionState.Stopped;
                // A fault lands in the catch below, which is the same answer as faulted: true.
                bool skip = IpGateRules.SkipOfflineScene(faulted: false, index, stopped, _runIndex, _stopAskedMs,
                    Environment.TickCount64);
                // The run is not ended here: HostHashGuard gets the same event, in an order the game's subscriptions
                // decide. FollowRun drops the run on the next poll, once Tugboat reads Stopped.
                if (skip) Log.Msg("CandyNet: IP kapısının dinleyicisi durdu; oyun açık kalıyor.");
                return !skip;
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("IP kapısı sahne kararı", e);
                return true; // the game's own reaction
            }
        }
    }

    /// <summary>
    /// A postfix on the game's HostAuthenticator.ServerManager_OnServerConnectionState, which calls SetHostHash(25)
    /// on a server transport's Started and SetHostHash(0), an empty hash, on any other state of any transport. The
    /// postfix runs right after that, inside the same event, before anything else on the main thread can read the
    /// hash. For a change of the gate's own run while another server still runs it seeds the hash again through the
    /// game's own SetHostHash (IpGateRules.AfterHostHashReset) and reads it back. If that cannot be done or
    /// confirmed, the gate is marked unsafe and never opens again. Every refill for the listener's Stopped is logged
    /// (the ones while it starts or is stopping are not); the hash itself never is.
    /// </summary>
    private static class HostHashGuard
    {
        public static void Apply()
        {
            var original = AccessTools.Method(typeof(HostAuthenticator),
                nameof(HostAuthenticator.ServerManager_OnServerConnectionState), new[] { typeof(ServerConnectionStateArgs) })
                ?? throw new MissingMethodException(nameof(HostAuthenticator), nameof(HostAuthenticator.ServerManager_OnServerConnectionState));
            var postfix = AccessTools.Method(typeof(HostHashGuard), nameof(Postfix))
                ?? throw new MissingMethodException(nameof(HostHashGuard), nameof(Postfix));
            Melon<CandyLoaderMod>.Instance.HarmonyInstance.Patch(original, postfix: new HarmonyMethod(postfix));
        }

        private static void Postfix(HostAuthenticator __instance, ServerConnectionStateArgs __0)
        {
            try
            {
                int index = __0.TransportIndex;
                bool started = __0.ConnectionState == LocalConnectionState.Started;
                bool stopped = __0.ConnectionState == LocalConnectionState.Stopped;
                bool faulted = false, otherStarted = false;
                if (_runIndex >= 0)
                {
                    try
                    {
                        otherStarted = OtherServerStarted(index);
                    }
                    catch (Exception e)
                    {
                        NetRuntime.ErrorOnce("IP kapısı sunucu durumu", e);
                        faulted = true;
                    }
                }
                var step = IpGateRules.AfterHostHashReset(faulted, index, started, _runIndex, otherStarted);
                if (step == IpGateRules.HostHashStep.Reseed)
                {
                    __instance.SetHostHash(IpGateRules.HostHashLength);
                    if (!IpGateRules.HostHashSeeded(HostAuthenticator._hostHash))
                        step = IpGateRules.HostHashStep.Unsafe;
                    else if (stopped) // each time the gate's listener stops, so closing the gate always shows it
                        Log.Msg("CandyNet: IP kapısının dinleyicisi durdu; sunucu doğrulama kodu yenilendi.");
                }
                if (step == IpGateRules.HostHashStep.Unsafe) MarkHashUnsafe();
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("IP kapısı sunucu kodu", e);
                if (_runIndex >= 0) MarkHashUnsafe(); // it may have been our run's change: never leave it silently
            }
        }
    }

    /// <summary>Once per launch: the gate never opens again, and the log and the panel's events tell the host to restart.</summary>
    private static void MarkHashUnsafe()
    {
        if (_hashUnsafe) return;
        _hashUnsafe = true;
        try
        {
            Log.Warning("CandyNet: IP kapısından sonra sunucu doğrulama kodu yenilenemedi; " +
                        "çapraz oyunu yeniden açmak için oyunu yeniden başlat.");
            NetRuntime.Note(HashUnsafeNote);
        }
        catch (Exception)
        {
            // Called inside the game's own event: nothing may escape.
        }
    }

    /// <summary>Whether a server transport other than the one at index reads Started. Throws when Multipass is gone.</summary>
    private static bool OtherServerStarted(int index)
    {
        var transports = InstanceFinder.TransportManager?.Transport?.TryCast<MultipassTransport>()?._transports
            ?? throw new InvalidOperationException("Multipass transport list not found.");
        for (int i = 0; i < transports.Count; i++)
        {
            if (i == index) continue;
            var transport = transports[i];
            if (transport != null && transport.GetConnectionState(true) == LocalConnectionState.Started) return true;
        }
        return false;
    }

    private static void PollGate()
    {
        try
        {
            if (TryFind(out _, out var tugboat, out _) && tugboat.GetConnectionState(true) != LocalConnectionState.Stopped)
                return;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP kapısı durumu", e);
            return;
        }
        Log.Warning($"CandyNet: IP kapısının dinleyicisi durdu (UDP {PortText(_port)}).");
        Shut(announce: true);
    }

    /// <summary>The game facts IpGateRules.ViaIpGate decides on; it makes no decision itself.</summary>
    private static (bool Found, bool Stopped, bool LookupOk, int TransportIndex, int TugboatIndex) LookUpTransport(int clientId)
    {
        if (!TryFind(out var multipass, out var tugboat, out int index)) return (false, false, false, -1, -1);
        if (tugboat.GetConnectionState(true) == LocalConnectionState.Stopped) return (true, true, false, -1, index);
        bool ok = multipass.GetTransportIdData(clientId, out var data);
        return (true, false, ok, ok ? data.TransportIndex : -1, index);
    }

    private static bool CopyCode(string address, ushort port, out string? error)
    {
        var password = Password;
        if (!IsOpen || password == null)
        {
            error = ClosedText;
            return false;
        }
        string code = InviteCode.Format(new Invite(address ?? "", port, password));
        if (!InviteCode.TryParse(code, out _, out error)) return false; // only a malformed address gets here
        if (!Clipboard.SetText(code))
        {
            error = CopyFailed;
            return false;
        }
        NetRuntime.Note("Davet kodu panoya kopyalandı.");
        error = null;
        return true;
    }

    private static bool JoinCore(out string status)
    {
        if (InstanceFinder.IsServer || InstanceFinder.IsClient)
        {
            status = BackToMenu;
            return false;
        }
        if (JoinGameMethod == null)
        {
            status = NoCodeJoin;
            return false;
        }
        if (_join != JoinPhase.Idle)
        {
            // A join is under way, or its end has not been seen yet (polled every 0.25 s).
            status = _join is JoinPhase.Loading or JoinPhase.Connecting ? Connecting : BackToMenu;
            return false;
        }
        if (!InviteCode.TryParse(Clipboard.GetText(), out var invite, out var error) || invite == null)
        {
            status = error ?? InviteCode.NotInviteError;
            return false;
        }
        if (!TryFind(out var multipass, out var tugboat, out _))
        {
            status = NoIpTransport;
            return false;
        }
        var current = multipass.ClientTransport;
        if (current != null && current.GetConnectionState(false) != LocalConnectionState.Stopped)
        {
            status = BackToMenu; // another connection is still starting or stopping
            return false;
        }

        _clientBefore = new ClientSettings(current, tugboat.GetClientAddress(), tugboat.GetPort());
        NetRuntime.PendingInvitePassword = invite.Password;
        _joinAddress = invite.Address;
        _joinPort = invite.Port;

        // The game's own join routine does the client load (loading screen, scene, player data, "game loaded"); a bare
        // connection leaves this player half loaded: no cash, no name, and the pause menu's Quit refuses. So the
        // routine is started here and JoinStartGuard points its connection start at Tugboat and the invite's address.
        if (_joinHooked && Singleton<LoadManager>.InstanceExists)
        {
            _join = JoinPhase.Loading;
            _joinAskedMs = Environment.TickCount64;
            JoinGameMethod.Invoke(Singleton<LoadManager>.Instance, new object[] { invite.Address });
            if (_join == JoinPhase.Idle)
            {
                // The game refused at once (JoinRoutineLeft ran inside the call).
                status = Unreachable;
                return false;
            }
        }
        else
        {
            // Set before the changes below: if one throws, JoinFromClipboard's catch sees a join under way and EndJoin
            // puts the client transport back as found.
            _join = JoinPhase.Connecting;
            AimTugboat(multipass, tugboat);
            var client = InstanceFinder.ClientManager;
            if (client == null || !client.StartConnection())
            {
                EndJoin();
                NetRuntime.Note(Unreachable);
                status = Unreachable;
                return false;
            }
        }
        NetRuntime.Note($"{Connecting} ({NetRuntime.Clean(invite.Address)}:{PortText(invite.Port)})");
        status = Connecting;
        return true;
    }

    /// <summary>
    /// LeaveGuard calls this when the game goes back to the menu: a join still waiting for the game's routine to
    /// start its connection is over, so no later connection start is taken for it.
    /// </summary>
    internal static void JoinRoutineLeft()
    {
        if (_join != JoinPhase.Loading) return;
        JoinStatus = Unreachable;
        NetRuntime.Note(Unreachable);
        EndJoin();
    }

    /// <summary>
    /// NetRuntime calls this when the host has accepted this guest (invite password checked, first Welcome). On a
    /// join by invite code the game's routine still waits for a Steam reply that a host reached by IP never sends,
    /// so the wait is ended here; the host's own acceptance is what stands in for it. Does nothing on other joins.
    /// </summary>
    internal static void HostAccepted()
    {
        if (_join is not (JoinPhase.Connecting or JoinPhase.Connected)) return;
        try
        {
            // The Steam authenticator type exists only in the Steam build, so its event is found by name.
            var auth = InstanceFinder.ServerManager?.GetAuthenticator();
            if (auth == null) return;
            IntPtr klass = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_get_class(auth.Pointer);
            IntPtr field = Il2CppInterop.Runtime.IL2CPP.GetIl2CppField(klass, "OnLocalAuthenticationResult");
            if (field == IntPtr.Zero) return;
            int offset = (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(field);
            IntPtr waiting = System.Runtime.InteropServices.Marshal.ReadIntPtr(auth.Pointer + offset);
            if (waiting != IntPtr.Zero) new Il2CppSystem.Action<bool>(waiting).Invoke(true);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP ile katılma (yükleme)", e);
        }
    }

    private static void AimTugboat(MultipassTransport multipass, TugboatTransport tugboat)
    {
        multipass.SetClientTransport(tugboat);
        tugboat.SetClientAddress(_joinAddress ?? "");
        tugboat.SetPort(_joinPort);
    }

    private static void PollJoin()
    {
        if (_join == JoinPhase.Loading)
        {
            // The game's routine has not started the connection yet. If it never does (it gave up and showed its own
            // message), the join is over.
            if (Environment.TickCount64 - _joinAskedMs < LoadingTimeoutMs) return;
            JoinStatus = Unreachable;
            NetRuntime.Note(Unreachable);
            EndJoin();
            return;
        }
        LocalConnectionState state;
        try
        {
            if (!TryFind(out _, out var tugboat, out _))
            {
                // The transport is gone, so this join is over; the password must not wait for another host.
                if (_join == JoinPhase.Connecting) JoinStatus = Unreachable;
                EndJoin();
                return;
            }
            state = tugboat.GetConnectionState(false);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP bağlantısı durumu", e);
            NetRuntime.PendingInvitePassword = null; // unknown outcome: never keep the password for later
            return;
        }

        if (state == LocalConnectionState.Started)
        {
            if (_join == JoinPhase.Connecting) Log.Msg("CandyNet: IP ile sunucuya bağlanıldı.");
            _join = JoinPhase.Connected;
            return;
        }
        if (state != LocalConnectionState.Stopped) return;

        if (_join == JoinPhase.Connecting)
        {
            JoinStatus = Unreachable;
            NetRuntime.Note(Unreachable);
        }
        else
        {
            JoinStatus = null;
        }
        EndJoin();
    }

    /// <summary>
    /// A prefix on FishNet's ClientManager.StartConnection (every overload). While a join by invite code waits in the
    /// game's own join routine, that routine's connection start is pointed at Tugboat and the invite's address just
    /// before it runs. At any other time it does nothing.
    /// </summary>
    private static class JoinStartGuard
    {
        public static void Apply()
        {
            var prefix = AccessTools.Method(typeof(JoinStartGuard), nameof(Prefix))
                ?? throw new MissingMethodException(nameof(JoinStartGuard), nameof(Prefix));
            int patched = 0;
            foreach (var method in typeof(ClientManager).GetMethods(System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (method.Name != nameof(ClientManager.StartConnection)) continue;
                Melon<CandyLoaderMod>.Instance.HarmonyInstance.Patch(method, prefix: new HarmonyMethod(prefix));
                patched++;
            }
            if (patched == 0) throw new MissingMethodException(nameof(ClientManager), nameof(ClientManager.StartConnection));

            // The game's start passes its own address and port down to the client transport after the prefix above
            // (seen in game: port 0), so they are set once more where Tugboat itself starts its client.
            var start = AccessTools.Method(typeof(TugboatTransport), nameof(TugboatTransport.StartConnection), new[] { typeof(bool) })
                ?? throw new MissingMethodException(nameof(TugboatTransport), nameof(TugboatTransport.StartConnection));
            var aim = AccessTools.Method(typeof(JoinStartGuard), nameof(TugboatPrefix))
                ?? throw new MissingMethodException(nameof(JoinStartGuard), nameof(TugboatPrefix));
            Melon<CandyLoaderMod>.Instance.HarmonyInstance.Patch(start, prefix: new HarmonyMethod(aim));
        }

        private static void TugboatPrefix(TugboatTransport __instance, bool __0)
        {
            if (__0 || _join != JoinPhase.Connecting || _joinAddress == null) return;
            try
            {
                __instance.SetClientAddress(_joinAddress);
                __instance.SetPort(_joinPort);
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("IP ile katılma (adres)", e);
            }
        }

        private static void Prefix()
        {
            if (_join != JoinPhase.Loading) return;
            try
            {
                if (InstanceFinder.IsServer)
                {
                    // A server runs here, so this start is a host's own client, not the join: the join is over.
                    JoinStatus = Unreachable;
                    EndJoin();
                    return;
                }
                _join = JoinPhase.Connecting;
                if (TryFind(out var multipass, out var tugboat, out _))
                    AimTugboat(multipass, tugboat);
                else
                    NetRuntime.ErrorOnce("IP ile katılma (taşıyıcı)", new InvalidOperationException("Tugboat yok"));
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("IP ile katılma kancası", e);
            }
        }
    }

    /// <summary>The join is over: the password is dropped and the client transport put back as found.</summary>
    private static void EndJoin()
    {
        _join = JoinPhase.Idle;
        _joinAddress = null;
        NetRuntime.PendingInvitePassword = null;
        var before = _clientBefore;
        _clientBefore = null;
        if (before == null) return;
        try
        {
            if (!TryFind(out var multipass, out var tugboat, out _)) return;
            var current = multipass.ClientTransport;
            // Leave it alone if the game has switched transports since, or the connection is not down.
            if (current == null || current.Pointer != tugboat.Pointer) return;
            if (tugboat.GetConnectionState(false) != LocalConnectionState.Stopped) return;
            tugboat.SetClientAddress(before.Address);
            tugboat.SetPort(before.Port);
            if (before.Transport != null) multipass.SetClientTransport(before.Transport);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("IP bağlantısını geri alma", e);
        }
    }

    /// <summary>The active transport as Multipass, and its Tugboat with its index there; false when either is missing.</summary>
    private static bool TryFind([NotNullWhen(true)] out MultipassTransport? multipass,
        [NotNullWhen(true)] out TugboatTransport? tugboat, out int index)
    {
        multipass = null;
        tugboat = null;
        index = -1;
        var found = InstanceFinder.TransportManager?.Transport?.TryCast<MultipassTransport>();
        var transports = found?._transports;
        if (found == null || transports == null) return false;
        for (int i = 0; i < transports.Count; i++)
        {
            var candidate = transports[i]?.TryCast<TugboatTransport>();
            if (candidate == null) continue;
            multipass = found;
            tugboat = candidate;
            index = i;
            return true;
        }
        return false;
    }

    /// <summary>
    /// The game's player limit, the host included; FallbackPlayerLimit when it cannot be read. HandshakeRules.ServerFull
    /// holds IP guests to it together with the platform's guests.
    /// </summary>
    internal static int PlayerLimit()
    {
        try
        {
            int limit = Lobby.PlayerLimit;
            return limit > 0 ? limit : FallbackPlayerLimit;
        }
        catch (Exception)
        {
            return FallbackPlayerLimit;
        }
    }

    /// <summary>The game's player limit less the host, so IP guests alone cannot exceed it.</summary>
    private static int MaxGuests() => Math.Max(1, PlayerLimit() - 1);

    private static string PortText(ushort port) => port.ToString(CultureInfo.InvariantCulture);
}
