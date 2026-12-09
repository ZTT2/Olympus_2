using System;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// Keeps the site each account last opened on the Client Report Viewer (CRV-02) in <see cref="AppSettings"/>
/// (<c>ClientReportViewer.&lt;user id&gt;.LastSite</c>), so a client with several sites comes back to the one it used. Nothing is kept
/// when no one is signed in; a failure is logged and the page opens the site picker.
/// </summary>
public static class ClientReportViewerStore
{
    private static string? Key => GlobalConfig.currentUser?.UserId is { } id ? $"ClientReportViewer.{id}.LastSite" : null;

    public static int? LoadLastSite()
    {
        if (Key is not { } key) return null;
        try
        {
            return int.TryParse(AppSettings.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var siteId) ? siteId : null;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the Client Report Viewer's last site.", e);
            return null;
        }
    }

    public static void SaveLastSite(int siteId)
    {
        if (Key is not { } key) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, key, siteId.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the Client Report Viewer's last site.", e);
        }
    }
}
