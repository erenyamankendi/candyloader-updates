namespace CandyLoader.Guide.Game;

/// <summary>
/// The numbers that stand only in the game's code, so they cannot be read while it runs, with the versions they were
/// checked in. Another version gets null and the guide says that it does not know. Everything else comes from the game.
/// </summary>
internal static class VerifiedNumbers
{
    /// <summary>Checked in 0.4.7f12, 0.4.8f8 and 0.4.8f10: RpcLogic___FinishCookOperation puts 10 Cocaine Base out.</summary>
    private static readonly string[] CauldronVersions = { "0.4.7", "0.4.8" };

    internal const string CauldronLiquid = "gasoline";
    internal const int CauldronLiquidCount = 1;

    internal static int? CauldronMakes(string gameVersion) =>
        CauldronVersions.Any(v => gameVersion.StartsWith(v, StringComparison.Ordinal)
            && (gameVersion.Length == v.Length || !char.IsDigit(gameVersion[v.Length]))) ? 10 : null;
}
