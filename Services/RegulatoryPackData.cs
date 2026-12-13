using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;

namespace Olympus_2.Services;

/// <summary>The database reads behind a regulatory pack. Any thread; nothing here renders.</summary>
public static class RegulatoryPackData
{
    /// <summary>
    /// The pack's sources for a site and period, or null when the site is gone: for each unit of the annual summary its latest
    /// signed test session up to the period's end (with results), the approved shielding designs and signed shielding
    /// verifications of the site's units, every site document, and the period's dose reports (no patient details).
    /// </summary>
    public static RegulatoryPackSources? Read(int siteId, AnnualPeriod period, DateTime now, bool everyReport = false)
    {
        if (AnnualSiteSummaryData.Read(siteId, period, now) is not { } summary) return null;
        var end = period.To.Date;
        var units = summary.Units.Select(r => r.Unit).ToList();

        var reports = new List<(Units, TestSession)>();
        foreach (var unit in units)
        {
            var signed = TestManager.GetSessions(unit.id!.Value)
                .Where(s => s.IsComplete && s.IsSigned && s.TestDate.Date <= end)
                .OrderByDescending(s => s.TestDate).ThenByDescending(s => s.Id).ToList();
            // Every signed report of the period (SWS.18), else the latest; a unit not tested in the period keeps its latest.
            var chosen = everyReport && signed.Any(s => period.Contains(s.TestDate)) ? signed.Where(s => period.Contains(s.TestDate)).Reverse().ToList()
                : signed.Take(1).ToList();
            foreach (var latest in chosen)
                if (latest.Id is { } id && TestManager.GetSession(id) is { } full) reports.Add((unit, full));
        }

        var designs = new List<(Units, ShieldingDesign)>();
        var verifications = new List<(Units, ShieldingDesign, ShieldingVerification)>();
        foreach (var unit in units)
        {
            foreach (var design in ShieldingManager.GetDesignsForUnit(unit.id)
                         .Where(d => d.Status == ShieldingManager.ApprovedStatus && d.DesignID is not null))
                if (ShieldingManager.GetDesign(design.DesignID) is { } full) designs.Add((unit, full));

            foreach (var v in ShieldingVerificationManager.GetForUnit(unit.id!.Value).Where(v => v.IsSigned && v.Id is not null))
                if (ShieldingVerificationManager.Get(v.Id!.Value) is { } full && ShieldingManager.GetDesign(full.DesignId) is { } design)
                    verifications.Add((unit, design, full));
        }

        var labels = units.ToDictionary(u => u.id!.Value, ExportService.UnitLabel);
        var levels = DoseNotificationLevels.ReadTable();   // the site's own levels where it has them (DOS.11)
        var doses = DoseReports.ForSites(new[] { siteId }).Where(d => period.Contains(d.ExamDate)).OrderBy(d => d.ExamDate)
            .Select(d => new PackDoseRow(d.ExamDate, d.ExamType,
                d.UnitIds.Count == 0 ? "—" : string.Join(", ", d.UnitIds.Select(id => labels.TryGetValue(id, out var l) ? l : "Other unit")),
                levels.Check(d, null).ChipText))
            .ToList();

        // The follow-ups opened or closed in the period, for the follow-up closures list (SWS.18).
        var followUps = TestIssues.ForSite(siteId).Where(i => labels.ContainsKey(i.UnitId) && (period.Contains(i.OpenedDate) || i.ResolvedDate is { } r && period.Contains(r)))
            .OrderBy(i => i.OpenedDate)
            .Select(i => new PackFollowUpRow(labels[i.UnitId], i.TestName, i.Severity, i.OpenedDate, i.ResolvedDate, i.Resolution)).ToList();
        return new RegulatoryPackSources(summary, reports, designs, verifications, SiteDocumentManager.ForSite(siteId), doses, now.Date)
        {
            FollowUps = followUps
        };
    }
}

/// <summary>
/// The real pack content: the annual summary, test reports (client copy), shielding reports and the documents' files. Call on the
/// UI thread: test report contexts and floorplan drawings are made there; the PDFs are drawn on the pool.
/// </summary>
public sealed class RegulatoryPackContent : IRegulatoryPackContent
{
    public Task<byte[]> SummaryPdf(AnnualSiteSummary summary, CancellationToken ct) =>
        Task.Run(() => Olympus_2.Services.Reporting.ReportDocuments.AnnualSummaryPdf(summary), ct);

    public Task<byte[]> TestReportPdf(Sites site, Units unit, TestSession session, CancellationToken ct) =>
        TestReportService.GeneratePdfAsync(site, unit, session, new RenderOptions(ClientCopy: true), ct);

    public Task<byte[]> DesignPdf(Sites site, Units unit, ShieldingDesign design, CancellationToken ct)
    {
        var data = ShieldingReportService.CreateData(site, unit, design);
        return Task.Run(() => ShieldingReportService.GeneratePdf(data), ct);
    }

    public Task<byte[]> VerificationPdf(Sites site, Units unit, ShieldingDesign design, ShieldingVerification verification, CancellationToken ct)
    {
        var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
        return Task.Run(() => ShieldingVerificationReportService.GeneratePdf(data), ct);
    }

    public Task<byte[]> DocumentFile(SiteDocument document, CancellationToken ct) =>
        document.ResolvedFile is { } file
            ? File.ReadAllBytesAsync(file, ct)
            : throw new FileNotFoundException("The document's file is missing.");
}
