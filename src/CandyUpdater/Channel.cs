#nullable enable
namespace CandyUpdater;

/// <summary>Where releases are, and whose signature they need. The private half of the key is only on the owner's computer.</summary>
public static class Channel
{
    public const string Url = "https://github.com/erenyamankendi/candyloader-updates/releases/latest/download/";
    public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEl7+MVwRIwE9byFdacZ+ZrNByCkJCvcxnbUos5DN8Ib71mUcyzUqS6ObtS9h6TAdY+3mWlugM3+VX/CkvNuDB7w==";
}
