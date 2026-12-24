namespace CandyLoader.Logic;

/// <summary>
/// The game allows "10,000 minus what was deposited this week" at an ATM; both numbers are compiled into its code, so
/// the only thing a mod can change is the weekly total it subtracts.
/// </summary>
public static class DepositRule
{
    /// <summary>Weekly total the ATM screen reads while the limit is lifted. Beyond any cash the game can hold (1 billion).</summary>
    public const float LiftedTotal = -2_000_000_000f;

    /// <summary>In your own game always; as a guest only where the host runs CandyLoader too.</summary>
    public static bool Lifted(bool guest, bool joinedModdedHost) => !guest || joinedModdedHost;
}
