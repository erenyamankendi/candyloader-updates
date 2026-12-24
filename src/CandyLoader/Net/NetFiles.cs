using CandyLoader.Logic.Net;
using MelonLoader;
using MelonLoader.Utils;

namespace CandyLoader.Net;

/// <summary>
/// CandyNet's files under UserData/CandyLoader: the host's world files and users.json, and the guest's memberships.json. These are
/// the only places member keys are written. A file that cannot be read is never overwritten.
/// </summary>
internal static class NetFiles
{
    private static string DataDir => Path.Combine(MelonEnvironment.UserDataDirectory, "CandyLoader");
    private static string MembershipsPath => Path.Combine(DataDir, "memberships.json");
    private static MelonLogger.Instance Log => Melon<CandyLoaderMod>.Logger;

    /// <summary>This game installation's users and role-feature table. It holds user keys.</summary>
    public static string UsersPath => Path.Combine(DataDir, "users.json");

    /// <summary>What the host remembers about people, and the bans. It can hold Steam accounts.</summary>
    public static string RoomPath => Path.Combine(DataDir, "room.json");
    public static string AuditPath => Path.Combine(DataDir, "audit.jsonl");

    /// <summary>The guide's goals, this player's own and, for a host, the room's.</summary>
    public static string GuidePath => Path.Combine(DataDir, "guide.json");

    public static string WorldPath(string fileName) => Path.Combine(DataDir, "worlds", fileName);

    /// <summary>ClientSession's lookup of this guest's key for a world. Any IO or parse error means no key (T5).</summary>
    public static string? MemberKeyForWorld(string worldId)
    {
        try
        {
            if (!File.Exists(MembershipsPath)) return null;
            if (!Json.TryRead<Dictionary<string, string>>(File.ReadAllText(MembershipsPath), out var map) || map == null) return null;
            return map.TryGetValue(worldId, out var key) && !string.IsNullOrEmpty(key) ? key : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>A read error leaves the file alone; a corrupt file is replaced only once it is kept aside.</summary>
    public static void SaveMemberKey(string worldId, string key)
    {
        try
        {
            Dictionary<string, string>? map = null;
            if (WorldDisk.Read(MembershipsPath) is string text && !Json.TryRead(text, out map))
            {
                if (!WorldDisk.SetAside(MembershipsPath))
                {
                    Log.Warning("CandyNet: memberships.json bozuk ve ayrılamadı; üyelik anahtarı kaydedilmedi.");
                    return;
                }
                Log.Warning("CandyNet: memberships.json bozuk; .bad olarak ayrıldı.");
            }
            map ??= new Dictionary<string, string>();
            if (map.TryGetValue(worldId, out var old) && old == key) return;
            map[worldId] = key;
            WorldSave.WriteAtomic(MembershipsPath, Json.Write(map));
        }
        catch (Exception e)
        {
            NetRuntime.ErrorOnce("üyelik dosyası", e); // IO messages carry the path, never the key
        }
    }
}
