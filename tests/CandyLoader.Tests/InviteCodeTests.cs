using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class InviteCodeTests
{
    private const string NotInvite = "Panodaki metin bir davet kodu değil.";
    private const string Ipv6 = "IPv6 adresleri desteklenmiyor; IPv4 adresi ya da alan adı kullan.";

    [Theory]
    [InlineData("CANDY:100.64.12.7:27777:483921", "100.64.12.7", 27777, "483921")]
    [InlineData("  candy:abc.ply.gg:41234:000123\r\n", "abc.ply.gg", 41234, "000123")]
    [InlineData("Candy:my-host.example:65535:123456", "my-host.example", 65535, "123456")]
    [InlineData("CANDY:1.2.3.4:1:000000", "1.2.3.4", 1, "000000")]
    public void Parses_valid_codes(string text, string addr, int port, string pw)
    {
        Assert.True(InviteCode.TryParse(text, out var invite, out var error));
        Assert.Null(error);
        Assert.NotNull(invite);
        Assert.Equal(addr, invite!.Address);
        Assert.Equal(port, invite.Port);
        Assert.Equal(pw, invite.Password);
    }

    [Theory]
    [InlineData("CANDY:::1:27777:483921", Ipv6)]
    [InlineData("CANDY:2001:db8::1:27777:483921", Ipv6)]
    [InlineData("CANDY:1.2.3.4:0:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4:70000:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4:27777:48392", NotInvite)]
    [InlineData("CANDY:1.2.3.4:27777:4839211", NotInvite)]
    [InlineData("CANDY:1.2.3.4:27777:48392a", NotInvite)]
    [InlineData("CANDY:1.2.3.4:27777:٤٨٣٩٢١", NotInvite)]
    [InlineData("CANDY:1.2.3.4:+8080:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4:-1:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4:80 80:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4::483921", NotInvite)]
    [InlineData("CANDY::27777:483921", NotInvite)]
    [InlineData("CANDY:bad_host:27777:483921", NotInvite)]
    [InlineData("CANDY:ex ample.com:27777:483921", NotInvite)]
    [InlineData("CANDY:1.2.3.4:27777", NotInvite)]
    [InlineData("CANDY:", NotInvite)]
    [InlineData("XCANDY:1.2.3.4:27777:483921", NotInvite)]
    [InlineData("https://example.com", NotInvite)]
    [InlineData("   ", NotInvite)]
    [InlineData("", NotInvite)]
    [InlineData(null, NotInvite)]
    public void Rejects_bad_codes_with_exact_message(string? text, string error)
    {
        Assert.False(InviteCode.TryParse(text, out var invite, out var actual));
        Assert.Null(invite);
        Assert.Equal(error, actual);
    }

    [Fact] public void Format_then_parse_round_trips()
    {
        var original = new Invite("100.64.12.7", 27777, "004821");
        var text = InviteCode.Format(original);
        Assert.Equal("CANDY:100.64.12.7:27777:004821", text);
        Assert.True(InviteCode.TryParse(text, out var parsed, out var error));
        Assert.Null(error);
        Assert.Equal(original, parsed);
    }
}
