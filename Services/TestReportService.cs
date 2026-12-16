using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using QuestPDF;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>The one entry point for test report PDFs: resolves a test session's template version, builds its context and renders it (Stage D spec §4.3).</summary>
public static class TestReportService
{
    private static bool _configured;

    /// <summary>
    /// The tests of a test session as the report, the image-series test picker and the site batch report show them: the
    /// resolved suite of the session's stamped suite version (with its override layers, whatever has been retired since).
    /// A test session with no stamped suite version, or a database where test suites are not set up, gets the legacy
    /// protocol for its unit type; null when there is none.
    /// </summary>
    public static TestProtocol? ProtocolFor(TestSession session)
    {
        if (session.SuiteVersionId is not null)
        {
            try
            {
                if (Olympus_2.Models.Testing.Suites.ReleaseManager.AssignmentFor(session)?.Resolved is { } resolved)
                    return ProtocolOf(resolved, session);
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                // Suites are not set up in this database: the legacy protocol below.
            }
        }

        return TestProtocolService.For(session.UnitType);
    }

    internal static TestProtocol ProtocolOf(Olympus_2.Models.Testing.Suites.ResolvedSuite resolved, TestSession session) => new()
    {
        Name = session.ProtocolName ?? string.Empty,
        Version = session.ProtocolVersion,
        UnitType = session.UnitType,
        Equipment = resolved.Equipment.ToList(),
        GeneralNotes = resolved.GeneralNotes.ToList(),
        Tests = resolved.TestList.Select(t => new TestDefinition
        {
            Id = t.Id,
            Name = t.Name,
            Section = t.Section,
            Reference = t.Reference is null ? null : Olympus_2.Models.Documents.DocumentReference.Readable(t.Reference),
            Method = t.IsChecklist ? TestMethods.Checklist : t.IsInformational ? "informational" : "formula",
            FormulaUsesTargets = t.Formula.ContainsText(".target}", StringComparison.Ordinal),
            ResultUnit = t.ResultUnit,
            Decimals = t.Decimals,
            Inputs = t.Inputs.Select(i => new TestInput { Id = i.Id, Label = i.Label, Unit = i.Unit, Nominal = i.Nominal }).ToList(),
            Limits = LiteralLimits(t.Limits),
            Criteria = t.Criteria,
            Walkthrough = t.Walkthrough
        }).ToList()
    };

    private static TestLimits? LiteralLimits(Olympus_2.Models.Testing.Suites.SuiteLimits? limits)
    {
        static double? Literal(string? text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

        var min = Literal(limits?.Min);
        var max = Literal(limits?.Max);
        return min is null && max is null ? null : new TestLimits { Min = min, Max = max };
    }

    internal static void Configure()
    {
        if (_configured) return;
        // Community licence: see ShieldingReportService.
        Settings.License = LicenseType.Community;
        Settings.ThrowOnMissingTextGlyphs = false;
        _configured = true;
    }

    /// <summary>e.g. "Prov Test_Siemens Mobilette Elara Max_Annual survey_2026-11-06.pdf".</summary>
    public static string DefaultFileName(Sites site, Units unit, TestSession session) =>
        string.Join("_", GlobalConfig.SafeFileName(site.Name, "Site"), GlobalConfig.SafeFileName(ExportService.UnitLabel(unit), "Unit"),
            GlobalConfig.SafeFileName(session.TestType, "Test"), session.TestDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) + ".pdf";

    /// <summary>
    /// Makes the test report PDF of one test session from its template version (null means Standard version 1). A signed test is read
    /// from the database again: its report never shows values that were not saved. Call it on the UI thread: the context is built on the calling thread, the PDF is rendered on the pool.
    /// </summary>
    public static async Task<byte[]> GeneratePdfAsync(Sites site, Units unit, TestSession session, RenderOptions options, CancellationToken ct)
    {
        if (session.IsImported) return await ImportedTestReport.GeneratePdfAsync(site, unit, session, ct);   // Q37: never in the form of a test report
        (session, var stored) = StoredReport.InPlaceOf(session);
        var layout = ReportTemplateManager.LayoutFor(session.TemplateVersionID);
        var context = await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct);
        var user = GlobalConfig.currentUser;
        return await Task.Run(() => ReportSigning.RenderAsync([stored], user, DateTime.Now,
            (plain, note) => ReportRenderer.Render(layout, context with { CertificateNote = note }, options with { NoArchive = plain })), ct);
    }

    /// <summary>
    /// Makes one PDF holding several test reports (a site visit), each rendered with its own template version. Call it on the
    /// UI thread. Throws <see cref="ArgumentException"/> when the list is empty.
    /// </summary>
    public static async Task<byte[]> GenerateCombinedPdfAsync(IReadOnlyList<(Sites Site, Units Unit, TestSession Session)> reports, string title, RenderOptions options, CancellationToken ct)
    {
        if (reports.Any(r => r.Session.IsImported)) throw new ArgumentException("An imported test has no test report to combine.", nameof(reports));
        if (reports.Count == 0) throw new ArgumentException("There are no tests to put in the report.", nameof(reports));
        var list = new List<(ReportLayout Layout, ReportContext Context)>();
        var storedReports = new List<StoredReport?>();
        foreach (var (site, unit, given) in reports)
        {
            var (session, stored) = StoredReport.InPlaceOf(given);
            storedReports.Add(stored);
            var layout = ReportTemplateManager.LayoutFor(session.TemplateVersionID);
            list.Add((layout, await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct)));
        }
        var user = GlobalConfig.currentUser;
        return await Task.Run(() => ReportSigning.RenderAsync(storedReports, user, DateTime.Now,
            (plain, note) => ReportRenderer.RenderCombined(list.Select(r => (r.Layout, r.Context with { CertificateNote = note })).ToList(), title, options with { NoArchive = plain })), ct);
    }
}
