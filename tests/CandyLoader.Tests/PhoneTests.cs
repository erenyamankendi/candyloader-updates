using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class PhoneTests
{
    [Fact]
    public void LedgerCountsFromTheHousesSide()
    {
        var book = new HouseLedger();
        book.Add("a", 500, 250);
        book.Add("b", 100, 140);
        Assert.Equal(210, book.Net);
        Assert.Equal(new HouseLedger.Round("b", 100, -40), book.Recent[0]);
        Assert.Equal(new HouseLedger.Round("a", 500, 250), book.Recent[1]);
    }

    [Fact]
    public void LedgerKeepsFiveRoundsButTheWholeNet()
    {
        var book = new HouseLedger();
        for (int i = 1; i <= 8; i++) book.Add("x", i, 0);
        Assert.Equal(HouseLedger.Kept, book.Recent.Count);
        Assert.Equal(8, book.Recent[0].Stake);
        Assert.Equal(36, book.Net);
        int revision = book.Revision;
        book.Reset();
        Assert.Empty(book.Recent);
        Assert.Equal(0, book.Net);
        Assert.True(book.Revision > revision);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, -1)]
    public void LedgerIgnoresNonsense(int stake, int payout)
    {
        var book = new HouseLedger();
        book.Add("x", stake, payout);
        Assert.Empty(book.Recent);
    }

    [Theory]
    [InlineData(0, "1 dk'dan az")] [InlineData(59, "1 dk'dan az")] [InlineData(60, "1 dk")] [InlineData(3600, "1 sa")]
    [InlineData(24000, "6 sa 40 dk")] [InlineData(90000, "25 sa")]
    public void SpansReadTurkish(long seconds, string text) => Assert.Equal(text, PhoneText.Span(seconds));

    [Theory]
    [InlineData(1, "1 dk kaldı")] [InlineData(3541, "1 sa kaldı")] [InlineData(3540, "59 dk kaldı")] [InlineData(86399, "1 gün kaldı")]
    [InlineData(86340, "23 sa kaldı")] [InlineData(-5, "1 dk kaldı")]
    public void WhatIsLeftReadsTurkish(int seconds, string text)
    {
        var now = new DateTime(2026, 12, 23, 1, 0, 0);
        Assert.Equal(text, PhoneText.Left(now.AddSeconds(seconds), now));
        Assert.Equal("Süresiz", PhoneText.Left(null, now));
    }

    [Fact]
    public void DaysReadTurkish()
    {
        var now = new DateTime(2026, 12, 23, 0, 5, 0);
        Assert.Equal("Bugün 00.01", PhoneText.When(now.AddMinutes(-4), now));
        Assert.Equal("Dün 23.59", PhoneText.When(now.AddMinutes(-6), now));
        Assert.Equal("20 Ara 19.30", PhoneText.When(new DateTime(2026, 12, 20, 19, 30, 0), now));
        Assert.Equal("20 Ara 2026", PhoneText.Date(new DateTime(2026, 12, 20)));
    }

    [Fact]
    public void NumbersReadTurkish()
    {
        Assert.Equal("1.000.000 $", PhoneText.Money(1_000_000));
        Assert.Equal("+245 $", PhoneText.Net(245));
        Assert.Equal("−40 $", PhoneText.Net(-40));
        Assert.Equal("0 $", PhoneText.Net(0));
        Assert.Equal("20×", PhoneText.Times(0));
        Assert.Equal("1,4×", PhoneText.Times(3));
        Assert.Equal("", PhoneText.Times(13));
        Assert.Equal("%22,5586", PhoneText.Percent(22.55859));
        Assert.Equal("%5,00", PhoneText.Percent(5));
        Assert.Equal("04.05  Perşembe", PhoneText.Clock(405, 3));
        Assert.Equal("18.00  ", PhoneText.Clock(1800, 9));
        Assert.Equal("abc…", PhoneText.Shorten("abcdef", 4));
    }

    [Fact]
    public void BoardTextsAreTranslatedAndOthersPass()
    {
        Assert.Equal("Bunu yapma yetkin yok.", PhoneText.Plinko("Declined: You do not have permission."));
        Assert.Equal(PlinkoNet.OddsChanged, PhoneText.Plinko(PlinkoNet.OddsChanged));
    }
}
