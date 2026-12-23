using CandyLoader.Logic;
using Xunit;

public class ClockTextTests
{
    [Theory]
    [InlineData(1830, "18:30")] [InlineData(600, "06:00")] [InlineData(0, "00:00")] [InlineData(2359, "23:59")] [InlineData(5, "00:05")]
    public void Format_writes_game_time_as_hh_mm(int time, string expected) =>
        Assert.Equal(expected, ClockText.Format(time));
}
