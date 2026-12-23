using CandyLoader.Logic.Net;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppFishNet.Connection;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Variables;

namespace CandyLoader.Net;

/// <summary>
/// Carries CandyNet chunks over the game's VariableDatabase string RPCs: guest to host through SendValue, host to
/// one guest through ReceiveValue. Variables named with the candynet prefix never reach the game's own code.
/// The patches run on the main thread, inside FishNet's message handling; they must never throw.
/// </summary>
internal static class GameChannel
{
    /// <summary>
    /// False until NetRuntime's first frame; then false while NetSettings.TestJoinOnly is set or when the patches below
    /// are not all in place (PatchesInPlace). While false the game's own code handles every name.
    /// </summary>
    public static bool Enabled;

    /// <summary>Host side: (sender client id, chunk).</summary>
    public static Action<int, string>? OnServerChunk;

    /// <summary>Guest side: a chunk from the host.</summary>
    public static Action<string>? OnClientChunk;

    // The SendValue RPC serializes its NetworkConnection argument, so the real sender is only known to the reader.
    [ThreadStatic] private static NetworkConnection? _sender;

    // In the shipped game (0.4.8f8 Game Pass and 0.4.8f10 Steam) the linker folded the public ReceiveValue wrapper
    // and RpcLogic___SendValue into one native function, so the SendValue patch below also sees every call the host
    // makes to ReceiveValue. While this is set, that patch lets the call through to the game's code, which sends it.
    [ThreadStatic] private static bool _sendingToClient;

    /// <summary>Diagnostic line, only while NetSettings.Trace is set. Sizes and flags only: chunks can carry the invite password.</summary>
    private static void Trace(string text)
    {
        if (!NetSettings.Trace) return;
        try { MelonLoader.Melon<CandyLoaderMod>.Logger.Msg("CandyNet iz: " + text); }
        catch (Exception) { }
    }

    public static void SendToServer(string chunk)
    {
        try
        {
            if (NetSettings.Trace) Trace($"SendToServer len={chunk?.Length ?? -1} db={NetworkSingleton<VariableDatabase>.InstanceExists}");
            if (!NetworkSingleton<VariableDatabase>.InstanceExists)
                return;
            NetworkSingleton<VariableDatabase>.Instance.SendValue(null, Envelope.VariableName, chunk);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("sunucuya gönderme", e);
        }
    }

    public static void SendToClient(int clientId, string chunk)
    {
        try
        {
            var clients = InstanceFinder.ServerManager?.Clients;
            if (NetSettings.Trace) Trace($"SendToClient id={clientId} len={chunk?.Length ?? -1} clients={(clients == null ? -1 : clients.Count)} has={(clients != null && clients.ContainsKey(clientId))} db={NetworkSingleton<VariableDatabase>.InstanceExists}");
            if (clients == null || !clients.ContainsKey(clientId) || !NetworkSingleton<VariableDatabase>.InstanceExists)
                return;
            var conn = clients[clientId];
            if (conn == null)
                return; // with no target the game would send the chunk to every player, and a Welcome holds a member key
            _sendingToClient = true;
            NetworkSingleton<VariableDatabase>.Instance.ReceiveValue(conn, Envelope.VariableName, chunk);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("misafire gönderme", e);
        }
        finally
        {
            _sendingToClient = false;
        }
    }

    /// <summary>
    /// Whether the three VariableDatabase prefixes below are in place (MelonLoader applies them before
    /// OnInitializeMelon). missing lists the methods without ours, comma-separated. May throw; the caller guards.
    /// </summary>
    internal static bool PatchesInPlace(out string missing)
    {
        var absent = new List<string>();
        CheckPrefix(nameof(VariableDatabase.RpcReader___Server_SendValue_3895153758), typeof(ServerReaderPatch), absent);
        CheckPrefix(nameof(VariableDatabase.RpcLogic___SendValue_3895153758), typeof(SendValueLogicPatch), absent);
        CheckPrefix(nameof(VariableDatabase.RpcLogic___ReceiveValue_3895153758), typeof(ReceiveValueLogicPatch), absent);
        missing = string.Join(", ", absent);
        return absent.Count == 0;
    }

    private static void CheckPrefix(string method, Type patchClass, List<string> absent)
    {
        var original = AccessTools.Method(typeof(VariableDatabase), method);
        var info = original == null ? null : HarmonyLib.Harmony.GetPatchInfo(original);
        if (info == null || !info.Prefixes.Any(p => p.PatchMethod?.DeclaringType == patchClass))
            absent.Add(method);
    }

    /// <summary>
    /// Host side entry point. In the shipped game the reader does not reach RpcLogic___SendValue through a call the
    /// patch below can see (the logic is compiled into the reader), so a guest's chunk is taken here, straight from
    /// the reader's data: connection argument, name, value. Anything that is not ours is left unread for the game.
    /// </summary>
    [HarmonyPatch(typeof(VariableDatabase), nameof(VariableDatabase.RpcReader___Server_SendValue_3895153758))]
    private static class ServerReaderPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Il2CppFishNet.Serializing.PooledReader __0, NetworkConnection __2)
        {
            _sender = __2;
            if (!Enabled || __0 == null)
                return true;
            string? value;
            int start = 0;
            bool positionKnown = false;
            try
            {
                start = __0.Position;
                positionKnown = true;
                __0.ReadNetworkConnectionId(); // the RPC's own connection argument; the sender is __2, never this
                if (!Envelope.IsOurs(__0.ReadString()))
                {
                    __0.Position = start;
                    return true;
                }
                value = __0.ReadString();
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("gelen mesaj (okuyucu)", e);
                try { if (positionKnown) __0.Position = start; } catch (Exception) { }
                return true;
            }

            // Ours from here on: it must never reach the game's code, which would relay it to every player.
            try
            {
                if (NetSettings.Trace) Trace($"ServerReader ours sender={(__2 == null ? "null" : __2.ClientId.ToString())} len={value?.Length ?? -1}");
                if (__2 != null && InstanceFinder.IsServer)
                    OnServerChunk?.Invoke(__2.ClientId, value ?? "");
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("gelen mesaj (sunucu)", e);
            }
            return false; // consumed: the game's reader must not read it again
        }

        [HarmonyFinalizer]
        private static void Finalizer() => _sender = null;
    }

    [HarmonyPatch(typeof(VariableDatabase), nameof(VariableDatabase.RpcLogic___SendValue_3895153758))]
    private static class SendValueLogicPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(string __1, string __2)
        {
            if (_sendingToClient)
                return true; // our own ReceiveValue call on the host, see _sendingToClient
            if (NetSettings.Trace && Envelope.IsOurs(__1))
                Trace($"SendValueLogic ours enabled={Enabled} sender={(_sender == null ? "null" : _sender.ClientId.ToString())} server={InstanceFinder.IsServer} len={__2?.Length ?? -1}");
            if (!Enabled || !Envelope.IsOurs(__1))
                return true;
            try
            {
                var sender = _sender;
                if (sender != null && InstanceFinder.IsServer)
                    OnServerChunk?.Invoke(sender.ClientId, __2 ?? "");
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("gelen mesaj (sunucu)", e);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(VariableDatabase), nameof(VariableDatabase.RpcLogic___ReceiveValue_3895153758))]
    private static class ReceiveValueLogicPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(string __1, string __2)
        {
            if (NetSettings.Trace && Envelope.IsOurs(__1))
                Trace($"ReceiveValueLogic ours enabled={Enabled} server={InstanceFinder.IsServer} len={__2?.Length ?? -1}");
            if (!Enabled || !Envelope.IsOurs(__1))
                return true;
            try
            {
                // On the host this is its own copy of a message it sent.
                if (!InstanceFinder.IsServer)
                    OnClientChunk?.Invoke(__2 ?? "");
            }
            catch (Exception e)
            {
                NetRuntime.ErrorOnce("gelen mesaj (misafir)", e);
            }
            return false;
        }
    }
}
