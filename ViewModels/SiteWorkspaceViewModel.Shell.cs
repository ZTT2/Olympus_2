using System;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What the shell reads of the Site Workspace (SHL-01, SHL-05): the record on screen, for its breadcrumb and recent sites.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The site (and unit) of the record on screen; null on the site cards or with no record.</summary>
    public (int SiteId, int? UnitId)? ShownRecord =>
        IsWorkspaceOpen && HasRecord && _record?.Site.SiteID is { } siteId ? (siteId, _record.Unit?.id) : null;

    /// <summary>The record on screen as a place for a record tab (Q32): the saved test in the testing screen, else the unit, else the site.</summary>
    internal ShellPlace? ShownPlace
    {
        get
        {
            if (ShownRecord is not { } record || _record is not { } data) return null;
            if (data.Unit is not { } unit || record.UnitId is not { } unitId)
                return new ShellPlace { Kind = SearchHit.Site, Id = record.SiteId, SiteId = record.SiteId, Title = CrumbSiteName };
            if (HostedEditor is TestSessionEditorViewModel { OpenSessionId: { } sessionId } test)
                return RecordTabCheck.OfTest(sessionId, test.TestDate, test.TestType, unit, record.SiteId, CrumbSiteName, default);
            return new ShellPlace { Kind = SearchHit.Unit, Id = unitId, SiteId = record.SiteId, UnitId = unitId, Title = RecordTitle, Subtitle = CrumbSiteName };
        }
    }

    /// <summary>
    /// Runs <paramref name="then"/> once the record area holds nothing unsaved (a record tab, Q32): a testing screen asks its own
    /// question (save, discard or stay) and goes on after it; another screen closes by its own Close, and when that asks, the person
    /// chooses the tab again afterwards; then the side sheet (<see cref="WhenSheetFree"/>).
    /// </summary>
    internal void WhenRecordFree(Action then)
    {
        if (HostedEditor is TestSessionEditorViewModel test)
        {
            test.RequestClose(() => WhenSheetFree(then));
            return;
        }
        if (IsHostingEditor) BackFromHosted();
        if (!IsHostingEditor) WhenSheetFree(then);
    }

    /// <summary>The site cards (the breadcrumb's "Site Workspace").</summary>
    public void ShowAllSites() => IsSitePickerOpen = true;
}
