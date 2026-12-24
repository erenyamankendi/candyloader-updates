#nullable enable
using System.Collections.Generic;
using CandyLoader.Access.Domain;
using CandyLoader.Guide.Application;

namespace CandyLoader.Logic.Net;

/// <summary>The room's goal: who may set it is decided here, by the same table as every other right.</summary>
public sealed partial class HostSession
{
    /// <summary>Null: this host has no guide.</summary>
    public SharedGoal? Guide { get; init; }

    /// <summary>The owner's own change. error is null when it was done.</summary>
    public IReadOnlyList<HostCommand> GuideByHost(string name, GuideRequest request, out string? error)
    {
        var o = new List<HostCommand>();
        error = DoGuide(o, new Actor("", HostName, _access.Catalog.Admin.Id, null), name, request, 0);
        return o;
    }

    private IReadOnlyList<HostCommand> OnGuideAction(Guest g, ActionBody act, double now)
    {
        if (!Json.TryRead<GuideRequest>(act.Data, out var request) || request == null) return One(Result(g, act.ActId, RoomNet.BadRequest));
        var o = new List<HostCommand>();
        var error = DoGuide(o, new Actor(UserIdOf(g.Id)!, g.DisplayName, _access.RoleOf(g.MemberKey).Id, g), act.Name, request, now);
        o.Insert(0, Result(g, act.ActId, error));
        return o;
    }

    private string? DoGuide(List<HostCommand> o, Actor by, string name, GuideRequest r, double now)
    {
        if (name is not (GuideNet.Set or GuideNet.Clear)) return "Bilinmeyen işlem.";
        if (by.Guest != null && !_access.Allows(by.Guest.MemberKey, ScheduleAccess.GuideGoal)) return RoomNet.NotAllowed;
        if (Guide == null) return GuideNet.NoGuide;
        if (TooFast(by, now)) return RoomNet.TooFast;
        if (name == GuideNet.Set)
        {
            string? error = Guide.Set(r.Item, r.Count, RoomRules.Clean(by.Name, 64));
            if (error != null) return error;
        }
        else if (!Guide.Clear()) return null;
        Write(by, AuditKind.Settings, name == GuideNet.Set ? "Ortak hedef: " + Guide.Describe() : "Ortak hedef kaldırıldı");
        o.Add(new LocalEvent(GuideNet.Tell(Guide.Current)));
        foreach (var g in _guests) TellGoal(o, g);
        return null;
    }

    /// <summary>Without the right nothing is sent; the guest forgets the goal itself when its rights change.</summary>
    private void TellGoal(List<HostCommand> o, Guest g, bool evenNone = true)
    {
        if (Guide == null || !IsHere(g) || !g.SeesGuide || !_access.Allows(g.MemberKey, ScheduleAccess.GuideView)) return;
        if (Guide.Current != null || evenNone) o.Add(Send(g.Id, MsgType.Event, GuideNet.Tell(Guide.Current)));
    }
}
