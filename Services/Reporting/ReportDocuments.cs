using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// RPT.18: the dose report and annual summary PDFs through a template of their template kind (glossary: template kind). The newest
/// published version of a template with the kind's scope lays the PDF out; without one, Olympus prints its built-in PDF
/// (<see cref="DoseReportService.GeneratePdf"/>, <see cref="AnnualSiteSummaryService.Generate"/>). The contexts give the Document
/// Table blocks their tables and the <c>dose.*</c> and <c>annual.*</c> tokens their values.
/// </summary>
public static class ReportDocuments
{
    /// <summary>The dosimetry report PDF: the published Dose report template when there is one, else the built-in PDF.</summary>
    public static byte[] DoseReportPdf(DoseReportDisplay display) =>
        PublishedLayout(ReportKinds.DoseReport) is { } layout
            ? ReportRenderer.Render(layout, ForDoseReport(display, DateTime.Now), new RenderOptions(ClientCopy: true))
            : DoseReportService.GeneratePdf(display);

    /// <summary>The annual summary PDF: the published Annual summary template when there is one, else the built-in PDF.</summary>
    public static byte[] AnnualSummaryPdf(AnnualSiteSummary data) =>
        PublishedLayout(ReportKinds.AnnualSummary) is { } layout
            ? ReportRenderer.Render(layout, ForAnnualSummary(data), new RenderOptions(ClientCopy: true))
            : AnnualSiteSummaryService.GeneratePdf(data);

    /// <summary>The layout of the newest published template of a kind; null when none is published or it can't be read.</summary>
    public static ReportLayout? PublishedLayout(string kind)
    {
        try
        {
            return ReportTemplateManager.NewestPublishedLayout(kind) is { } json ? LayoutJson.Read(json).Layout : null;
        }
        catch (DbException e)
        {
            LogService.Warn($"The published {kind} template could not be read; the built-in PDF is used", e);
            return null;
        }
    }

    /// <summary>The report context of a dosimetry report: its facts, results and working as tokens and tables.</summary>
    public static ReportContext ForDoseReport(DoseReportDisplay d, DateTime now)
    {
        var r = d.Report;
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["dose.title"] = d.Title, ["dose.site"] = d.SiteName ?? string.Empty, ["dose.patient"] = d.PatientText,
            ["dose.patientName"] = r.PatientName ?? string.Empty, ["dose.mrn"] = r.PatientMrn, ["dose.examType"] = r.ExamType,
            ["dose.examDate"] = r.ExamDate.ToString("D", CultureInfo.CurrentCulture), ["dose.units"] = d.UnitsText,
            ["dose.method"] = d.MethodText, ["dose.physicist"] = d.PhysicistText, ["dose.result"] = d.ResultSummary,
            ["dose.reference"] = d.ReferenceText ?? string.Empty, ["dose.recalculationNote"] = d.RecalculationNote ?? string.Empty
        };
        var map = d.SkinDoseMap;
        var tables = new Dictionary<string, ReportDocumentTable>(StringComparer.Ordinal)
        {
            ["dose.facts"] = new(new[] { "Item", "Value" }, new IReadOnlyList<string>[]
            {
                new[] { "Patient", d.PatientText }, new[] { "Exam", r.ExamType }, new[] { "Exam date", values["dose.examDate"] },
                new[] { "Units", d.UnitsText }, new[] { "Method", d.MethodText }
            }),
            ["dose.results"] = ReportDocumentTable.Lines("Result", d.Results, "No result"),
            ["dose.inputs"] = ReportDocumentTable.Lines("Value used", d.Inputs),
            ["dose.steps"] = ReportDocumentTable.Lines("Step", d.Steps),
            ["dose.skinDoseMap"] = ReportDocumentTable.Lines("Skin dose map", map is null ? Array.Empty<string>() : new[] { map.PeakText + ".", map.AssumptionsText }),
            ["dose.reference"] = ReportDocumentTable.Lines("Reference", new[] { d.ReferenceText }),
            ["dose.recalculation"] = ReportDocumentTable.Lines("Recalculation", new[] { d.RecalculationNote }) with { Warn = new[] { (0, 0) } },
            ["dose.followUpPlan"] = ReportDocumentTable.Lines("Follow-up plan", new[] { r.FollowUpPlan }),
            ["dose.notes"] = ReportDocumentTable.Lines("Notes", new[] { r.Notes })
        };
        return new ReportContext
        {
            Site = new Sites { Name = d.SiteName },
            Session = new TestSession { TestType = r.ExamType, TestDate = r.ExamDate, Physicist = r.Physicist, Status = TestSession.Complete },
            Letterhead = d.Letterhead,
            Now = now,
            DocumentValues = values,
            DocumentTables = tables,
            DocumentTitle = d.Title
        };
    }

    /// <summary>The report context of an annual summary: its counts as tokens and tiles, its units and sessions as tables.</summary>
    public static ReportContext ForAnnualSummary(AnnualSiteSummary data)
    {
        var counts = data.Counts;
        string N(int n) => n.ToString(CultureInfo.CurrentCulture);
        var siteName = data.Site.Name.TextOr("Site");
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["annual.title"] = AnnualSiteSummaryService.Title, ["annual.site"] = siteName, ["annual.period"] = data.Period.Label,
            ["annual.range"] = data.Period.RangeText, ["annual.asOf"] = data.Period.To.ToIsoDay(),
            ["annual.generated"] = data.Generated.ToString("g", CultureInfo.CurrentCulture), ["annual.units"] = N(counts.Units),
            ["annual.tested"] = N(counts.Tested), ["annual.dueSoon"] = N(counts.DueSoon), ["annual.overdue"] = N(counts.Overdue),
            ["annual.failedTests"] = N(counts.FailedTests), ["annual.sessionsWithFailures"] = N(counts.SessionsWithFailures),
            ["annual.openFollowUps"] = N(counts.OpenFollowUps), ["annual.sessionCount"] = N(data.Sessions.Count)
        };
        var summaryWarn = new List<(int, int)>();
        if (counts.Overdue > 0) summaryWarn.Add((3, 1));
        if (counts.FailedTests > 0) summaryWarn.Add((4, 1));
        var tables = new Dictionary<string, ReportDocumentTable>(StringComparer.Ordinal)
        {
            ["annual.summary"] = new(new[] { "Item", "Count", "Note" }, new IReadOnlyList<string>[]
            {
                new[] { "Units", N(counts.Units), "" }, new[] { "Tested in period", N(counts.Tested), "" },
                new[] { "Due in 30 days", N(counts.DueSoon), "" }, new[] { "Overdue", N(counts.Overdue), "" },
                new[] { "Failed tests", N(counts.FailedTests), $"in {counts.SessionsWithFailures.Plural("test session")}" },
                new[] { "Open follow-ups", N(counts.OpenFollowUps), string.Join(" · ", counts.OpenBySeverity.Select(s => $"{s.Severity} {s.Count}")) }
            }) { Warn = summaryWarn },
            ["annual.units"] = new(new[] { "Modality", "Make / model", "Room", "Last test", "Result", "Signed by", "Open items", "Next due", "Status" },
                data.Units.Select(u => (IReadOnlyList<string>)new[]
                {
                    u.Modality, string.IsNullOrEmpty(u.SerialNumber) ? u.MakeModel : $"{u.MakeModel}\nS/N {u.SerialNumber}", u.Room ?? "—",
                    u.LastTestDate?.ToIsoDay() ?? "—", u.LastResult, u.SignedBy, N(u.OpenFollowUps), u.NextDue?.ToIsoDay() ?? "—", u.Status
                }).ToList())
            {
                Widths = new[] { 1.1, 2, 0.9, 1.1, 1.6, 1.3, 0.7, 1, 1.3 },
                Warn = data.Units.Select((u, i) => (u, i)).Where(x => IsFail(x.u.LastResult)).Select(x => (x.i, 4)).ToList(),
                EmptyText = "No units at this site in the period."
            },
            ["annual.sessions"] = new(new[] { "Test date", "Unit", "Test type", "Result", "Physicist", "Signed" },
                data.Sessions.Select(s => (IReadOnlyList<string>)new[] { s.TestDate.ToIsoDay(), s.Unit, s.TestType, s.Result, s.Physicist, s.Signed }).ToList())
            {
                Widths = new[] { 1, 2.2, 1.4, 1.6, 1.4, 1.8 },
                Warn = data.Sessions.Select((s, i) => (s, i)).Where(x => IsFail(x.s.Result)).Select(x => (x.i, 3)).ToList(),
                EmptyText = "No completed test sessions in the period."
            }
        };
        return new ReportContext
        {
            Site = data.Site,
            Session = new TestSession { TestType = AnnualSiteSummaryService.Title, TestDate = data.Period.To, Status = TestSession.Complete },
            Letterhead = data.Letterhead,
            Now = data.Generated,
            DocumentValues = values,
            DocumentTables = tables,
            DocumentTitle = $"{AnnualSiteSummaryService.Title} · {data.Site.Name} · {data.Period.Label}"
        };
    }

    private static bool IsFail(string? text) => text?.StartsWith("Fail", StringComparison.Ordinal) == true;
}
