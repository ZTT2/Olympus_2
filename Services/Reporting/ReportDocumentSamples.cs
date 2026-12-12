using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// RPT.18: the made-up dose report and annual summary the report designer draws a template kind with (its sample data). Nothing is
/// read from or written to the database; the same scenario gives the same data.
/// </summary>
public static class ReportDocumentSamples
{
    /// <summary>The sample context of a template kind in a scenario; null for a scope that is not a template kind.</summary>
    public static ReportContext? For(string? scope, SampleScenario scenario, ReportLetterhead? letterhead = null) => ReportKinds.Of(scope) switch
    {
        ReportKinds.DoseReport => ReportDocuments.ForDoseReport(DoseReportOf(scenario, letterhead), SampleReportContext.SampleDate),
        ReportKinds.AnnualSummary => ReportDocuments.ForAnnualSummary(AnnualSummaryOf(scenario, letterhead)),
        _ => null
    };

    private static string SiteName(SampleScenario scenario) => scenario == SampleScenario.LongText
        ? "Riverside Regional Medical Center and Outpatient Imaging Pavilion, North Campus"
        : "Riverside Imaging Center";

    private static Units SampleUnit(string modality, string make, string model, string serial, string room) =>
        new() { id = 1, SiteID = 1, Modality = modality, Make = make, Model = model, SerialNumber = serial, Room = room };

    /// <summary>A CT dose report from CTDIvol and scan length; no readings in the nothing-recorded scenario.</summary>
    public static DoseReportDisplay DoseReportOf(SampleScenario scenario, ReportLetterhead? letterhead = null)
    {
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (scenario != SampleScenario.NothingRecorded)
        {
            inputs["ctdi"] = "12.5";
            inputs["length"] = "40";
            inputs["region"] = "Chest";
        }
        var report = new DoseReport
        {
            SiteId = 1, PatientMrn = "000123456", ExamType = DoseReport.Ct, ExamDate = SampleReportContext.SampleDate.Date,
            PatientName = scenario == SampleScenario.LongText ? "Alexandria Montgomery-Fitzgerald" : "Jordan Avery",
            Physicist = "Dana Whitfield, MS, DABR", Method = DoseWorksheet.CtDlp, Inputs = inputs,
            FollowUpPlan = scenario == SampleScenario.Typical ? "Review the protocol with the CT lead technologist within 30 days." : null,
            Notes = scenario == SampleScenario.LongText
                ? "The patient was scanned twice after motion on the first series; both series are included in the scan length and the dose-length product."
                : null
        };
        var calculation = DoseWorksheet.Calculate(report.ExamType, report.Method, report.Inputs);
        report.Results = new Dictionary<string, double?>(calculation.Results, StringComparer.OrdinalIgnoreCase);
        return new DoseReportDisplay(report, SiteName(scenario), new[] { SampleUnit("CT", "Siemens", "SOMATOM go.Up", "108452", "CT 1") })
        {
            Letterhead = letterhead is { Name: not null } ? letterhead : SampleReportContext.SampleLetterhead
        };
    }

    /// <summary>A site with three units over the last 12 months; one failed test in the typical scenario, nothing in the nothing-recorded one.</summary>
    public static AnnualSiteSummary AnnualSummaryOf(SampleScenario scenario, ReportLetterhead? letterhead = null)
    {
        var date = SampleReportContext.SampleDate.Date;
        var period = AnnualPeriod.LastTwelveMonths(date);
        var site = new Sites { SiteID = 1, Name = SiteName(scenario) };
        var fail = scenario == SampleScenario.Typical || scenario == SampleScenario.LongText;
        var empty = scenario == SampleScenario.NothingRecorded;
        var units = empty ? new List<AnnualUnitRow>() : new List<AnnualUnitRow>
        {
            new(SampleUnit("CT", "Siemens", "SOMATOM go.Up", "108452", "CT 1"), "CT", "Siemens SOMATOM go.Up", "CT 1", "108452",
                date.AddDays(-20), fail ? "Fail (1 of 24)" : "Pass", "Dana Whitfield", fail ? 1 : 0, date.AddDays(345), "Current", true, false),
            new(SampleUnit("MG", "Hologic", "3Dimensions", "MG-3D-2291", "Mammo"), "MG", "Hologic 3Dimensions", "Mammo", "MG-3D-2291",
                date.AddDays(-140), "Pass", "Dana Whitfield", 0, date.AddDays(225), "Current", true, false),
            new(SampleUnit("RAD", "Carestream", "DRX-Evolution", "DRX-7781", "X-ray 2"), "RAD", "Carestream DRX-Evolution", "X-ray 2", "DRX-7781",
                date.AddDays(-350), "Pass", "Dana Whitfield", 0, date.AddDays(15), "Due soon", true, false)
        };
        var sessions = empty ? new List<AnnualSessionRow>() : units.Select(u => new AnnualSessionRow(u.LastTestDate!.Value,
            $"{u.MakeModel} ({u.Room})", "Annual survey", u.LastResult, u.SignedBy, "Signed " + u.LastTestDate!.Value.ToIsoDay())).ToList();
        var counts = new AnnualSummaryCounts(units.Count, units.Count, empty ? 0 : 1, 0, fail ? 1 : 0, fail ? 1 : 0,
            fail ? new[] { ("Medium", 1) } : Array.Empty<(string, int)>());
        return new AnnualSiteSummary(site, period, SampleReportContext.SampleDate, units, counts, sessions)
        {
            Letterhead = letterhead is { Name: not null } ? letterhead : SampleReportContext.SampleLetterhead
        };
    }
}
