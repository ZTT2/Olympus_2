using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>
/// RPT.18: the preview's picker for a template kind. A Dose report template lists the dose reports, newest exam first; an Annual summary
/// template lists the sites, each for the last 12 months. The chosen one is read and drawn with the draft like a test session.
/// </summary>
public sealed partial class ReportPreviewViewModel
{
    /// <summary>The dose reports or sites a template kind previews with, as picker choices.</summary>
    internal static IReadOnlyList<PreviewSessionChoice> ListDocuments(string scope)
    {
        var kind = ReportKinds.Of(scope)!;
        var sites = EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value);
        if (kind == ReportKinds.AnnualSummary)
            return sites.Values.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new PreviewSessionChoice(s.SiteID!.Value, $"{s.Name.TextOr("Site")} · {AnnualPeriod.LastTwelveMonths(DateTime.Today).Label}",
                    DateTime.Today, SiteId: s.SiteID, Kind: kind))
                .ToList();
        return DoseReports.ForSites(null).Where(r => r.Id is not null).Take(MaxSessions)
            .Select(r => new PreviewSessionChoice(r.Id!.Value,
                $"{(sites.TryGetValue(r.SiteId, out var site) ? site.Name.TextOr("Site") : "No site")} · {r.ExamType} · MRN {r.PatientMrn} · {r.ExamDate.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture)}",
                r.ExamDate, Kind: kind))
            .ToList();
    }

    /// <summary>The context of a dose report (by id) or of a site's annual summary for the last 12 months (by site id).</summary>
    private static Task<ReportContext> BuildDocumentContext(string kind, int id, CancellationToken ct) => Task.Run(() =>
    {
        var letterhead = PracticeBrandManager.LoadLetterhead();
        if (kind == ReportKinds.AnnualSummary)
        {
            var summary = AnnualSiteSummaryData.Read(id, AnnualPeriod.LastTwelveMonths(DateTime.Today), DateTime.Now)
                          ?? throw new InvalidOperationException("The site could not be found.");
            return ReportDocuments.ForAnnualSummary(summary with { Letterhead = letterhead });
        }

        var report = DoseReports.Get(id) ?? throw new InvalidOperationException("The dose report could not be found.");
        var units = report.UnitIds.Select(EquipmentManager.GetUnit).OfType<Units>().ToList();
        var display = new DoseReportDisplay(report, EquipmentManager.GetSite(report.SiteId)?.Name, units) { Letterhead = letterhead };
        return ReportDocuments.ForDoseReport(display, DateTime.Now);
    }, ct);
}
