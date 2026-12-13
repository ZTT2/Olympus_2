using System;
using System.Globalization;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Services;

/// <summary>
/// Where an "Open in Site Workspace" hand-off lands (standard S9, glossary: Hub hand-off): a site, or a unit of it, optionally
/// one of its tabs and a row on that tab, and the words of the return chip that takes the user back. Build one with the
/// factory methods (<see cref="Site"/>, <see cref="Unit"/>, <see cref="FollowUp"/>, ...), which know the hub's row keys; set
/// <see cref="ReturnLabel"/> with <c>with { ReturnLabel = "Follow-ups · 7 open" }</c> when the page's title alone says too little.
/// </summary>
public sealed record SiteWorkspaceRequest(int SiteId, int? UnitId = null, WorkspaceTabKind? Tab = null, string? Row = null)
{
    /// <summary>The return chip's text after "Back to" (the source page and its state); null uses the source page's title.</summary>
    public string? ReturnLabel { get; init; }

    /// <summary>The row opens in the hub's side sheet (SWS-01), not only selected: a follow-up's or a document's sheet.</summary>
    public bool OpensSheet { get; init; }

    /// <summary>
    /// The Boards task the hand-off came from (BRD-04): the hub shows a "From Boards" band with the task, so it can be ticked done
    /// there. Null for none.
    /// </summary>
    public int? BoardTaskId { get; init; }

    /// <summary>True: start the work at once (Start Visit on a site, Start Test on a unit), as a Boards card's Start Survey / Start Test asks.</summary>
    public bool StartWork { get; init; }

    public static SiteWorkspaceRequest Site(int siteId, WorkspaceTabKind? tab = null) => new(siteId, null, tab);

    /// <summary>A unit's own record, on a tab (Overview when null).</summary>
    public static SiteWorkspaceRequest Unit(int siteId, int unitId, WorkspaceTabKind? tab = null) => new(siteId, unitId, tab);

    /// <summary>A unit as a row of its site's Units tab (the site stays the record).</summary>
    public static SiteWorkspaceRequest UnitRow(int siteId, int unitId) => new(siteId, null, WorkspaceTabKind.Units, UnitKey(unitId));

    /// <summary>A follow-up: on its unit's Follow-ups tab when the unit is known, else on the site's.</summary>
    public static SiteWorkspaceRequest FollowUp(int siteId, int? unitId, int issueId) => new(siteId, unitId, WorkspaceTabKind.FollowUps, IssueKey(issueId)) { OpensSheet = true };

    /// <summary>A completed test session on its unit's Tests tab.</summary>
    public static SiteWorkspaceRequest Test(int siteId, int unitId, int sessionId) => new(siteId, unitId, WorkspaceTabKind.Tests, SessionKey(sessionId));

    public static SiteWorkspaceRequest DoseReport(int siteId, int doseReportId) => new(siteId, null, WorkspaceTabKind.DoseReports, DoseKey(doseReportId));

    public static SiteWorkspaceRequest ShieldingDesign(int siteId, int designId) => new(siteId, null, WorkspaceTabKind.Shielding, DesignKey(designId));

    public static SiteWorkspaceRequest Document(int siteId, int documentId) => new(siteId, null, WorkspaceTabKind.Documents, DocumentKey(documentId)) { OpensSheet = true };

    /// <summary>A unit's attached report on the unit's Attached Reports tab.</summary>
    public static SiteWorkspaceRequest AttachedReport(int siteId, int unitId, int reportId) => new(siteId, unitId, WorkspaceTabKind.Reports, ReportKey(reportId));

    /// <summary>Start Visit on a site at once: the survey opens on its Choose units step (SWS-04).</summary>
    public static SiteWorkspaceRequest StartVisit(int siteId) => Site(siteId) with { StartWork = true };

    /// <summary>Start Test on a unit at once: the testing screen opens in the hub on a new test (SWS-03).</summary>
    public static SiteWorkspaceRequest StartTest(int siteId, int unitId) => Unit(siteId, unitId, WorkspaceTabKind.Tests) with { StartWork = true };

    /// <summary>The hand-off signs its test (<see cref="SignTest"/>): the check before signing and Sign Test, or Request Review… first.</summary>
    public bool SignsTest { get; init; }

    /// <summary>A completed test signed at once (the Dashboard's "Sign the report"): its row on the unit's Tests tab, then Sign….</summary>
    public static SiteWorkspaceRequest SignTest(int siteId, int unitId, int sessionId) => Test(siteId, unitId, sessionId) with { StartWork = true, SignsTest = true };

    /// <summary>A test session (a draft to resume, a completed test) open in the hub's testing screen.</summary>
    public static SiteWorkspaceRequest OpenTest(int siteId, int unitId, int sessionId) => Test(siteId, unitId, sessionId) with { StartWork = true };

    /// <summary>
    /// A unit image series selected on the unit's Images tab (DCM-04: Open in Site Workspace from the DICOM Viewer, a saved series).
    /// </summary>
    public static SiteWorkspaceRequest ImageSeries(int siteId, int unitId, int seriesId) => new(siteId, unitId, WorkspaceTabKind.Images, SeriesKey(seriesId));

    /// <summary>
    /// Where a link written for the Equipment Manager's old unit tabs lands in the hub (EQM-04): the old tab index (0 Details,
    /// 1 Test Results, 2 Performance, 3 Reference Comparisons, 4 Reports, 5 Images, 6 Service Log, 7 Components, 8 Tasks,
    /// 9 Protocols) becomes the hub's tab of the same job. A site alone opens the site.
    /// </summary>
    public static SiteWorkspaceRequest FromEquipmentTab(int siteId, int? unitId, int? unitTab) => unitId is not { } unit
        ? Site(siteId)
        : Unit(siteId, unit, unitTab switch
        {
            1 => WorkspaceTabKind.Tests,
            2 => WorkspaceTabKind.Performance,
            3 => WorkspaceTabKind.Comparisons,
            4 => WorkspaceTabKind.Reports,
            5 => WorkspaceTabKind.Images,
            6 => WorkspaceTabKind.ServiceLog,
            7 => WorkspaceTabKind.Components,
            8 => WorkspaceTabKind.Tasks,
            9 => WorkspaceTabKind.Protocols,
            _ => null
        });

    /// <summary>The test session a row key names ("s12"), or null for another kind of row.</summary>
    internal static int? SessionIdOf(string? row) =>
        row is { Length: > 1 } r && r[0] == 's' && char.IsDigit(r[1]) && int.TryParse(r[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>The image series a row key names ("i12"), or null for another kind of row.</summary>
    internal static int? SeriesIdOf(string? row) =>
        row is { Length: > 1 } r && r[0] == 'i' && char.IsDigit(r[1]) && int.TryParse(r[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    // The hub's row keys (SiteWorkspaceViewModel builds its rows with these, so a hand-off always finds its row).
    private static string Of(string prefix, int? id) => prefix + id?.ToString(CultureInfo.InvariantCulture);
    internal static string UnitKey(int? id) => Of("u", id);
    internal static string IssueKey(int? id) => Of("f", id);
    internal static string SessionKey(int? id) => Of("s", id);
    internal static string DoseKey(int? id) => Of("d", id);
    internal static string DesignKey(int? id) => Of("sh", id);
    internal static string ReportKey(int? id) => Of("r", id);
    internal static string DocumentKey(int? id) => Of("doc", id);
    internal static string SeriesKey(int? id) => Of("i", id);
}

/// <summary>
/// "Open in Site Workspace" from another page (standard S9; a follow-up, a dose report, a site card, a search hit): the shell
/// (<c>HomeViewModel</c>, which lives as long as the app) sets <see cref="OpenHandler"/>, goes to the Site Workspace with the
/// request's site, unit, tab and row on screen, and shows a return chip ("Back to Follow-ups") that brings the source page back
/// with its filters (a kept page, FND-06). One handler (the newest shell), so a shell made again (a test) never leaves an old
/// one listening. Until the page exists the handler is null and a call does nothing; callers hide their link while
/// <see cref="IsAvailable"/> is false. See docs/design/uiux-unification/foundation-usage.md, "Hub hand-off".
/// </summary>
public static class SiteWorkspaceNavigator
{
    /// <summary>Called on the UI thread with the request; set by the shell.</summary>
    public static Action<SiteWorkspaceRequest>? OpenHandler { get; set; }

    /// <summary>True when a shell listens, so a link to the workspace can be shown.</summary>
    public static bool IsAvailable => OpenHandler is not null;

    /// <summary>Asks the shell to open the site (and the unit, when given); may be called from any thread.</summary>
    public static void Open(int siteId, int? unitId = null) => Open(new SiteWorkspaceRequest(siteId, unitId));

    /// <summary>Asks the shell to open the hub where <paramref name="request"/> says; may be called from any thread.</summary>
    public static void Open(SiteWorkspaceRequest request)
    {
        if (request.SiteId <= 0) return;
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(request);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(request));
    }
}
