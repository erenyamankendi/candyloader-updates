using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class GateAttemptsTests
{
    [Fact] public void Four_endings_within_ten_minutes_do_not_close()
    {
        var a = new GateAttempts();
        Assert.False(a.Record(true, 0));
        Assert.False(a.Record(true, 100));
        Assert.False(a.Record(true, 200));
        Assert.False(a.Record(true, 599));
    }

    [Fact] public void Fifth_ending_within_ten_minutes_closes()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, i * 10));
        Assert.True(a.Record(true, 500));
    }

    [Fact] public void Ten_minutes_exactly_still_counts()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, i * 150));   // 0, 150, 300, 450
        Assert.True(a.Record(true, 600));
    }

    [Fact] public void Endings_older_than_ten_minutes_fall_out()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, i));          // 0..3
        Assert.False(a.Record(true, 600.5));                                   // 0 fell out: four in the window
        Assert.False(a.Record(true, 700));                                     // 1..3 fell out too: two
        Assert.False(a.Record(true, 701));
        Assert.False(a.Record(true, 702));
        Assert.True(a.Record(true, 703));                                      // 600.5, 700..703
    }

    [Fact] public void Platform_guests_never_count()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 20; i++) Assert.False(a.Record(false, i));
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, 30 + i));
        Assert.False(a.Record(false, 40));
        Assert.True(a.Record(true, 41));
    }

    [Fact] public void Count_resets_when_the_gate_is_opened_again()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, i));
        a.Reset();
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, 10 + i));
        Assert.True(a.Record(true, 20));
    }

    [Fact] public void Count_starts_over_after_closing()
    {
        var a = new GateAttempts();
        for (int i = 0; i < 4; i++) a.Record(true, i);
        Assert.True(a.Record(true, 4));
        for (int i = 0; i < 4; i++) Assert.False(a.Record(true, 5 + i));
        Assert.True(a.Record(true, 9));
    }

    [Fact] public void Closed_note_is_the_exact_text() =>
        Assert.Equal("Çapraz oyun kapatıldı: şifresiz bağlantı denemeleri.", GateAttempts.ClosedNote);
}
