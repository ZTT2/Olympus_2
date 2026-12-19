using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What the "Sites and units" tree needs: every site, every unit's due item and each unit's open follow-ups.</summary>
/// <remarks><see cref="Data"/> is the tree's one read of the Sites and Units tables (P4); a record read while moving through the tree reuses it.</remarks>
public sealed record WorkspaceTreeData(IReadOnlyList<Sites> Sites, IReadOnlyList<DueItem> Due, IReadOnlyDictionary<int, int> OpenFollowUpsByUnit,
    SitesAndUnits? Data = null)
{
    /// <summary>The tags of the sites and units (Q70), read with the tree.</summary>
    public Models.Records.TagIndex Tags { get; init; } = Models.Records.TagIndex.Empty;

    /// <summary>The site groups (Q31), read with the tree.</summary>
    public HealthSystemTree Groups { get; init; } = HealthSystemTree.Empty;

    private ILookup<int?, DueItem>? _bySite;

    /// <summary>A site's units, from one pass over the list.</summary>
    public IEnumerable<DueItem> UnitsOf(int siteId) => (_bySite ??= Due.ToLookup(d => d.Unit.SiteID))[siteId];
}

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

/// <summary>A unit's test still in Draft (SWS-03, the unit Overview's "Draft in progress" strip): who started it and how far it is.</summary>
public sealed record WorkspaceDraft(int SessionId, int UnitId, DateTime TestDate, string? Physicist, int Done, int Total)
{
    /// <summary>"Started 2026-12-01 by Dana Reyes · 12 / 30 done".</summary>
    public string Text => string.Join(" · ", new[]
    {
        $"Started {TestDate.ToIsoDay()}" + (string.IsNullOrWhiteSpace(Physicist) ? string.Empty : $" by {Physicist.Trim()}"),
        Total == 0 ? null : string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{Done} / {Total} done")
    }.Where(s => !string.IsNullOrWhiteSpace(s)));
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
    IReadOnlyList<Units>? SiteUnits = null,
    IReadOnlyList<ServiceCall>? UnitServiceCalls = null,
    IReadOnlyDictionary<int, ReportDelivery>? SessionDeliveries = null,
    IReadOnlyList<AuditEntry>? UnitAudit = null,
    IReadOnlyList<WorkspaceDraft>? UnitDrafts = null,
    IReadOnlyDictionary<int, QcFollowUpSource>? FollowUpQcSources = null)
{
    /// <summary>The site group the site is in, with the groups above it (Q31); null for an account that is not staff.</summary>
    public string? HealthSystemName { get; init; }

    /// <summary>The step changes found on a unit's QC checks (B4.08), as unit timeline events; none on a site's record.</summary>
    public IReadOnlyList<TimelineEvent> QcSteps { get; init; } = [];

    /// <summary>The service agreements that count for the site (Q30); none on a unit's record.</summary>
    public IReadOnlyList<Models.Money.ServiceAgreement> Agreements { get; init; } = Array.Empty<Models.Money.ServiceAgreement>();

    /// <summary>The record's tags with their colours (Q70); a unit has its site's too.</summary>
    public IReadOnlyList<Models.Records.TagDefinition> Tags { get; init; } = [];

    /// <summary>Where each follow-up logged from an out-of-range QC value came from, by follow-up ID (QC-05).</summary>
    public IReadOnlyDictionary<int, QcFollowUpSource> QcSources => FollowUpQcSources ?? new Dictionary<int, QcFollowUpSource>();

    /// <summary>The record's tests still in Draft, newest first: the unit Overview's "Draft in progress" strip and the Tests tab's draft rows.</summary>
    public IReadOnlyList<WorkspaceDraft> Drafts => UnitDrafts ?? Array.Empty<WorkspaceDraft>();

    /// <summary>The service calls of the units in the record (the unit timeline and the Activity card).</summary>
    public IReadOnlyList<ServiceCall> ServiceCalls => UnitServiceCalls ?? Array.Empty<ServiceCall>();

    /// <summary>The report deliveries of the record's test sessions, by session ID.</summary>
    public IReadOnlyDictionary<int, ReportDelivery> Deliveries => SessionDeliveries ?? new Dictionary<int, ReportDelivery>();

    /// <summary>A unit record's audited changes to the unit (added, reference model, software version); empty for a site.</summary>
    public IReadOnlyList<AuditEntry> UnitChanges => UnitAudit ?? Array.Empty<AuditEntry>();

    /// <summary>Every unit of the site, retired ones too (a retired unit's replacement, a replacement's retired unit).</summary>
    public IReadOnlyList<Units> AllSiteUnits => SiteUnits ?? Array.Empty<Units>();

    /// <summary>The reference model's values by section (<see cref="UnitSpecs.ModelSections"/>); empty without a linked model.</summary>
    public IReadOnlyList<WorkspaceSpecSection> Specs => ModelSpecs ?? Array.Empty<WorkspaceSpecSection>();

    /// <summary>The site's access and rules card (SWS.02); empty for a unit's record and when none was entered.</summary>
    public SiteAccessInfo Access { get; init; } = new(0);

    /// <summary>The site's keys, badges, fobs and codes (B3.01); empty for a unit's record.</summary>
    public IReadOnlyList<SiteKey> Keys { get; init; } = Array.Empty<SiteKey>();

    /// <summary>Each unit of the record with days out of service this year (B3.06), most first; empty for an account that is not staff.</summary>
    public IReadOnlyList<UnitDowntimeSummary> Downtime { get; init; } = Array.Empty<UnitDowntimeSummary>();

    /// <summary>The pinned notes of the record's units (SWS.03), newest first.</summary>
    public IReadOnlyList<Models.Records.RecordComment> PinnedNotes { get; init; } = Array.Empty<Models.Records.RecordComment>();

    /// <summary>The site's own test rules (SWS.07).</summary>
    public IReadOnlyList<SiteTestRule> TestRules { get; init; } = Array.Empty<SiteTestRule>();

    /// <summary>Each unit's pass-rate trend over its last tests, by unit ID (SWS.10).</summary>
    public IReadOnlyDictionary<int, UnitTrend> Trends { get; init; } = new Dictionary<int, UnitTrend>();

    /// <summary>The record's imported tests (Q37), newest first: shown on the Tests tab and the timeline, never counted as completed tests.</summary>
    public IReadOnlyList<WorkspaceSession> ImportedTests { get; init; } = Array.Empty<WorkspaceSession>();

    /// <summary>What the site reported: down marks, unit changes, visit ratings (Q29, Q48, Q76).</summary>
    public SiteReportData SiteReports { get; init; } = SiteReportData.Empty;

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

    /// <summary>The tree's data: the sites in use, or with <paramref name="archived"/> the archived ones (Q75), whose units are never due.</summary>
    public static WorkspaceTreeData ReadTree(DateTime today, bool archived = false)
    {
        var data = archived ? SitesAndUnits.ReadArchived() : SitesAndUnits.Read();
        var sites = data.Sites.Where(s => s.SiteID is not null)
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var due = TestSchedule.GetSchedule(data.Units.ToList(), sites, today);
        if (archived) due = due.Select(d => d.NotDue()).ToList();
        var open = TestIssues.Get().GroupBy(i => i.UnitId).ToDictionary(g => g.Key, g => g.Count());
        return new WorkspaceTreeData(sites, due, open, data) { Tags = Models.Records.TagIndex.Read(), Groups = HealthSystemTree.Read() };
    }

    /// <summary>
    /// Reads a site's or unit's record. <paramref name="data"/> is a read of the Sites and Units tables to reuse (the tree's,
    /// while the user moves through it); null reads them once here (P4: before, they were read four times per record).
    /// </summary>
    public static WorkspaceRecordData? ReadRecord(int siteId, int? unitId, DateTime today, SitesAndUnits? data = null)
    {
        if (data?.Site(siteId) is null) data = SitesAndUnits.Read();
        if (data.Site(siteId) is null) data = SitesAndUnits.ReadArchived();   // an archived site's record can still be read (Q75)
        if (data.Site(siteId) is not { } site) return null;
        var siteUnits = data.UnitsOf(siteId).ToList();
        var unit = unitId is { } id ? siteUnits.FirstOrDefault(u => u.id == id) : null;
        if (unitId is not null && unit is null) return null;
        var scope = unit is null ? siteUnits : new List<Units> { unit };
        var intervals = TestSchedule.GetIntervals();
        var due = scope.Select(u => TestSchedule.Evaluate(u, intervals, today, site.Name)).Select(d => site.IsArchived ? d.NotDue() : d).ToList();

        // A site's record reads each kind once for the whole site, not once per unit (SWS-07).
        var unitsById = scope.Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        var from = unit is null ? today.Date.AddYears(-SiteTestYears) : DateTime.MinValue;
        var stored = (unit is null ? TestManager.GetSessionsForSite(siteId) : TestManager.GetSessions(unit.id!.Value))
            .Where(s => unitsById.ContainsKey(s.UnitId))
            .Select(s => (Session: s, Unit: unitsById[s.UnitId]))
            .Where(x => x.Session.IsComplete || (x.Session.IsImported && !ClientAccess.IsClient(GlobalConfig.currentUser)))
            .OrderByDescending(x => x.Session.TestDate).ThenByDescending(x => x.Session.Id)
            .ToList();
        var allSessions = stored.Where(x => x.Session.IsComplete).ToList();
        var imported = stored.Where(x => x.Session.IsImported && x.Session.TestDate >= from).ToList();
        var sessions = allSessions.Where(x => x.Session.TestDate >= from).ToList();
        // The Units tab's trend (SWS.10): each unit's last tests, older than the two years too.
        var trendSessions = stored.GroupBy(x => x.Unit.id!.Value).SelectMany(g => g.Take(UnitTrends.Points)).ToList();
        var counts = SessionResultCounts.For(sessions.Concat(imported).Concat(trendSessions).Select(x => x.Session.Id!.Value).Distinct().ToList());
        var trends = UnitTrends.Build(trendSessions.Select(x => (x.Unit.id!.Value, x.Session.TestDate,
            counts.TryGetValue(x.Session.Id!.Value, out var tc) ? tc : null, x.Session.IsImported)));
        WorkspaceSession Counted((TestSession Session, Units Unit) x) => new(x.Session, x.Unit, counts.TryGetValue(x.Session.Id!.Value, out var c) ? c : null);
        var workspaceSessions = sessions.Select(Counted).ToList();

        var followUps = (unit is null ? TestIssues.ForSite(siteId) : TestIssues.Get(unit.id, includeResolved: true))
            .Where(i => unitsById.ContainsKey(i.UnitId)).ToList();
        // A report whose delete waits for its Undo time stays hidden (Services/PendingDeletes).
        var reports = PendingDeletes.Current.Visible(unit is null ? UnitReportManager.GetReportsForSite(siteId) : UnitReportManager.GetReports(unit.id),
                "UnitReports", r => r.Id)
            .Where(r => r.UnitID is { } u && unitsById.ContainsKey(u))
            .Select(r => new WorkspaceReport(r, unitsById[r.UnitID!.Value]))
            .OrderByDescending(r => r.Report.ReportDate ?? r.Report.AddedDate).ToList();

        // Dose reports, shielding designs and contacts belong to the site; a unit's record shows none of them (spec C5).
        var doses = unit is null ? DoseReports.ForSites(new[] { siteId }) : new List<DoseReport>();
        var shielding = new List<WorkspaceDesign>();
        if (unit is null)
        {
            var designs = ShieldingManager.GetDesignsForSite(siteId).Where(d => d.UnitID is { } u && unitsById.ContainsKey(u)).ToList();
            var verifications = designs.Count == 0 ? new List<ShieldingVerification>() : ShieldingVerificationManager.GetForSite(siteId);
            shielding.AddRange(designs.Select(d => new WorkspaceDesign(d, unitsById[d.UnitID!.Value],
                verifications.Where(v => v.DesignId == d.DesignID).ToList())));
        }
        var contacts = unit is null ? SiteContacts.ForSite(siteId) : new List<SiteContact>();
        // A document whose delete waits for its Undo time stays hidden (Services/PendingDeletes).
        var documents = unit is null
            ? PendingDeletes.Current.Visible(SiteDocumentManager.ForSite(siteId), "SiteDocuments", d => d.Id).ToList()
            : new List<SiteDocument>();

        ReferenceModel? model = null;
        var sameModel = new List<(Units, string)>();
        if (unit?.ReferenceModelID is { } modelId)
        {
            model = ReferenceDataManager.GetReferenceModel(modelId);
            sameModel = data.Units.Where(u => u.ReferenceModelID == modelId && u.id != unit.id)
                .Select(u => (u, data.SiteName(u.SiteID))).ToList();
        }

        // The unit timeline's other sources (the Activity card shows the newest of them): service calls, report deliveries and,
        // for a unit, its audited changes.
        var calls = ServiceCalls.ForUnits(scope.Select(u => u.id!.Value));
        var deliveries = unit is null ? ReportDeliveries.ForSite(siteId) : ReportDeliveries.ForUnit(unit.id!.Value);
        var unitAudit = unit is null ? new List<AuditEntry>() : AuditTrail.For("Unit", unit.id!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var drafts = scope.Where(u => u.id is not null).SelectMany(u => ReadDrafts(u.id!.Value))   // a site's drafts too (Tests tab)
            .OrderByDescending(d => d.TestDate).ThenByDescending(d => d.SessionId).ToList();
        var qcSources = TestIssues.QcSources(followUps.Where(i => i.SessionId == 0).Select(i => i.Id));

        return new WorkspaceRecordData(site, unit, due, workspaceSessions, followUps, doses, shielding, reports, contacts,
            documents, model, sameModel, today.Date,
            model is null ? null : UnitSpecs.ModelSections(model, UnitSpecs.DatabaseLinkName), siteUnits, calls, deliveries, unitAudit, drafts, qcSources)
        {
            Access = unit is null ? SiteAccess.For(siteId) : new SiteAccessInfo(siteId),
            Keys = unit is null && ClientAccess.CanEdit(GlobalConfig.currentUser) ? SiteKeys.ForSite(siteId, today.Date) : Array.Empty<SiteKey>(),
            Downtime = ClientAccess.CanEdit(GlobalConfig.currentUser) ? UnitDowntime.ForSite(scope, today.Year, today.Date) : Array.Empty<UnitDowntimeSummary>(),
            PinnedNotes = UnitNotes.Pinned(unitsById.Keys.ToList()),
            TestRules = SiteTestRules.ForSite(siteId),
            Trends = trends,
            SiteReports = SiteReportData.Read(siteId, unitsById.Keys, unit?.id),
            ImportedTests = imported.Select(Counted).ToList(),
            QcSteps = unit?.id is { } stepUnit ? Models.Qc.QcChangePoints.TimelineSteps(stepUnit) : [],
            HealthSystemName = site.HealthSystemID is not null && ClientAccess.CanEdit(GlobalConfig.currentUser) ? HealthSystemTree.Read().GroupOf(siteId)?.Path : null,
            Agreements = unit is null ? Models.Money.ServiceAgreements.ForSite(siteId) : Array.Empty<Models.Money.ServiceAgreement>(),
            Tags = ReadTags(siteId, unitId)
        };
    }

    /// <summary>The unit's tags and its site's (or the site's own) with their colours (Q70).</summary>
    private static IReadOnlyList<Models.Records.TagDefinition> ReadTags(int siteId, int? unitId)
    {
        var names = Models.Records.TagIndex.Read().OfUnit(unitId, siteId);
        if (names.Count == 0) return [];
        var palette = Models.Records.SiteUnitTags.Palette();
        return names.Select(n => new Models.Records.TagDefinition(n, Models.Records.TagPalette.ToneOf(palette, n))).ToList();
    }

    /// <summary>A unit's tests in Draft, newest first, with how many of their stored results have a result (as My open drafts counts).</summary>
    internal static List<WorkspaceDraft> ReadDrafts(int unitId) => Db.Query($"""
        SELECT s.ID, s.TestDate, s.Physicist,
               (SELECT COUNT(*) FROM TestResults r WHERE r.SessionID = s.ID AND r.Status <> $incomplete AND {TestManager.NotLeftOutByRules}),
               (SELECT COUNT(*) FROM TestResults r WHERE r.SessionID = s.ID AND {TestManager.NotLeftOutByRules})
        FROM TestSessions s
        WHERE s.UnitID = $u AND s.Status = $draft
        ORDER BY s.TestDate DESC, s.ID DESC
        """,
        r => new WorkspaceDraft(r.Int(0) ?? 0, unitId, r.Date(1) ?? DateTime.Today, r.Str(2), r.Int(3) ?? 0, r.Int(4) ?? 0),
        ("$u", unitId), ("$draft", TestSession.Draft), ("$incomplete", TestStatus.Incomplete));
}
