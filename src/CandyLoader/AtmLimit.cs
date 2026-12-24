using System.Globalization;
using CandyLoader.Logic;
using CandyLoader.Net;
using CandyLoader.Logic.Net;
using HarmonyLib;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.Money;
using Il2CppScheduleOne.UI;
using Il2CppTMPro;

namespace CandyLoader;

/// <summary>
/// Lifts the ATM's limits: larger amounts on its buttons (WithdrawRule), and no weekly deposit limit. Only while the ATM screen does its own sums does the weekly total read as far
/// below zero; the real total is put back right after, so it keeps counting and saves stay as the game writes them.
/// </summary>
internal static class AtmLimit
{
    internal static bool Lifted
    {
        get
        {
            try { return DepositRule.Lifted(NetRuntime.IsGuest, NetRuntime.Client?.Phase == ClientPhase.Joined); }
            catch (Exception e) { NetRuntime.ErrorOnce("bankamatik sınırı", e); return false; }
        }
    }

    /// <summary>Returns the real total to put back, or null when nothing was changed.</summary>
    internal static float? Begin()
    {
        if (!Lifted) return null;
        try
        {
            float real = ATM.WeeklyDepositSum;
            // Already lifted by an outer call; that one puts the real total back.
            if (real <= DepositRule.LiftedTotal) return null;
            ATM.WeeklyDepositSum = DepositRule.LiftedTotal;
            return real;
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("bankamatik sınırı", e);
            return null;
        }
    }

    internal static void End(float? real)
    {
        if (real == null) return;
        try { ATM.WeeklyDepositSum = real.Value; }
        catch (Exception e) { NetRuntime.ErrorOnce("bankamatik toplamı", e); }
    }

    private static int[]? _gameAmounts;
    private static IntPtr _screen;
    private static bool _large;

    /// <summary>
    /// Puts our amounts in the list the screen reads and on its buttons, or the game's own back. The list is one for
    /// all ATMs, the buttons belong to a screen: both are written when another screen opens or the rule changes.
    /// </summary>
    internal static void SetAmounts(ATMInterface screen)
    {
        try
        {
            bool large = Lifted;
            if (_screen == screen.Pointer && _large == large) return;
            _screen = screen.Pointer;
            _large = large;
            var list = ATMInterface.amounts;
            var buttons = screen.amountButtons;
            // Another number of buttons is another game version: leave it as it is.
            if (list == null || buttons == null || list.Length != WithdrawRule.Amounts.Count) return;
            _gameAmounts ??= list.ToArray();
            for (int i = 0; i < list.Length; i++) list[i] = large ? WithdrawRule.Amounts[i] : _gameAmounts[i];
            for (int i = 0; i < list.Length - 1 && i < buttons.Count; i++) // the last button says "Max"
            {
                var label = buttons[i] == null ? null : buttons[i].GetComponentInChildren<TMP_Text>(true);
                if (label == null) continue;
                if (!label.enableAutoSizing)
                {
                    label.fontSizeMax = label.fontSize;
                    label.fontSizeMin = label.fontSize / 2;
                    label.enableAutoSizing = true;
                }
                label.text = "$" + list[i].ToString("N0", CultureInfo.InvariantCulture);
            }
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("bankamatik tutarları", e);
        }
    }

    /// <summary>What may be taken out without losing any of it.</summary>
    internal static float Fit(ATMInterface screen, float amount)
    {
        try
        {
            if (screen.depositing || !Lifted || !NetworkSingleton<MoneyManager>.InstanceExists) return amount;
            return WithdrawRule.Allowed(amount, NetworkSingleton<MoneyManager>.Instance.cashBalance);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("bankamatik tutarı", e);
            return amount;
        }
    }

    /// <summary>The "x / 10,000" box; the game itself hides it when its limit is off.</summary>
    internal static void ShowBox(ATMInterface screen)
    {
        try
        {
            var box = screen.depositLimitContainer;
            if (box == null) return;
            bool show = !Lifted;
            if (box.gameObject.activeSelf != show) box.gameObject.SetActive(show);
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("bankamatik ekranı", e);
        }
    }
}

[HarmonyPatch(typeof(ATMInterface), nameof(ATMInterface.Update))]
internal static class AtmUpdatePatch
{
    [HarmonyPrefix]
    private static void Prefix(ATMInterface __instance, out float? __state)
    {
        __state = null;
        // Every ATM in town runs this each frame; only the open one matters.
        if (!__instance.IsOpen) return;
        AtmLimit.ShowBox(__instance);
        AtmLimit.SetAmounts(__instance);
        __state = AtmLimit.Begin();
    }

    // A finalizer also runs when the game's own code fails, so the real total always comes back.
    [HarmonyFinalizer]
    private static void Finalizer(float? __state) => AtmLimit.End(__state);
}

[HarmonyPatch(typeof(ATMInterface), nameof(ATMInterface.GetAmountFromIndex))]
internal static class AtmAmountPatch
{
    [HarmonyPrefix]
    private static void Prefix(out float? __state) => __state = AtmLimit.Begin();

    [HarmonyFinalizer]
    private static void Finalizer(float? __state) => AtmLimit.End(__state);
}

[HarmonyPatch(typeof(ATMInterface), nameof(ATMInterface.SetSelectedAmount))]
internal static class AtmSelectPatch
{
    [HarmonyPrefix]
    private static void Prefix(ATMInterface __instance, ref float __0, out float? __state)
    {
        __0 = AtmLimit.Fit(__instance, __0);
        __state = AtmLimit.Begin();
    }

    [HarmonyFinalizer]
    private static void Finalizer(float? __state) => AtmLimit.End(__state);
}
