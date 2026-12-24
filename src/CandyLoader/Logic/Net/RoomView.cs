#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyLoader.Logic.Net;

/// <summary>
/// What the host told this guest about the room: a warning to confirm and, for a manager, who is there and who is
/// banned. Only for screens. Host input is not trusted to be well formed; clean every text before showing it.
/// </summary>
public sealed class RoomView
{
    private const int MaxPages = 200;

    private readonly List<PersonItem> _people = new();
    private readonly List<BanItem> _bans = new();
    private int _peopleNext, _bansNext;

    public WarningBody? Warning { get; private set; }
    public string Owner { get; private set; } = "";
    public string You { get; private set; } = "";
    public IReadOnlyList<PersonItem> People { get; private set; } = Array.Empty<PersonItem>();
    public IReadOnlyList<BanItem> Bans { get; private set; } = Array.Empty<BanItem>();

    /// <summary>What to tell the player now, or null.</summary>
    public NoticeBody? Apply(EventBody e)
    {
        if (e.Module != RoomNet.Id) return null;
        switch (e.Name)
        {
            case RoomNet.Warning:
                if (!Json.TryRead<WarningBody>(e.Data, out var w) || w == null || string.IsNullOrEmpty(w.Id) || w.Reason == null || w.By == null) return null;
                bool known = Warning?.Id == w.Id;
                Warning = w;
                return known ? null : new NoticeBody { Title = "Uyarı aldın", Text = w.Reason };
            case RoomNet.Notice:
            case RoomNet.Leaving:
                return Json.TryRead<NoticeBody>(e.Data, out var n) && n != null && n.Title != null && !string.IsNullOrEmpty(n.Text) ? n : null;
            case RoomNet.People:
                if (!Json.TryRead<PeoplePage>(e.Data, out var p) || p?.Items == null ||
                    p.Items.Any(x => x == null || string.IsNullOrEmpty(x.Id) || x.Name == null || x.Role == null || x.Platform == null)) return null;
                if (!Collect(_people, ref _peopleNext, p.Page, p.Pages, p.Items)) return null;
                People = _people.ToArray();
                Owner = p.Owner ?? "";
                You = p.You ?? "";
                return null;
            case RoomNet.Bans:
                if (!Json.TryRead<BansPage>(e.Data, out var b) || b?.Items == null ||
                    b.Items.Any(x => x == null || string.IsNullOrEmpty(x.Id) || x.Name == null || x.Reason == null || x.By == null)) return null;
                if (Collect(_bans, ref _bansNext, b.Page, b.Pages, b.Items)) Bans = _bans.ToArray();
                return null;
            default:
                return null;
        }
    }

    /// <summary>The pages of one list arrive in order. True with the last one.</summary>
    private static bool Collect<T>(List<T> all, ref int next, int page, int pages, List<T> items)
    {
        if (pages is < 1 or > MaxPages || page < 0 || page != 0 && page != next || page >= pages || items.Count > RoomNet.PageSize) return false;
        if (page == 0) all.Clear();
        all.AddRange(items);
        next = page + 1;
        if (next < pages) return false;
        next = 0;
        return true;
    }

    public void Confirmed(string warningId)
    {
        if (Warning?.Id == warningId) Warning = null;
    }

    /// <summary>The rights changed: the host sends again what this guest may still see.</summary>
    public void ClearLists()
    {
        People = Array.Empty<PersonItem>();
        Bans = Array.Empty<BanItem>();
        _peopleNext = _bansNext = 0;
    }
}
