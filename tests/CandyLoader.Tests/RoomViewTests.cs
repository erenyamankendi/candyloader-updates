using CandyLoader.Logic.Net;
using Xunit;

namespace CandyLoader.Tests;

public class RoomViewTests
{
    private readonly RoomView _view = new();
    private NoticeBody? Get<T>(string name, T body) => _view.Apply(new EventBody { Module = RoomNet.Id, Name = name, Data = Json.Write(body) });
    private static PeoplePage People(int page, int pages, params string[] ids) =>
        new() { Page = page, Pages = pages, Owner = "Yaman", Items = ids.Select(i => new PersonItem { Id = i, Name = i }).ToList() };

    [Fact]
    public void A_warning_is_told_once_and_stays_until_confirmed()
    {
        var w = new WarningBody { Id = "w1", Reason = "Kaba konuşma", By = "Yaman" };
        var told = Get(RoomNet.Warning, w);
        Assert.Equal(("Uyarı aldın", "Kaba konuşma"), (told!.Title, told.Text));
        Assert.Null(Get(RoomNet.Warning, w));
        Assert.Equal("w1", _view.Warning!.Id);
        _view.Confirmed("other"); Assert.NotNull(_view.Warning);
        _view.Confirmed("w1"); Assert.Null(_view.Warning);
    }

    [Fact]
    public void A_list_appears_only_when_all_its_pages_are_there()
    {
        Get(RoomNet.People, People(0, 1, "a"));
        Assert.Equal(new[] { "a" }, _view.People.Select(p => p.Id));
        Get(RoomNet.People, People(0, 2, "b"));
        Assert.Equal(new[] { "a" }, _view.People.Select(p => p.Id));
        Get(RoomNet.People, People(1, 2, "c"));
        Assert.Equal(new[] { "b", "c" }, _view.People.Select(p => p.Id));
        Assert.Equal("Yaman", _view.Owner);
        Get(RoomNet.People, People(1, 2, "x"));
        Assert.Equal(2, _view.People.Count);
        _view.ClearLists();
        Assert.Empty(_view.People);
    }

    [Theory]
    [InlineData("null")] [InlineData("{x")] [InlineData("{\"Pages\":1,\"Items\":null}")] [InlineData("{\"Pages\":1,\"Items\":[null]}")]
    [InlineData("{\"Pages\":99999,\"Items\":[]}")] [InlineData("{\"Pages\":1,\"Items\":[{\"Id\":null}]}")]
    public void A_broken_list_changes_nothing(string data)
    {
        Get(RoomNet.People, People(0, 1, "a"));
        foreach (string name in new[] { RoomNet.People, RoomNet.Bans, RoomNet.Warning, RoomNet.Notice, RoomNet.Leaving, "new" })
            Assert.Null(_view.Apply(new EventBody { Module = RoomNet.Id, Name = name, Data = data }));
        Assert.Single(_view.People);
        Assert.Null(_view.Warning);
    }

    [Fact]
    public void Notices_and_goodbyes_are_told_and_other_modules_are_not_ours()
    {
        Assert.Equal("Gelin", Get(RoomNet.Notice, new NoticeBody { Title = "Oda duyurusu", Text = "Gelin" })!.Text);
        Assert.Equal("Yasaklandın", Get(RoomNet.Leaving, new NoticeBody { Title = "Yasaklandın", Text = "x" })!.Title);
        Assert.Null(_view.Apply(new EventBody { Module = "plinko", Name = RoomNet.Notice, Data = "{\"Text\":\"x\"}" }));
    }
}
