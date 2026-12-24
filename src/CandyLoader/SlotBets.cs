using CandyLoader.Logic;
using CandyLoader.Modules;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.Casino;
using Il2CppScheduleOne.Money;
using MelonLoader;

namespace CandyLoader;

internal static class SlotBets
{
    /// <summary>The game's own bet list, captured once before we ever replace it.</summary>
    public static int[]? GameDefaults;

    /// <summary>The list the machines use right now: the synced value, or the game's own list.</summary>
    public static int[] ActiveList() => SlotModule.CurrentList();

    /// <summary>ApplyToAllMachines that never throws; failures are logged.</summary>
    public static void TryApplyToAllMachines()
    {
        try
        {
            ApplyToAllMachines();
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Error("Slot makineleri güncellenemedi: " + e);
        }
    }

    public static void ApplyToAllMachines()
    {
        if (GameDefaults == null)
            return;

        // The amount getter is derived from the static list, so read old amounts before swapping.
        Il2CppStructArray<int>? previous = SlotMachine.BetAmounts;
        int[] list = ActiveList();
        // includeInactive: the static list changes for every machine, so inactive ones must be re-indexed too.
        var machines = UnityEngine.Object.FindObjectsOfType<SlotMachine>(true);
        var oldAmounts = new int[machines.Length];
        for (int i = 0; i < machines.Length; i++)
        {
            try
            {
                oldAmounts[i] = OldAmount(machines[i], previous);
            }
            catch (Exception e)
            {
                oldAmounts[i] = -1;
                Melon<CandyLoaderMod>.Logger.Error("Slot makinesinin eski bahsi okunamadı: " + e);
            }
        }

        SlotMachine.BetAmounts = new Il2CppStructArray<int>(list);

        for (int i = 0; i < machines.Length; i++)
        {
            try
            {
                ApplyTo(machines[i], list, oldAmounts[i]);
            }
            catch (Exception e)
            {
                Melon<CandyLoaderMod>.Logger.Error("Slot makinesi güncellenemedi: " + e);
            }
        }

        LogApplied(machines.Length);
    }

    /// <summary>Reads the list back from the game, so the log shows what the machines really use.</summary>
    private static void LogApplied(int machineCount)
    {
        try
        {
            var applied = SlotMachine.BetAmounts;
            var values = new List<int>();
            if (applied != null)
                for (int i = 0; i < applied.Length; i++) values.Add(applied[i]);
            Melon<CandyLoaderMod>.Logger.Msg($"Slot bahis listesi uygulandı ({machineCount} makine): {string.Join(", ", values)}");
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Warning("Uygulanan liste okunamadı: " + e.GetType().Name);
        }
    }

    internal static int OldAmount(SlotMachine machine, Il2CppStructArray<int>? previous)
    {
        if (machine == null || previous == null)
            return -1;
        int idx = machine.currentBetIndex;
        return idx >= 0 && idx < previous.Length ? previous[idx] : -1;
    }

    internal static void ApplyTo(SlotMachine machine, int[] list, int oldAmount)
    {
        if (machine == null || list.Length == 0)
            return;

        int index = Array.IndexOf(list, oldAmount);
        if (index < 0)
            index = BetLadder.NearestIndex(list, oldAmount < 0 ? list[0] : oldAmount);

        machine.currentBetIndex = index;
        if (machine.BetAmountLabel != null)
        {
            FitLabel(machine.BetAmountLabel);
            machine.BetAmountLabel.text = MoneyManager.FormatAmount(list[index], false, false);
        }
    }

    /// <summary>
    /// The machine's amount box is sized for the game's small bets; "$500,000" wrapped onto two lines.
    /// Keep it on one line and let it shrink to fit; short amounts stay at the original size.
    /// </summary>
    private static void FitLabel(Il2CppTMPro.TextMeshPro label)
    {
        try
        {
            if (!label.enableAutoSizing)
            {
                float original = label.fontSize;
                label.fontSizeMax = original;
                label.fontSizeMin = original * 0.35f;
                label.enableAutoSizing = true;
            }
            label.enableWordWrapping = false;
        }
        catch (Exception e)
        {
            if (_fitErrorLogged) return;
            _fitErrorLogged = true;
            Melon<CandyLoaderMod>.Logger.Warning("Bahis yazısı sığdırılamadı: " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static bool _fitErrorLogged;
}

[HarmonyPatch(typeof(SlotMachine), nameof(SlotMachine.Awake))]
internal static class SlotMachineAwakePatch
{
    [HarmonyPrefix]
    private static void Prefix()
    {
        try
        {
            if (SlotBets.GameDefaults == null)
            {
                Il2CppStructArray<int>? current = SlotMachine.BetAmounts;
                if (current == null)
                {
                    Melon<CandyLoaderMod>.Logger.Warning("SlotMachine.BetAmounts boş, varsayılan liste yakalanamadı.");
                    return;
                }

                SlotBets.GameDefaults = current.ToArray();
                Melon<CandyLoaderMod>.Logger.Msg("Oyunun slot bahis listesi: " + string.Join(", ", SlotBets.GameDefaults));
            }

            int[] defaults = SlotBets.GameDefaults;
            if (BetSettings.Lowest == 0 && defaults.Length > 0)
            {
                // Seed the panel with the game's values. Setting a preference entry marks it dirty, so
                // MelonLoader may write these defaults to the cfg on quit; harmless, UseCustom stays false.
                BetSettings.Lowest = defaults[0];
                BetSettings.Highest = defaults[defaults.Length - 1];
            }

            SlotMachine.BetAmounts = new Il2CppStructArray<int>(SlotBets.ActiveList());
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Error("SlotMachine.Awake prefix hatası: " + e);
        }
    }

    [HarmonyPostfix]
    private static void Postfix(SlotMachine __instance)
    {
        try
        {
            if (SlotBets.GameDefaults == null)
                return;
            // Fresh machine: its amount is whatever its index maps to in the list assigned by the prefix.
            int[] list = SlotBets.ActiveList();
            // In case the game's own Awake assigned BetAmounts after our prefix.
            SlotMachine.BetAmounts = new Il2CppStructArray<int>(list);
            int idx = __instance.currentBetIndex;
            int old = idx >= 0 && idx < list.Length ? list[idx] : -1;
            SlotBets.ApplyTo(__instance, list, old);
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Error("SlotMachine.Awake postfix hatası: " + e);
        }
    }
}
