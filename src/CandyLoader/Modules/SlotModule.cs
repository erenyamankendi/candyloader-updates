using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Casino;
using MelonLoader;

namespace CandyLoader.Modules;

/// <summary>The slot module on CandyNet: the synced slot.bets list and the machines that use it.</summary>
internal static class SlotModule
{
    private const string NotAllowed = "Bunu değiştirme yetkin yok.";
    private const string NotNow = "Bunu şimdi değiştiremezsin.";
    private const string NoDefaults = "Oyunun bahis listesi henüz okunmadı.";
    private const string SendFailed = "İstek gönderilemedi.";

    private static readonly int[] FallbackList = { 5, 10, 25, 50, 100 };
    private static readonly HashSet<string> LoggedErrors = new();
    private static bool _fallbackWarned;
    private static bool _initialized;

    // Host or single player: the world's current list, kept from StateApplied. Null until the world value arrives.
    private static int[]? _worldList;

    // Guest: raw SetBetIndex values that were clamped against the old list, by machine instance id.
    private static readonly Dictionary<int, int> PendingIndex = new();

    // Guest requests
    private static bool _sending;
    private static string? _sendError;
    private static long _pendingReq;

    /// <summary>One of "İstek gönderildi.", "Uygulandı." or "Reddedildi: {error}"; null before any request.</summary>
    public static string? LastRequestStatus { get; private set; }

    /// <summary>True when LastRequestStatus is a refusal; the panel colours on this, never on the text.</summary>
    public static bool LastRequestFailed { get; private set; }

    /// <summary>
    /// The module as this copy carries it. Its default (used for a world without slot.bets) is the user's own
    /// [CandyLoader] range when set and valid, otherwise the game's list. Only the host's own default is worth a
    /// fallback warning; a guest calls this just for the module versions.
    /// </summary>
    public static ModuleSpec Spec(bool buildingHostDefault = false) =>
        SlotNet.Module(DefaultValue(buildingHostDefault), () => SlotBets.GameDefaults);

    private static string DefaultValue(bool warn)
    {
        if (BetSettings.UseCustom && BetLadder.Validate(BetSettings.Lowest, BetSettings.Highest) == null)
            return SlotNet.Encode(BetSettings.Lowest, BetSettings.Highest);

        int[]? defaults = SlotBets.GameDefaults;
        if (defaults != null && defaults.Length > 0)
            return SlotNet.EncodeList(defaults);

        if (warn && !_fallbackWarned)
        {
            _fallbackWarned = true;
            Melon<CandyLoaderMod>.Logger.Warning(
                "Oyunun slot bahis listesi henüz okunmadı (GameDefaults hâlâ null); varsayılan olarak 5, 10, 25, 50, 100 kullanılıyor.");
        }
        return SlotNet.EncodeList(FallbackList);
    }

    /// <summary>Subscribes to NetRuntime. Called once, before NetRuntime.Init.</summary>
    public static void Init()
    {
        if (_initialized) return;
        _initialized = true;
        NetRuntime.StateApplied += OnStateApplied;
        NetRuntime.Vanilla += OnVanilla;
        NetRuntime.RequestDone += OnRequestDone;
    }

    // ---- what the machines use ----

    /// <summary>Host or single player: the world value. Joined guest: the host's value. Otherwise the game's list.</summary>
    public static int[] CurrentList()
    {
        try
        {
            if (NetRuntime.Host != null && _worldList != null)
                return _worldList;

            var client = NetRuntime.Client;
            if (NetRuntime.Host == null && client != null && client.Phase == ClientPhase.Joined)
            {
                string? raw = client.StateValue(SlotNet.Key);
                if (raw != null && SlotNet.TryDecode(raw, out var v) && v != null)
                    return v.List;
            }
        }
        catch (Exception e)
        {
            ErrorOnce("CurrentList", e);
        }
        return SlotBets.GameDefaults ?? Array.Empty<int>();
    }

    /// <summary>True when this player may change the list: in their own game, or when the host allows it.</summary>
    public static bool CanEdit => NetRuntime.Can(SlotNet.FeatureEditBets);

    /// <summary>True when this copy is a guest in somebody else's game.</summary>
    public static bool IsGuest => NetRuntime.IsGuest;

    // ---- changing it ----

    /// <summary>What a change did; Failed comes with a Turkish error. A guest's result arrives later (Requested).</summary>
    public static SlotChange Apply(int lowest, int highest, out string? error)
    {
        string? invalid = BetLadder.Validate(lowest, highest);
        if (invalid != null)
        {
            error = invalid;
            return SlotChange.Failed;
        }
        return Change(SlotNet.Encode(lowest, highest), () => BetSettings.Save(lowest, highest), out error);
    }

    public static SlotChange ResetToGame(out string? error)
    {
        int[]? defaults = SlotBets.GameDefaults;
        if (defaults == null || defaults.Length == 0)
        {
            error = NoDefaults;
            return SlotChange.Failed;
        }
        return Change(SlotNet.EncodeList(defaults), () => { BetSettings.ResetToGame(); return null; }, out error);
    }

    private static SlotChange Change(string value, Func<string?> saveDefault, out string? error)
    {
        error = null;
        var client = NetRuntime.Client;
        if (NetRuntime.Host != null || client == null)
        {
            // Host or single player. Without a session (nothing loaded yet) only the default for new worlds changes.
            var outcome = NetRuntime.HostSet(SlotNet.Key, value, out error);
            if (outcome == HostSetOutcome.Refused) return SlotChange.Failed; // the saved default is left alone too
            error = saveDefault();
            if (error != null) return SlotChange.Failed;
            return outcome switch
            {
                HostSetOutcome.Applied => SlotChange.Applied,
                HostSetOutcome.SessionOnly => SlotChange.SessionOnly,
                HostSetOutcome.Unchanged => SlotChange.Unchanged,
                _ => SlotChange.DefaultOnly,
            };
        }

        if (client.Phase != ClientPhase.Joined) { error = NotNow; return SlotChange.Failed; }
        if (!client.Can(SlotNet.FeatureEditBets)) { error = NotAllowed; return SlotChange.Failed; }
        SendRequest(value);
        return SlotChange.Requested;
    }

    private static void SendRequest(string value)
    {
        _sending = true;
        _sendError = null;
        _pendingReq = 0;
        bool sent;
        long id;
        try
        {
            sent = NetRuntime.ClientRequest(SlotNet.Key, value, out id);
        }
        finally
        {
            _sending = false;
        }

        if (sent)
        {
            _pendingReq = id;
            LastRequestStatus = "İstek gönderildi.";
            LastRequestFailed = false;
        }
        else
        {
            LastRequestStatus = "Reddedildi: " + NetRuntime.Clean(_sendError ?? SendFailed);
            LastRequestFailed = true;
        }
    }

    private static void OnRequestDone(RequestFinished done)
    {
        try
        {
            if (_sending)
            {
                // Not sent: the answer came during ClientRequest itself.
                _sendError = done.Error;
                return;
            }
            if (_pendingReq == 0 || done.ReqId != _pendingReq) return;
            _pendingReq = 0;
            LastRequestStatus = done.Ok ? "Uygulandı." : "Reddedildi: " + NetRuntime.Clean(done.Error);
            LastRequestFailed = !done.Ok;
        }
        catch (Exception e)
        {
            ErrorOnce("RequestDone", e);
        }
    }

    // ---- reacting to the synced value ----

    private static void OnStateApplied(StateEntry entry)
    {
        try
        {
            if (entry.Key != SlotNet.Key) return;
            if (!SlotNet.TryDecode(entry.Value, out var v) || v == null)
            {
                ErrorOnce("bad value", new FormatException("slot.bets değeri okunamadı."));
                return;
            }

            bool host = NetRuntime.Host != null;
            if (host) _worldList = v.List;
            if (SlotBets.GameDefaults == null) return; // the machines' Awake will pick the list up

            if (host) ApplyAsHost(v.List); else ApplyAsGuest(v.List);
        }
        catch (Exception e)
        {
            ErrorOnce("StateApplied", e);
        }
    }

    private static void OnVanilla()
    {
        try
        {
            _worldList = null;
            _pendingReq = 0;
            LastRequestStatus = null; // a request still pending when the session ended will never be answered
            LastRequestFailed = false;
            PendingIndex.Clear();
            if (SlotBets.GameDefaults != null)
                SlotBets.TryApplyToAllMachines();
        }
        catch (Exception e)
        {
            ErrorOnce("Vanilla", e);
        }
    }

    private static void ApplyAsHost(int[] list)
    {
        Il2CppStructArray<int>? previous = SlotMachine.BetAmounts;
        int[] oldList = previous != null ? previous.ToArray() : list;
        SlotMachine.BetAmounts = new Il2CppStructArray<int>(list);

        var machines = UnityEngine.Object.FindObjectsOfType<SlotMachine>(true);
        foreach (var machine in machines)
        {
            try
            {
                if (machine == null) continue;
                int newIndex = SlotNet.RemapIndex(oldList, list, machine.currentBetIndex);
                SetIndexOnServer(machine, list, newIndex);
                SlotBets.ApplyTo(machine, list, list[SlotNet.GuardIndex(newIndex, list.Length)]);
            }
            catch (Exception e)
            {
                ErrorOnce("server machine", e);
            }
        }
        Melon<CandyLoaderMod>.Logger.Msg($"Slot bahis listesi uygulandı ({machines.Length} makine): {string.Join(", ", list)}");
    }

    /// <summary>
    /// The machine tells every guest; the host never writes the index of a spawned machine itself. A machine that is
    /// not network-spawned (or whose RPC throws) gets the index locally instead.
    /// </summary>
    private static void SetIndexOnServer(SlotMachine machine, int[] list, int newIndex)
    {
        bool sent = false;
        try
        {
            if (machine.IsSpawned)
            {
                machine.SetBetIndex(null, newIndex);
                sent = true;
            }
        }
        catch (Exception e)
        {
            ErrorOnce("SetBetIndex", e);
        }
        if (!sent)
            machine.currentBetIndex = SlotNet.GuardIndex(newIndex, list.Length);
    }

    /// <summary>Guest prefix: remember an index that was clamped, so the new list can restore it.</summary>
    internal static void RememberClamped(SlotMachine machine, int raw)
    {
        PendingIndex[machine.GetInstanceID()] = raw;
    }

    /// <summary>Guest prefix: a later index fit the list, so an earlier clamped one must not come back.</summary>
    internal static void ForgetClamped(SlotMachine machine)
    {
        PendingIndex.Remove(machine.GetInstanceID());
    }

    private static void ApplyAsGuest(int[] list)
    {
        SlotMachine.BetAmounts = new Il2CppStructArray<int>(list);
        var machines = UnityEngine.Object.FindObjectsOfType<SlotMachine>(true);
        foreach (var machine in machines)
        {
            try
            {
                if (machine == null) continue;
                // No remap: the host's SetBetIndex follows. Only keep the label inside the list.
                int current = machine.currentBetIndex;
                if (PendingIndex.TryGetValue(machine.GetInstanceID(), out int raw))
                    current = SlotNet.ResolvePending(raw, list.Length) ?? current;
                int index = SlotNet.GuardIndex(current, list.Length);
                machine.currentBetIndex = index;
                SlotBets.ApplyTo(machine, list, list[index]);
            }
            catch (Exception e)
            {
                ErrorOnce("guest machine", e);
            }
        }
        PendingIndex.Clear();
        Melon<CandyLoaderMod>.Logger.Msg($"Slot bahis listesi sunucudan alındı ({machines.Length} makine): {string.Join(", ", list)}");
    }

    internal static void ErrorOnce(string kind, Exception e)
    {
        if (LoggedErrors.Add(kind))
            Melon<CandyLoaderMod>.Logger.Error($"Slot modülü hatası ({kind}): {e}");
    }
}

[HarmonyPatch(typeof(SlotMachine), "RpcLogic___SetBetIndex_2681120339")]
internal static class SlotSetBetIndexPatch
{
    [HarmonyPrefix]
    private static void Prefix(SlotMachine __instance, ref int __1)
    {
        try
        {
            var amounts = SlotMachine.BetAmounts;
            if (amounts == null) return;
            int guarded = SlotNet.GuardIndex(__1, amounts.Length);
            if (!InstanceFinder.IsServer && __instance != null)
            {
                if (guarded != __1) SlotModule.RememberClamped(__instance, __1);
                else SlotModule.ForgetClamped(__instance);
            }
            __1 = guarded;
        }
        catch (Exception e)
        {
            SlotModule.ErrorOnce("SetBetIndex prefix", e);
        }
    }
}

[HarmonyPatch(typeof(SlotMachine), "RpcLogic___SendStartSpin_2681120339")]
internal static class SlotStartSpinPatch
{
    private static bool _clampLogged;

    [HarmonyPrefix]
    private static void Prefix(ref int __1)
    {
        try
        {
            if (!InstanceFinder.IsServer) return;
            int clamped = SlotNet.ClampSpin(__1, SlotModule.CurrentList());
            if (clamped == __1) return;
            if (!_clampLogged)
            {
                _clampLogged = true;
                Melon<CandyLoaderMod>.Logger.Warning($"Slot bahsi listenin dışındaydı, {__1} yerine {clamped} kullanıldı.");
            }
            __1 = clamped;
        }
        catch (Exception e)
        {
            SlotModule.ErrorOnce("SendStartSpin prefix", e);
        }
    }
}
