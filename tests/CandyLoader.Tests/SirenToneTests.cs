using CandyLoader.Logic;
using Xunit;

namespace CandyLoader.Tests;

public class SirenToneTests
{
    [Fact]
    public void The_siren_is_short_even_and_starts_and_ends_silently()
    {
        float[] s = SirenTone.Make();
        Assert.Equal((int)(SirenTone.Rate * SirenTone.Seconds), s.Length);
        Assert.All(s, v => Assert.True(float.IsFinite(v) && MathF.Abs(v) <= .851f));
        Assert.True(MathF.Abs(s[0]) < .01f && MathF.Abs(s[^1]) < .01f);
        Assert.True(s.Skip(SirenTone.Rate / 2).Take(SirenTone.Rate).Max() > .4f);
        Assert.True(MathF.Abs(s.Average()) < .01f);
    }
}
