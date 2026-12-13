using System;
using Olympus_2.Data;

namespace Olympus_2.Models.Qc;

/// <summary>What a scanned unit label names: the unit and its site, or why it can't be used (<see cref="Problem"/>).</summary>
public sealed record QcLabelScanResult(int? SiteId, int? UnitId, string? UnitLabel, string? Problem)
{
    public bool Found => Problem is null && UnitId is not null && SiteId is not null;

    public static QcLabelScanResult Fail(string problem) => new(null, null, null, problem);
}

/// <summary>
/// Scan a unit label (QC.18): a USB barcode scanner types the unit's QR label (<see cref="RecordLinks"/>, glossary: QR label) and
/// Enter, into the Daily QC page's scan box or the search box (Ctrl+K). The unit then opens on its QC: today's checks for a site
/// technologist (Daily QC), the Site Workspace's QC tab for staff. The same access check as any scanned label
/// (<see cref="RecordLinks.Resolve"/>): only a unit at a site the account sees.
/// </summary>
public static class QcLabelScan
{
    public const string NotALabel = "This is not a unit label. Scan the QR label on the unit.";
    public const string NotFound = "No unit you can see has this label.";

    /// <summary>The action's title in the search results.</summary>
    public static string ActionTitle(string unitLabel) => $"Record today's QC: {unitLabel}";

    /// <summary>Reads a scanned (or pasted) text; a unit label at a site the account sees gives the unit and its site.</summary>
    public static QcLabelScanResult Read(string? text, User? user)
    {
        if (RecordLinks.Parse(text) is not { Kind: RecordLinkKind.Unit } link) return QcLabelScanResult.Fail(NotALabel);
        if (RecordLinks.Resolve(link, user) is not { SiteId: { } siteId, UnitId: { } unitId } hit) return QcLabelScanResult.Fail(NotFound);
        return new QcLabelScanResult(siteId, unitId, hit.Title, null);
    }

    /// <summary>True when the account records QC from a scanned label: a site technologist (Daily QC) or staff (the QC page).</summary>
    public static bool CanRecord(User? user) => user is { IsDailyQcTechnologist: true } || user?.CanUsePhysicistApplications == true;

    /// <summary>
    /// The search action for a scanned unit label (the unit hit <see cref="RecordLinks.Resolve"/> gave): Record today's QC for that
    /// unit; null when the account records no QC or the hit is not a unit.
    /// </summary>
    public static SearchHit? ActionFor(SearchHit unitHit, User? user)
    {
        ArgumentNullException.ThrowIfNull(unitHit);
        if (!CanRecord(user) || unitHit.Kind != SearchHit.Unit || unitHit is not { SiteId: { } siteId, UnitId: { } unitId }) return null;
        return new SearchHit(SearchHit.ActionKind, ActionTitle(unitHit.Title), unitHit.Subtitle, unitId, siteId, unitId)
        {
            Action = new SearchAction(SearchActionKind.RecordQc, SiteId: siteId, UnitId: unitId)
        };
    }

    /// <summary>
    /// The results of a scanned unit label, in order: for a site technologist Record today's QC first (the scanner's Enter opens
    /// it), for staff the unit first and the QC action after it.
    /// </summary>
    public static SearchHit[] Results(SearchHit unitHit, User? user)
    {
        if (ActionFor(unitHit, user) is not { } action) return [unitHit];
        return user is { IsDailyQcTechnologist: true } ? [action, unitHit] : [unitHit, action];
    }
}
