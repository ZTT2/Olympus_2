using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>What the "Sites and units" tree needs: every site, every unit's due item and each unit's open follow-ups.</summary>
public sealed record WorkspaceTreeData(IReadOnlyList<Sites> Sites, IReadOnlyList<DueItem> Due, IReadOnlyDictionary<int, int> OpenFollowUpsByUnit);

/// <summary>A completed test session and its pass count (null when nothing in it was judged).</summary>
public sealed record WorkspaceSession(TestSession Session, Units Unit, SessionResultCount? Count)
{
    public bool HasFailures => Count is { Failed: > 0 };
}

/// <summary>A shielding design and its shielding verifications.</summary>
public sealed record WorkspaceDesign(ShieldingDesign Design, Units Unit, IReadOnlyList<ShieldingVerification> Verifications)
{
    public ShieldingVerification? LatestSigned =>
        Verifications.Where(v => v.Status == VerificationStatuses.Signed).OrderByDescending(v => v.Date).FirstOrDefault();
}

/// <summary>An attached report and the unit it is attached to.</summary>
public sealed record WorkspaceReport(UnitReport Report, Units Unit);

/// <summary>Everything the workspace shows for one site, or for one unit of it. Plain data, read off the UI thread.</summary>
public sealed record WorkspaceRecordData(
    Sites Site,
    Units? Unit,
    IReadOnlyList<DueItem> Units,
    IReadOnlyList<WorkspaceSession> Sessions,
    IReadOnlyList<TestIssue> FollowUps,
    IReadOnlyList<DoseReport> DoseReports,
    IReadOnlyList<WorkspaceDesign> Shielding,
    IReadOnlyList<WorkspaceReport> Reports,
    IReadOnlyList<SiteContact> Contacts,
    IReadOnlyList<SiteDocument> Documents,
    ReferenceModel? ReferenceModel,
    IReadOnlyList<(Units Unit, string SiteName)> SameModelUnits,
    DateTime Today,
    IReadOnlyList<WorkspaceSpecSection>? ModelSpecs = null,
    IReadOnlyList<Units>? SiteUnits = null)
{
    /// <summary>Every unit of the site, retired ones too (a retired unit's replacement, a replacement's retired unit).</summary>
    public IReadOnlyList<Units> AllSiteUnits => SiteUnits ?? Array.Empty<Units>();

    /// <summary>The reference model's values by section (<see cref="UnitSpecs.ModelSections"/>); empty without a linked model.</summary>
    public IReadOnlyList<WorkspaceSpecSection> Specs => ModelSpecs ?? Array.Empty<WorkspaceSpecSection>();

    public IEnumerable<TestIssue> OpenFollowUps => FollowUps.Where(i => i.IsOpen);
    public Units? UnitById(int id) => Units.FirstOrDefault(u => u.Unit.id == id)?.Unit;
}

/// <summary>
/// The reads behind the Site Workspace (the Site Workspace decision): only existing managers, no table of its own. Called from the read lambda of
/// <c>Loading.Run</c>, so nothing here touches a view model.
/// </summary>
public static class SiteWorkspaceData
{
    /// <summary>A site's Tests tab shows the completed tests of the last two years; a unit's shows all of them.</summary>
    public const int SiteTestYears = 2;

    public static WorkspaceTreeData ReadTree(DateTime today)
    {
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null)
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var due = TestSchedule.GetSchedule(EquipmentManager.GetUnits(), sites, today);
        var open = TestIssues.Get().GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
        return new WorkspaceTreeData(sites, due, open);
    }

    public static WorkspaceRecordData? ReadRecord(int siteId, int? unitId, DateTime today)
    {
        if (EquipmentManager.GetSite(siteId) is not { } site) return null;
        var siteUnits = EquipmentManager.GetUnits().Where(u => u.SiteID == siteId).ToList();
        var unit = unitId is { } id ? siteUnits.FirstOrDefault(u => u.id == id) : null;
        if (unitId is not null && unit is null) return null;
        var scope = unit is null ? siteUnits : new List<Units> { unit };
        var intervals = TestSchedule.GetIntervals();
        var due = scope.Select(u => TestSchedule.Evaluate(u, intervals, today, site.Name)).ToList();

        var from = unit is null ? today.Date.AddYears(-SiteTestYears) : DateTime.MinValue;
        var sessions = scope
            .SelectMany(u => TestManager.GetSessions(u.id!.Value).Select(s => (Session: s, Unit: u)))
            .Where(x => x.Session.IsComplete && x.Session.TestDate >= from)
            .OrderByDescending(x => x.Session.TestDate).ThenByDescending(x => x.Session.Id)
            .ToList();
        var counts = SessionResultCounts.For(sessions.Select(x => x.Session.Id!.Value).ToList());
        var workspaceSessions = sessions
            .Select(x => new WorkspaceSession(x.Session, x.Unit, counts.TryGetValue(x.Session.Id!.Value, out var c) ? c : null))
            .ToList();

        var followUps = scope.SelectMany(u => TestIssues.Get(u.id, includeResolved: true)).ToList();
        var reports = scope.SelectMany(u => UnitReportManager.GetReports(u.id).Select(r => new WorkspaceReport(r, u)))
            .OrderByDescending(r => r.Report.ReportDate ?? r.Report.AddedDate).ToList();

        // Dose reports, shielding designs and contacts belong to the site; a unit's record shows none of them (spec C5).
        var doses = unit is null ? DoseReports.ForSites(new[] { siteId }) : new List<DoseReport>();
        var shielding = unit is null
            ? siteUnits.SelectMany(u =>
                {
                    var verifications = ShieldingVerificationManager.GetForUnit(u.id!.Value);
                    return ShieldingManager.GetDesignsForUnit(u.id)
                        .Select(d => new WorkspaceDesign(d, u, verifications.Where(v => v.DesignId == d.DesignID).ToList()));
                })
                .ToList()
            : new List<WorkspaceDesign>();
        var contacts = unit is null ? SiteContacts.ForSite(siteId) : new List<SiteContact>();
        var documents = unit is null ? SiteDocumentManager.ForSite(siteId) : new List<SiteDocument>();

        ReferenceModel? model = null;
        var sameModel = new List<(Units, string)>();
        if (unit?.ReferenceModelID is { } modelId)
        {
            model = ReferenceDataManager.GetReferenceModel(modelId);
            var siteNames = EquipmentManager.GetSites().Where(s => s.SiteID is not null)
                .ToDictionary(s => s.SiteID!.Value, s => s.Name ?? string.Empty);
            sameModel = EquipmentManager.GetUnits().Where(u => u.ReferenceModelID == modelId && u.id != unit.id)
                .Select(u => (u, u.SiteID is { } s && siteNames.TryGetValue(s, out var n) ? n : string.Empty)).ToList();
        }

        return new WorkspaceRecordData(site, unit, due, workspaceSessions, followUps, doses, shielding, reports, contacts,
            documents, model, sameModel, today.Date,
            model is null ? null : UnitSpecs.ModelSections(model, UnitSpecs.DatabaseLinkName), siteUnits);
    }
}
