using CandyLoader.Logic;
using CandyLoader.Logic.Net;
using CandyLoader.Net;
using UnityEngine;

namespace CandyLoader;

/// <summary>
/// The admin panel's "Kullanıcılar" tab: who has which role, and what each role may do. Fixed-rect IMGUI only.
/// Names come from the players, so they go through NetRuntime.Clean. Draw never throws.
/// </summary>
internal sealed class UsersTab
{
    private const float Line = 24f;
    private const float RowH = 27f;
    private const int PageSize = 5;
    private const int MaxName = 20;

    private StatusLine _status = StatusLine.Ok("");
    private int _page;
    private bool _errorLogged;

    public void Reset()
    {
        _status = StatusLine.Ok("");
        _page = 0;
    }

    public void Draw(Rect area)
    {
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        try
        {
            var host = NetRuntime.Host;
            if (host == null)
            {
                GUI.Label(new Rect(area.x, area.y, area.width, Line * 2f),
                    "Bir kayıt yüklenince kullanıcılar ve yetkiler burada yönetilir.");
                return;
            }
            float y = DrawUsers(area, host, oldEnabled);
            y = DrawTable(area, y, host);
            GUI.color = _status.IsError ? Color.red : Color.green;
            GUI.Label(new Rect(area.x, y, area.width, Line), _status.Text);
        }
        catch (Exception e)
        {
            if (_errorLogged) return;
            _errorLogged = true;
            NetRuntime.ErrorOnce("kullanıcılar sekmesi", e);
        }
        finally
        {
            GUI.enabled = oldEnabled;
            GUI.color = oldColor;
        }
    }

    private float DrawUsers(Rect area, HostSession host, bool enabled)
    {
        float x = area.x, w = area.width, y = area.y;
        var catalog = ScheduleAccess.Catalog;
        var users = host.Users;
        int pages = Math.Max(1, (users.Count + PageSize - 1) / PageSize);
        _page = Math.Clamp(_page, 0, pages - 1);

        GUI.color = Color.cyan;
        GUI.Label(new Rect(x, y, 330f, Line), "Kullanıcılar  ·  Sen: " + catalog.Admin.Name);
        GUI.color = Color.white;
        if (pages > 1)
        {
            GUI.enabled = enabled && _page > 0;
            if (GUI.Button(new Rect(x + w - 150f, y, 36f, Line), "<")) _page--;
            GUI.enabled = enabled;
            GUI.Label(new Rect(x + w - 104f, y, 60f, Line), (_page + 1) + " / " + pages);
            GUI.enabled = enabled && _page < pages - 1;
            if (GUI.Button(new Rect(x + w - 36f, y, 36f, Line), ">")) _page++;
            GUI.enabled = enabled;
        }
        y += Line + 2f;

        if (users.Count == 0)
            GUI.Label(new Rect(x, y, w, Line * 2f), "Henüz kimse katılmadı. Arkadaşın oyununa girince burada görünür ve bir daha tanıtman gerekmez.");
        for (int i = 0; i < PageSize && _page * PageSize + i < users.Count; i++)
        {
            var user = users[_page * PageSize + i];
            float top = y + i * RowH;
            string name = NetRuntime.Clean(user.Name);
            if (name.Length > MaxName) name = name.Substring(0, MaxName) + "…";
            GUI.color = user.Online ? Color.white : Color.grey;
            GUI.Label(new Rect(x, top, 300f, Line), (user.Online ? "● " : "○ ") + (name.Length == 0 ? "?" : name)
                + (user.Online ? "" : "  (oyunda değil)"));
            GUI.color = Color.white;
            if (GUI.Button(new Rect(x + 305f, top, 150f, Line), "Rol: " + catalog.RoleName(user.RoleId)))
            {
                var next = catalog.NextGuestRole(user.RoleId);
                Show(NetRuntime.HostAssignRole(user.Id, next.Id), (name.Length == 0 ? "Kullanıcı" : name) + " artık " + next.Name + ".");
            }
            GUI.enabled = enabled && !user.Online;
            if (GUI.Button(new Rect(x + 460f, top, w - 460f, Line), "Sil"))
                Show(NetRuntime.HostForgetUser(user.Id), "Silindi. Yeniden gelirse yeni kullanıcı olur.");
            GUI.enabled = enabled;
        }
        return y + PageSize * RowH + 6f;
    }

    private float DrawTable(Rect area, float y, HostSession host)
    {
        float x = area.x;
        const float nameW = 196f, colW = 112f;
        var catalog = ScheduleAccess.Catalog;
        GUI.color = Color.cyan;
        GUI.Label(new Rect(x, y, nameW, Line), "Yetki tablosu");
        GUI.Label(new Rect(x + nameW + 8f, y, colW, Line), catalog.Admin.Name);
        for (int c = 0; c < catalog.GuestRoles.Count; c++)
            GUI.Label(new Rect(x + nameW + 8f + (c + 1) * colW, y, colW, Line), catalog.GuestRoles[c].Name);
        GUI.color = Color.white;
        y += Line;
        foreach (var feature in catalog.Features)
        {
            if (feature.OverOthers) continue; // on the phone's people page
            GUI.Label(new Rect(x, y, nameW, Line), feature.Name);
            GUI.color = Color.grey;
            GUI.Label(new Rect(x + nameW + 8f, y, colW, Line), "Açık (kilitli)");
            for (int c = 0; c < catalog.GuestRoles.Count; c++)
            {
                var role = catalog.GuestRoles[c];
                bool open = host.RoleAllows(role.Id, feature.Id);
                GUI.color = open ? Color.green : Color.white;
                if (GUI.Button(new Rect(x + nameW + (c + 1) * colW, y, colW - 8f, Line), open ? "Açık" : "Kapalı"))
                    Show(NetRuntime.HostSetFeature(role.Id, feature.Id, !open),
                        role.Name + ": " + feature.Name + (open ? " kapatıldı." : " açıldı."));
            }
            GUI.color = Color.white;
            y += RowH;
        }
        GUI.color = Color.grey;
        GUI.Label(new Rect(x, y, area.width, Line), "Davet kodu, oyuncu atma, rol ve izin verme yalnız sende.");
        GUI.color = Color.white;
        return y + Line;
    }

    private void Show(bool changed, string done) =>
        _status = !changed ? StatusLine.Error("Değiştirilemedi.")
            : NetRuntime.AccessWarning is { } warning ? StatusLine.Error(done + " " + warning)
            : StatusLine.Ok(done);
}
