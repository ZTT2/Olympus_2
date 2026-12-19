using Olympus_2.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Archived sites in the Site Workspace (Q75): Archive Site… in the ⋯ menu, the "Archived sites" choice of the status drop-down that
/// lists only them (the filter text searches them), and Restore Site on an archived site's record.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The status drop-down's choice that shows the archived sites instead of those in use.</summary>
    public const string StatusArchived = "Archived";

    private bool ShowsArchived => StatusFilter == StatusArchived;

    /// <summary>Whether the tree now loaded holds the archived sites.</summary>
    private bool _treeIsArchived;

    /// <summary>"Archived 4 Dec 2026 by Dana Reyes: the contract ended"; null for a site in use.</summary>
    public string? ArchivedText => _record?.Site is { ArchivedDate: { } day } site
        ? $"Archived {day.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}"
          + (string.IsNullOrWhiteSpace(site.ArchivedBy) ? "" : $" by {site.ArchivedBy}")
          + (string.IsNullOrWhiteSpace(site.ArchivedReason) ? "" : $": {site.ArchivedReason.Trim()}")
        : null;

    private void ArchiveSite(Sites site) => Try("Archive Site", () => ArchiveSiteViewModel.Open(Dialog, site, () =>
    {
        NotifyUser("Archive Site", $"{site.Name} is archived. Find it again with the Archived filter.");
        ReloadRecord();
    }), failure: "Could not read the site.");

    [RelayCommand]
    private void RestoreSite()
    {
        if (_record?.Site is not { IsArchived: true, SiteID: { } id } site) return;
        Dialog.CreateDialog($"Restore {site.Name}?", "The site, its units, due dates, plans and notices are back in every list, and its client accounts can work as before.")
            .WithPrimaryButton("Restore Site", () =>
            {
                Dialog.Close(true);
                RestoreConfirmed(id, site.Name);
            })
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    /// <summary>The confirmed restore: back in use, and the list shows the sites in use again.</summary>
    internal void RestoreConfirmed(int siteId, string? name)
    {
        if (!Try("Restore Site", () => SiteArchive.Restore(siteId), failure: "Could not restore the site.")) return;
        NotifyUser("Restore Site", $"{name} is back in use.");
        if (ShowsArchived) StatusFilter = AllStatuses;   // reads the sites in use
        ReloadRecord();
    }

    /// <summary>An archived site's record is for reading: its one main action is Restore Site, and nothing starts new work.</summary>
    private void BuildArchivedActions(WorkspaceRecordData record)
    {
        var canEdit = ClientAccess.CanEdit(GlobalConfig.currentUser);
        PrimaryAction = canEdit ? WorkspaceAction.Of("Restore Site", RestoreSite, primary: true) : null;
        PrimaryTip = "Put this site back in use";
        SecondaryAction = null;
        HeaderActions = [];
        var ids = record.Unit is { } unit ? new[] { unit } : record.AllSiteUnits.ToArray();
        var actions = new List<WorkspaceAction> { WorkspaceAction.Of("Export Test Results…", () => _ = ExportResults(ids, record.Site.Name ?? "Site")) };
        if (record.Unit is null)
            actions.Add(WorkspaceAction.Of("Annual Summary…", () => SiteAnnualExportViewModel.Show(Dialog, record.Site, SiteAnnualExportKind.Summary, (t, m) => NotifyUser(t, m))));
        if (TimeMachineAction(record) is { } asOf) actions.Add(asOf);
        MoreActions = actions;
    }
}
