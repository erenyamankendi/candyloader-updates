using Il2CppScheduleOne.Casino;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.PlayerScripts;
using MelonLoader;
using UnityEngine;

namespace CandyLoader;

/// <summary>Test helper: puts the local player in front of a slot machine, facing its buttons.</summary>
internal static class SlotTravel
{
    private const float StandOff = 1.3f;

    /// <summary>Returns a Turkish status line for the panel. Never throws.</summary>
    public static string GoToSlotMachine(out bool isError)
    {
        isError = true;
        try
        {
            if (!PlayerSingleton<PlayerMovement>.InstanceExists)
                return "Bir kayıt yüklenince buradan slot makinesine gidilebilir.";

            var machines = UnityEngine.Object.FindObjectsOfType<SlotMachine>(false);
            if (machines.Length == 0)
                return "Oyunda slot makinesi bulunamadı.";

            SlotMachine machine = machines[0];
            foreach (var m in machines)
                if (string.CompareOrdinal(m.name, machine.name) < 0) machine = m;

            Vector3 basePos = machine.transform.position;
            // The side with the bet buttons is the front.
            Vector3 front = machine.UpButton != null ? machine.UpButton.transform.position - basePos : machine.transform.forward;
            front.y = 0f;
            if (front.sqrMagnitude < 0.0001f) front = machine.transform.forward;
            front.Normalize();

            Vector3 target = basePos + front * StandOff + Vector3.up * 0.2f;
            Quaternion facing = Quaternion.LookRotation(-front, Vector3.up);
            PlayerSingleton<PlayerMovement>.Instance.Teleport(target, facing, true);

            Melon<CandyLoaderMod>.Logger.Msg(
                $"Slot makinesine gidildi: {machine.name} @ {basePos}, makinedeki bahis {machine.currentBetAmount}");
            isError = false;
            return "Slot makinesinin önüne gelindi.";
        }
        catch (Exception e)
        {
            Melon<CandyLoaderMod>.Logger.Error("Slot makinesine gidilemedi: " + e);
            return "Slot makinesine gidilemedi, ayrıntı günlükte.";
        }
    }
}
