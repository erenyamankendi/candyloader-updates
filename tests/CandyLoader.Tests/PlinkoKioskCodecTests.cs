using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class PlinkoKioskCodecTests
{
    [Fact]
    public void NoKiosk_round_trips_as_null()
    {
        Assert.Equal(PlinkoNet.NoKiosk, PlinkoNet.EncodeKiosk(null));
        Assert.True(PlinkoNet.TryDecodeKiosk(PlinkoNet.NoKiosk, out var kiosk));
        Assert.Null(kiosk);
        Assert.Null(PlinkoNet.ValidateKiosk(PlinkoNet.NoKiosk));
    }

    [Fact]
    public void A_place_round_trips()
    {
        var at = new PlinkoNet.Kiosk(-1234, 56, 7890, 359);
        Assert.True(PlinkoNet.TryDecodeKiosk(PlinkoNet.EncodeKiosk(at), out var back));
        Assert.Equal(at, back);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("{\"x\":1,\"y\":2,\"z\":3}")]
    [InlineData("{\"x\":1,\"y\":2,\"z\":3,\"yaw\":360}")]
    [InlineData("{\"x\":1,\"y\":2,\"z\":3,\"yaw\":-1}")]
    [InlineData("{\"x\":10000001,\"y\":2,\"z\":3,\"yaw\":0}")]
    [InlineData("{\"x\":1.5,\"y\":2,\"z\":3,\"yaw\":0}")]
    public void Bad_values_are_refused(string value)
    {
        Assert.False(PlinkoNet.TryDecodeKiosk(value, out var kiosk));
        Assert.Null(kiosk);
        Assert.Equal(PlinkoNet.InvalidKiosk, PlinkoNet.ValidateKiosk(value));
    }

    [Fact]
    public void The_module_registers_the_kiosk_key_for_the_owner()
    {
        var spec = PlinkoNet.Spec(_ => 0, () => 0);
        var key = Assert.Single(spec.Keys, k => k.Key == PlinkoNet.KioskKey);
        Assert.Equal(PlinkoNet.NoKiosk, key.DefaultValue);
        Assert.Equal(PlinkoNet.FeatureEditKiosk, key.EditFeature);
        Assert.Null(key.Validate(key.DefaultValue));
    }
}
