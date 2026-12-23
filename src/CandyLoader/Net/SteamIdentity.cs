using CandyLoader.Access.Domain;
using Il2CppFishNet;
using MelonLoader;
using MultipassTransport = Il2CppFishNet.Transporting.Multipass.Multipass;

namespace CandyLoader.Net;

/// <summary>
/// Which Steam account a connection belongs to, as the game's Steam transport itself knows it; nothing the player says
/// is asked. The number is never shown or logged.
/// </summary>
internal static class SteamIdentity
{
    private const string SteamTransport = "FishySteamworks.FishySteamworks";
    private static readonly HashSet<bool> Told = new();

    /// <summary>"steam:" and the account, or null when this connection did not come through Steam or cannot be told.</summary>
    public static string? Of(int clientId)
    {
        try
        {
            return Read(clientId); // apart: a missing interop type then fails inside this try
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("Steam hesabı", e);
            return null;
        }
    }

    private static string? Read(int clientId)
    {
        var multipass = InstanceFinder.TransportManager?.Transport?.TryCast<MultipassTransport>();
        var transports = multipass?._transports;
        // FishNet's number is not the transport's own: without the translation this would name somebody else.
        if (multipass == null || transports == null || !multipass.GetTransportIdData(clientId, out var data)) return null;
        if (data.TransportIndex < 0 || data.TransportIndex >= transports.Count) return null;
        var transport = transports[data.TransportIndex];
        // By name: the Xbox edition has no such type.
        if (transport == null || transport.GetIl2CppType().FullName != SteamTransport) return null;
        string? address = transport.GetConnectionAddress(data.TransportId);
        bool known = RoomRules.IsSteamId(address);
        if (Told.Add(known)) Melon<CandyLoaderMod>.Logger.Msg(known ? "CandyNet: Steam hesabı okundu." : "CandyNet: Steam hesabı okunamadı.");
        return known ? "steam:" + address : null;
    }
}
