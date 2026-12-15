using System;
using System.Collections.Generic;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>Remind me (Q8) and Watch (Q22) on the records of the Site Workspace: the same menu items on a unit, test, follow-up, document and site.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>"Remind Me…" for a record: opens the shared dialog; nothing for a client account.</summary>
    private WorkspaceAction? RemindMeAction(ReminderKind kind, string table, int? id, string name)
    {
        if (id is not { } rowId || GlobalConfig.currentUser is null || ClientAccess.IsClient(GlobalConfig.currentUser)) return null;
        return WorkspaceAction.Of("Remind Me…", () =>
        {
            var problem = RemindMeViewModel.Open(Dialog, kind, Reminders.UidOf(table, rowId), name, () => NotifyUser("Remind me", "Reminder saved"));
            if (problem is not null) NotifyUser("Remind me", problem, false);
        });
    }

    /// <summary>"Schedule Site Summary…": the site summary PDF of this site, emailed on a schedule (Q80).</summary>
    private void ScheduleSiteSummary(Sites site)
    {
        if (ScheduleExportViewModel.OpenForReport(Dialog, ExportSource.SiteAnnualSummary, site.SiteID, site.Name) is { } problem) NotifyUser("Schedule this report", problem, false);
    }

    /// <summary>"Watch Unit" or "Stop Watching Unit" (the same for a site): a notice when someone else signs a test, opens a follow-up, changes the status or adds a document.</summary>
    private WorkspaceAction? WatchAction(int? unitId, int? siteId, string what)
    {
        if (GlobalConfig.currentUser is not { UserId: { } userId } user || ClientAccess.IsClient(user) || (unitId is null && siteId is null)) return null;
        var on = Watches.IsWatching(userId, unitId, siteId);
        return WorkspaceAction.Of(on ? $"Stop Watching {what}" : $"Watch {what}", () =>
        {
            try
            {
                if (on) Watches.Remove(userId, unitId, siteId);
                else Watches.Add(userId, unitId, siteId);
                ReloadRecord();
                NotifyUser("Watch", on ? $"No longer watching this {what.ToLowerInvariant()}" : $"Watching this {what.ToLowerInvariant()}: changes by others come to the bell");
            }
            catch (UnauthorizedAccessException)
            {
                NotifyUser("Watch", "Could not change the watch.", false);
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                NotifyUser("Watch", "Could not change the watch.", false);
            }
        });
    }

    private static void AddIfNotNull(List<WorkspaceAction> actions, params WorkspaceAction?[] more)
    {
        foreach (var a in more) if (a is not null) actions.Add(a);
    }
}
