using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Olympus_2.Services.Imaging;
using QuestPDF;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>Everything the test report needs. The protocol (when available) supplies input labels and criteria.</summary>
public sealed record TestReportData(Sites Site, Units Unit, TestSession Session, TestProtocol? Protocol)
{
    /// <summary>Key images for the optional Images section (<see cref="ReportImages.ForSessionAsync"/>); none by default.</summary>
    public IReadOnlyList<ReportImage> Images { get; init; } = Array.Empty<ReportImage>();

    /// <summary>The practice brand printed at the top of the first page (glossary: report letterhead); none by default.</summary>
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;
}

/// <summary>Builds the PDF report of a test session with QuestPDF (same look as the shielding report).</summary>
public static class TestReportService
{
    private const string Ink = "#111113";
    private const string Muted = "#5F5F66";
    private const string Rule = "#D4D4D8";
    private const string Fill = "#F4F4F5";
    private const string HeaderFill = "#E4E4E7";
    private const string FailColor = "#B42318";
    private const string PassColor = "#1E7B4B";

    private static CultureInfo C => CultureInfo.CurrentCulture;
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
                if (new Olympus_2.Models.Testing.Suites.ReleaseManager().AssignmentFor(session)?.Resolved is { } resolved)
                    return ProtocolOf(resolved, session);
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
                // Suites are not set up in this database: the legacy protocol below.
            }
        }

        return TestProtocolService.For(session.UnitType);
    }

    private static TestProtocol ProtocolOf(Olympus_2.Models.Testing.Suites.ResolvedSuite resolved, TestSession session) => new()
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
            Reference = t.Reference,
            Method = t.IsChecklist ? TestMethods.Checklist : t.IsInformational ? "informational" : "formula",
            FormulaUsesTargets = t.Formula?.Contains(".target}", StringComparison.Ordinal) == true,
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
    /// Makes the test report PDF of one test session from its template version (null means Standard version 1). Call it on the
    /// UI thread: the context is built on the calling thread, the PDF is rendered on the pool.
    /// </summary>
    public static async Task<byte[]> GeneratePdfAsync(Sites site, Units unit, TestSession session, RenderOptions options, CancellationToken ct)
    {
        var layout = new ReportTemplateManager().LayoutFor(session.TemplateVersionID);
        var context = await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct);
        return await Task.Run(() => ReportRenderer.Render(layout, context, options), ct);
    }

    /// <summary>
    /// Makes one PDF holding several test reports (a site visit), each rendered with its own template version. Call it on the
    /// UI thread. Throws <see cref="ArgumentException"/> when the list is empty.
    /// </summary>
    public static async Task<byte[]> GenerateCombinedPdfAsync(IReadOnlyList<(Sites Site, Units Unit, TestSession Session)> reports, string title, RenderOptions options, CancellationToken ct)
    {
        if (reports.Count == 0) throw new ArgumentException("There are no tests to put in the report.", nameof(reports));
        var manager = new ReportTemplateManager();
        var list = new List<(ReportLayout Layout, ReportContext Context)>();
        foreach (var (site, unit, session) in reports)
        {
            var layout = manager.LayoutFor(session.TemplateVersionID);
            list.Add((layout, await ReportContextBuilder.CreateAsync(site, unit, session, layout, ct)));
        }
        return await Task.Run(() => ReportRenderer.RenderCombined(list, title, options), ct);
    }

    public static byte[] GeneratePdf(TestReportData data)
    {
        using var ms = new MemoryStream();
        Generate(data, ms);
        return ms.ToArray();
    }

    public static void Generate(TestReportData data, Stream output)
    {
        Configure();
        Document.Create(doc => ComposePage(doc, data))
            .WithMetadata(new DocumentMetadata
            {
                Title = $"{data.Session.TestType} – {ExportService.UnitLabel(data.Unit)}",
                Author = data.Session.Physicist ?? "Olympus",
                Subject = $"{data.Site.Name} – {ExportService.UnitLabel(data.Unit)}",
                Creator = data.Letterhead.CreatorName,
                Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(output);
    }

    /// <summary>
    /// One PDF holding several tests (a site visit): each test starts on a new page, laid out exactly as its own report,
    /// so the combined file can be split or read one unit at a time.
    /// </summary>
    public static byte[] GenerateCombinedPdf(IReadOnlyList<TestReportData> reports, string title)
    {
        if (reports.Count == 0) throw new ArgumentException("There are no tests to put in the report.", nameof(reports));
        Configure();
        using var ms = new MemoryStream();
        Document.Create(doc =>
            {
                foreach (var data in reports) ComposePage(doc, data);
            })
            .WithMetadata(new DocumentMetadata
            {
                Title = title, Author = reports[0].Session.Physicist ?? "Olympus", Subject = reports[0].Site.Name ?? "Site visit",
                Creator = reports[0].Letterhead.CreatorName, Producer = "Olympus (QuestPDF)"
            })
            .GeneratePdf(ms);
        return ms.ToArray();
    }

    private static void ComposePage(IDocumentContainer doc, TestReportData data)
    {
        doc.Page(page =>
        {
            page.Size(PageSizes.Letter);
            page.Margin(0.6f, Unit.Inch);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(s => s.FontSize(9).FontColor(Ink).FontFamily("Lato"));
            page.Header().Column(h =>
            {
                h.Item().ShowOnce().Element(l => ReportLetterhead.Compose(l, data.Letterhead));
                h.Item().Element(c => Header(c, data));
            });
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(14);
                col.Item().Element(c => TitleBlock(c, data));
                col.Item().Element(c => InfoPanels(c, data));
                if (data.Session.Instruments.Count > 0)
                    col.Item().Element(c => InstrumentsTable(c, data));
                col.Item().Element(c => ResultsTable(c, data));
                col.Item().Element(c => Readings(c, data));
                if (data.Images.Count > 0)
                    col.Item().Element(c => ImagesSection(c, data.Images));
                if (!string.IsNullOrWhiteSpace(data.Session.Notes))
                    col.Item().Element(c => Section(c, "Notes", inner => inner.Text(data.Session.Notes!)));
                col.Item().Element(c => SignOff(c, data));
            });
            page.Footer().Element(f => Footer(f, data));
        });
    }

    private static void Header(IContainer c, TestReportData data)
    {
        c.BorderBottom(0.75f).BorderColor(Rule).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("MEDICAL PHYSICS TEST REPORT").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                col.Item().Text(data.Session.TestType).FontSize(11).SemiBold();
            });
            row.RelativeItem().AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text($"{data.Site.Name} · {ExportService.UnitLabel(data.Unit)}").FontSize(8.5f);
                col.Item().AlignRight().Text($"{data.Session.TestDate.ToString("d", C)} · {data.Session.Status}")
                    .FontSize(8).FontColor(Muted);
            });
        });
    }

    private static void Footer(IContainer c, TestReportData data)
    {
        c.BorderTop(0.75f).BorderColor(Rule).PaddingTop(5).Row(row =>
        {
            row.RelativeItem().Text($"Generated {DateTime.Now.ToString("g", C)} by Olympus · {data.Session.ProtocolName} v{data.Session.ProtocolVersion}")
                .FontSize(7.5f).FontColor(Muted);
            row.AutoItem().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        });
    }

    private static void TitleBlock(IContainer c, TestReportData data)
    {
        var u = data.Unit;
        var result = data.Session.OverallResult ?? TestStatus.Incomplete;
        c.Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text(ExportService.UnitLabel(u)).FontSize(20).SemiBold();
                col.Item().Text($"{data.Site.Name} · {u.Modality}" + (string.IsNullOrWhiteSpace(u.Room) ? "" : $" · Room {u.Room}"))
                    .FontSize(10.5f).FontColor(Muted);
            });
            row.AutoItem().AlignMiddle().Border(1).BorderColor(StatusColor(result)).PaddingVertical(6).PaddingHorizontal(14)
                .Text(result.ToUpperInvariant()).FontSize(12).SemiBold().FontColor(StatusColor(result));
        });
    }

    private static void InfoPanels(IContainer c, TestReportData data)
    {
        var s = data.Session;
        var u = data.Unit;
        var results = s.Results;
        c.Row(row =>
        {
            row.Spacing(12);
            row.RelativeItem().Element(x => KeyValuePanel(x, "Equipment", new (string, string?)[]
            {
                ("Site", data.Site.Name), ("Facility", data.Site.FacilityName), ("Modality", u.Modality),
                ("Make / model", ExportService.UnitLabel(u)), ("Serial number", u.SerialNumber), ("Local ID", u.LocalID),
                ("Room", u.Room)
            }));
            row.RelativeItem().Element(x => KeyValuePanel(x, "Test", new (string, string?)[]
            {
                ("Date", s.TestDate.ToString("D", C)), ("Type", s.TestType), ("Physicist", s.Physicist), ("Status", s.Status),
                ("Protocol", $"{s.ProtocolName} (v{s.ProtocolVersion})"),
                ("Results", $"{results.Count(r => r.Status == TestStatus.Pass)} pass · {results.Count(r => r.Status == TestStatus.Fail)} fail · " +
                            $"{results.Count(r => r.Status is TestStatus.Incomplete or TestStatus.NotPerformed)} not done" +
                            (results.Any(r => r.Status == TestStatus.Recorded) ? $" · {results.Count(r => r.Status == TestStatus.Recorded)} recorded" : ""))
            }));
        });
    }

    /// <summary>The test equipment used, with the calibration recorded for it when the test was saved.</summary>
    private static void InstrumentsTable(IContainer c, TestReportData data)
    {
        Section(c, "Test equipment", body => body.Table(t =>
        {
            t.ColumnsDefinition(cols =>
            {
                cols.RelativeColumn(2.2f);
                cols.RelativeColumn(2f);
                cols.RelativeColumn(1.4f);
                cols.RelativeColumn(1.3f);
            });
            t.Header(h =>
            {
                foreach (var title in new[] { "Instrument", "Make / model", "Serial number", "Calibration due" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(8);
            });

            var i = 0;
            foreach (var instrument in data.Session.Instruments)
            {
                var shade = ++i % 2 == 0;
                Cell(t, shade).Text(instrument.Name).SemiBold();
                Cell(t, shade).Text(instrument.MakeModel ?? "—");
                Cell(t, shade).Text(instrument.SerialNumber ?? "—");
                Cell(t, shade).Text(instrument.CalibrationDue?.ToString("d", C) ?? "Not recorded");
            }
        }));
    }

    private static void ResultsTable(IContainer c, TestReportData data)
    {
        Section(c, "Summary of results", body => body.Table(t =>
        {
            t.ColumnsDefinition(cols =>
            {
                cols.ConstantColumn(20);
                cols.RelativeColumn(2.6f);
                cols.RelativeColumn(1.2f);
                cols.RelativeColumn(1.2f);
                cols.RelativeColumn(1.3f);
                cols.RelativeColumn(0.9f);
            });
            t.Header(h =>
            {
                foreach (var title in new[] { "#", "Test", "Section", "Result", "Limits", "Status" })
                    h.Cell().Element(HeaderCell).Text(title).SemiBold().FontSize(8);
            });

            var i = 0;
            foreach (var r in data.Session.Results)
            {
                i++;
                var shade = i % 2 == 0;
                Cell(t, shade).Text(i.ToString(C)).FontColor(Muted);
                Cell(t, shade).Text(r.TestName).SemiBold();
                Cell(t, shade).Text(r.Section ?? "—");
                Cell(t, shade).Text(r.ResultValue is null ? "—" : $"{r.ResultDisplay} {r.ResultUnit}".Trim());
                Cell(t, shade).Text(LimitText(r));
                Cell(t, shade).Text(StatusText(r)).SemiBold().FontColor(StatusColor(r.Status));
            }
        }));
    }

    /// <summary>The readings behind each result, with each test's criteria and notes.</summary>
    private static void Readings(IContainer c, TestReportData data)
    {
        Section(c, "Readings", body => body.Column(col =>
        {
            col.Spacing(10);
            foreach (var r in data.Session.Results.Where(r => r.Inputs.Count > 0 || !string.IsNullOrWhiteSpace(r.Notes)))
            {
                var definition = data.Protocol?.Find(r.TestId);
                col.Item().ShowEntire().Column(test =>
                {
                    test.Spacing(3);
                    test.Item().Text(t =>
                    {
                        t.Span(r.TestName).SemiBold();
                        t.Span($"   {StatusText(r)}").FontColor(StatusColor(r.Status)).SemiBold();
                    });
                    if (definition?.Criteria is { Length: > 0 } criteria)
                        test.Item().Text(criteria).FontSize(8).FontColor(Muted);
                    var rows = ReadingRows(r, definition);
                    if (rows.Count > 0)
                        test.Item().Table(t =>
                        {
                            t.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(3);
                                cols.RelativeColumn(1);
                                cols.RelativeColumn(1);
                            });
                            t.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("Reading").FontSize(7.5f).SemiBold();
                                h.Cell().Element(HeaderCell).Text("Target").FontSize(7.5f).SemiBold();
                                h.Cell().Element(HeaderCell).Text("Entered").FontSize(7.5f).SemiBold();
                            });
                            var j = 0;
                            foreach (var (label, target, value) in rows)
                            {
                                var shade = ++j % 2 == 0;
                                Cell(t, shade).Text(label).FontSize(8);
                                Cell(t, shade).Text(target).FontSize(8);
                                Cell(t, shade).Text(value).FontSize(8);
                            }
                        });
                    if (!string.IsNullOrWhiteSpace(r.Notes))
                        test.Item().Text($"Notes: {r.Notes}").FontSize(8);
                });
            }
        }));
    }

    /// <summary>The status column of a result: its status, so a Recorded result prints "Recorded" (it has no pass/fail judgement).</summary>
    internal static string StatusText(TestResult r) => r.Status;

    /// <summary>The limits column of a result: nothing ("—") for a Recorded result, otherwise its limits.</summary>
    internal static string LimitText(TestResult r) => r.Status == TestStatus.Recorded ? "—" : r.LimitDisplay;

    /// <summary>
    /// The readings of a multi-reading input as one line: the readings as entered, comma-separated, then their mean in
    /// brackets (to the test's decimals), for example "12.1, 12.3, 12.2 (mean 12.2)". A reading not yet entered prints "—"
    /// and is left out of the mean. Null when the stored values hold no multi-reading key for this input.
    /// </summary>
    internal static string? MultiReadingText(TestResult r, string inputId)
    {
        var slots = new SortedDictionary<int, string?>();
        foreach (var (key, value) in r.Inputs)
            if (key.Contains('#') && Olympus_2.Models.Testing.Suites.ReadingKeys.TryParse(key, out var id, out var index)
                && string.Equals(id, inputId, StringComparison.OrdinalIgnoreCase))
                slots[index] = value;
        if (slots.Count == 0) return null;

        var parts = new List<string>();
        var numbers = new List<double>();
        for (var i = 1; i <= slots.Keys.Max(); i++)
        {
            slots.TryGetValue(i, out var text);
            var parsed = Olympus_2.Models.Testing.Suites.ReadingKeys.ParseNumber(text);
            // A stored reading is written with a point; it is printed in the culture used for the mean.
            parts.Add(parsed is not null ? InCulture(text!) : string.IsNullOrWhiteSpace(text) ? "—" : text.Trim());
            if (parsed is { } number) numbers.Add(number);
        }

        var line = string.Join(", ", parts);
        return numbers.Count == 0 ? line : $"{line} (mean {TestFormat.Number(numbers.Average(), r.Decimals)})";
    }

    /// <summary>A stored reading (written with a point) with the decimal separator of the report's culture, keeping its digits as typed.</summary>
    private static string InCulture(string storedNumber) => storedNumber.Trim().Replace(".", C.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);

    internal static List<(string Label, string Target, string Value)> ReadingRows(TestResult r, TestDefinition? definition)
    {
        var rows = new List<(string, string, string)>();
        if (definition is not null)
        {
            foreach (var input in definition.Inputs)
            {
                var multi = definition.IsChecklist ? null : MultiReadingText(r, input.Id);
                var value = multi ?? (r.Inputs.TryGetValue(input.Id, out var v) && !string.IsNullOrWhiteSpace(v)
                    ? Olympus_2.Models.Testing.Suites.ReadingKeys.ParseNumber(v) is not null ? InCulture(v) : v
                    : "—");
                var target = definition.HasTargets ? TestEvaluator.Target(input, r.Inputs)?.ToString(C) ?? "—" : "";
                var unit = string.IsNullOrWhiteSpace(input.Unit) ? "" : " " + input.Unit;
                rows.Add((input.Label, target.Length > 0 && target != "—" ? target + unit : target,
                    value == "—" || definition.IsChecklist ? value : value + unit));
            }
        }
        else
        {
            // The protocol no longer has this test: show what was stored.
            foreach (var (key, value) in r.Inputs)
                rows.Add((key, "", value ?? "—"));
        }

        return rows;
    }

    /// <summary>
    /// A signed test prints the signature (name, credentials, date and version). An unsigned test leaves lines to sign by hand.
    /// </summary>
    private static void SignOff(IContainer c, TestReportData data)
    {
        var s = data.Session;
        if (s.IsSigned)
        {
            c.PaddingTop(10).Border(0.75f).BorderColor(Rule).Padding(8).Column(col =>
            {
                col.Item().Text("ELECTRONICALLY SIGNED").FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.08f);
                col.Item().Text($"{s.SignedBy}, {s.SignedCredentials}").FontSize(10).SemiBold();
                col.Item().Text($"Signed {s.SignedDate!.Value.ToLocalTime().ToString("f", C)}").FontSize(8).FontColor(Muted);
                if (s.Version > 1)
                    col.Item().Text($"Amended after signing: version {s.Version}. The audit trail records each change and its reason.")
                        .FontSize(8).FontColor(Muted);
            });
            return;
        }

        c.PaddingTop(10).Row(row =>
        {
            row.Spacing(24);
            row.RelativeItem().Column(col =>
            {
                col.Item().PaddingTop(18).BorderBottom(0.75f).BorderColor(Ink).Text(" ");
                col.Item().Text($"Medical physicist{(string.IsNullOrWhiteSpace(s.Physicist) ? "" : $": {s.Physicist}")}")
                    .FontSize(8).FontColor(Muted);
            });
            row.ConstantItem(150).Column(col =>
            {
                col.Item().PaddingTop(18).BorderBottom(0.75f).BorderColor(Ink).Text(" ");
                col.Item().Text("Date").FontSize(8).FontColor(Muted);
            });
        });
    }

    // ------------------------------------------------------------------ building blocks

    private static string StatusColor(string? status) => status switch
    {
        TestStatus.Pass => PassColor,
        TestStatus.Fail => FailColor,
        _ => Muted
    };

    /// <summary>Key images, two per row, each with its caption underneath; a missing file prints only its caption.</summary>
    private static void ImagesSection(IContainer c, IReadOnlyList<ReportImage> images)
    {
        Section(c, "Images", body => body.Column(col =>
        {
            col.Spacing(10);
            for (var i = 0; i < images.Count; i += 2)
            {
                var pair = images.Skip(i).Take(2).ToList();
                col.Item().ShowEntire().Row(row =>
                {
                    row.Spacing(10);
                    foreach (var image in pair)
                        row.RelativeItem().Column(cell =>
                        {
                            cell.Spacing(3);
                            if (image.Png.Length > 0) cell.Item().Image(image.Png).FitWidth();
                            cell.Item().Text(image.Caption).FontSize(8).FontColor(image.Png.Length > 0 ? Muted : FailColor);
                        });
                    if (pair.Count == 1) row.RelativeItem();
                });
            }
        }));
    }

    private static void Section(IContainer c, string title, Action<IContainer> body)
    {
        c.Column(col =>
        {
            col.Item().PaddingBottom(4).Text(title.ToUpperInvariant()).FontSize(8).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            col.Item().Element(body);
        });
    }

    private static void KeyValuePanel(IContainer c, string title, IEnumerable<(string Key, string? Value)> rows)
    {
        c.Background(Fill).Padding(10).Column(col =>
        {
            col.Spacing(3);
            col.Item().PaddingBottom(3).Text(title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(Muted).LetterSpacing(0.06f);
            foreach (var (key, value) in rows)
                col.Item().Row(r =>
                {
                    r.ConstantItem(85).Text(key).FontColor(Muted);
                    r.RelativeItem().Text(string.IsNullOrWhiteSpace(value) ? "—" : value!);
                });
        });
    }

    private static IContainer HeaderCell(IContainer c) => c.Background(HeaderFill).PaddingVertical(4).PaddingHorizontal(5);

    private static IContainer Cell(TableDescriptor t, bool shade) =>
        t.Cell().Background(shade ? Fill : Colors.White).BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(5);
}
