using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using static Olympus_2.Services.Reporting.Blocks.ReportStyle;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Services.Reporting.Blocks;

/// <summary>The table blocks of a test report: the summary table of results and the readings behind each result.</summary>
public static class TableBlocks
{
    /// <summary>The table block renderers (summaryTable and readings).</summary>
    public static IReadOnlyList<IBlockRenderer> All { get; } = new IBlockRenderer[] { new SummaryTableBlock(), new ReadingsBlock() };

    private static CultureInfo C => CultureInfo.CurrentCulture;

    /// <summary>The limits column of a result: nothing ("—") for a Recorded result, otherwise its limits.</summary>
    internal static string LimitText(TestResult r) => r.Status == TestStatus.Recorded ? "—" : r.LimitDisplay;

    /// <summary>A stored reading (written with a point) with the decimal separator of the report's culture, keeping its digits as typed.</summary>
    internal static string InCulture(string storedNumber) =>
        storedNumber.Trim().Replace(".", C.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);

    /// <summary>The number of readings a fixed-count input takes (2 to 20), or 0 when the input takes one reading or as many as are entered.</summary>
    internal static int FixedCount(SuiteInput? input)
    {
        if (input is null) return 0;
        var rule = input.ReadingRule;
        if (rule == "1" || string.Equals(rule, "n", StringComparison.OrdinalIgnoreCase)) return 0;
        return int.TryParse(rule, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count > 1 ? count : 0;
    }

    /// <summary>
    /// The readings of a multi-reading input as one line: the readings as entered, comma-separated, then their mean in
    /// brackets (to the test's decimals), for example "12.1, 12.3, 12.2 (mean 12.2)". A reading not yet entered prints "—"
    /// and is left out of the mean. The list runs to <paramref name="fixedCount"/> readings (a fixed-count input), so a
    /// missing reading shows. Null when the stored values hold no multi-reading key for this input.
    /// </summary>
    internal static string? MultiReadingText(TestResult r, string inputId, int fixedCount = 0)
    {
        var slots = new SortedDictionary<int, string?>();
        foreach (var (key, value) in r.Inputs)
            if (key.Contains('#') && ReadingKeys.TryParse(key, out var id, out var index)
                && string.Equals(id, inputId, StringComparison.OrdinalIgnoreCase))
                slots[index] = value;
        if (slots.Count == 0) return null;

        var parts = new List<string>();
        var numbers = new List<double>();
        for (var i = 1; i <= Math.Max(slots.Keys.Max(), fixedCount); i++)
        {
            slots.TryGetValue(i, out var text);
            var parsed = ReadingKeys.ParseNumber(text);
            parts.Add(parsed is not null ? InCulture(text!) : text.TextOr("—"));
            if (parsed is { } number) numbers.Add(number);
        }

        var line = string.Join(", ", parts);
        return numbers.Count == 0 ? line : $"{line} (mean {TestFormat.Number(numbers.Average(), r.Decimals)})";
    }

    /// <summary>The label, target and entered value of each input of a test, from the protocol definition; without one, the stored values.</summary>
    internal static List<(string Label, string Target, string Value)> ReadingRows(TestResult r, TestDefinition? definition, ResolvedSuite? suite)
    {
        var rows = new List<(string, string, string)>();
        if (definition is not null)
        {
            var suiteInputs = suite?.Find(r.TestId)?.Test.Inputs;
            foreach (var input in definition.Inputs)
            {
                var count = FixedCount(suiteInputs?.FirstOrDefault(i => string.Equals(i.Id, input.Id, StringComparison.OrdinalIgnoreCase)));
                var multi = definition.IsChecklist ? null : MultiReadingText(r, input.Id, count);
                var value = multi ?? (r.Inputs.TryGetValue(input.Id, out var v) && !string.IsNullOrWhiteSpace(v)
                    ? ReadingKeys.ParseNumber(v) is not null ? InCulture(v) : v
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

    /// <summary>Draws a bitmap at most <paramref name="percent"/> percent of the width, left aligned; it moves to the next page rather than shrink.</summary>
    internal static void LimitedImage(IContainer container, byte[] png, int percent, ReportContext context) =>
        ReportStyle.PictureBox(container, png, context, percent, 200);

    /// <summary>The sections a property names: a text is a one-section list; null when the property is not set.</summary>
    internal static IReadOnlyList<string>? SectionNames(ReportBlock block, string name)
    {
        if (!block.Props.TryGetPropertyValue(name, out var node) || node is null) return null;
        if (node is JsonArray) return block.Strings(name);
        return block.Str(name) is { } single ? new[] { single } : null;
    }
}

/// <summary>The summaryTable block: one row per result with the chosen columns.</summary>
internal sealed class SummaryTableBlock : IBlockRenderer
{
    private static readonly string[] DefaultColumns = { "number", "test", "section", "result", "limits", "status" };
    private static readonly string[] KnownColumns = { "number", "test", "section", "result", "limits", "status", "verdicts", "previous", "change", "notes" };

    /// <inheritdoc />
    public string Type => "summaryTable";

    /// <inheritdoc />
    public bool IsEmpty(ReportBlock block, ReportContext context) => Rows(block, context).Count == 0;

    private static CultureInfo C => CultureInfo.CurrentCulture;

    internal static List<TestResult> Rows(ReportBlock block, ReportContext context)
    {
        var filter = block.Str("filter") ?? "all";
        var section = TableBlocks.SectionNames(block, "section")?.FirstOrDefault();
        IEnumerable<TestResult> results = context.Session.Results;
        if (string.Equals(filter, "failed", StringComparison.OrdinalIgnoreCase))
            results = results.Where(r => r.Status == TestStatus.Fail);
        else if (string.Equals(filter, "section", StringComparison.OrdinalIgnoreCase))
            results = results.Where(r => string.Equals(r.Section, section, StringComparison.OrdinalIgnoreCase));
        return results.ToList();
    }

    private static string Header(string column) => column switch
    {
        "number" => "#",
        "test" => "Test",
        "section" => "Section",
        "result" => "Result",
        "limits" => "Limits",
        "status" => "Status",
        "previous" => "Previous",
        "change" => "Change",
        "verdicts" => "Regulatory limits",
        _ => "Notes"
    };

    private static void Width(TableColumnsDefinitionDescriptor cols, string column)
    {
        switch (column)
        {
            case "number": cols.ConstantColumn(20); break;
            case "test": cols.RelativeColumn(2.6f); break;
            case "section": cols.RelativeColumn(1.2f); break;
            case "result": cols.RelativeColumn(1.2f); break;
            case "limits": cols.RelativeColumn(1.3f); break;
            case "status": cols.RelativeColumn(0.9f); break;
            case "previous": cols.RelativeColumn(1.2f); break;
            case "change": cols.RelativeColumn(1f); break;
            case "verdicts": cols.RelativeColumn(2f); break;
            default: cols.RelativeColumn(2f); break;
        }
    }

    /// <summary>The value the test was last measured at: the result's own, else the previous test session's result of the same test.</summary>
    private static double? PreviousOf(TestResult r, ReportContext context) => ReportInsights.PreviousValue(r, context);

    private static string Previous(TestResult r, ReportContext context) =>
        PreviousOf(r, context) is { } p ? TestFormat.Number(p, r.Decimals) : "—";

    private static string Change(TestResult r, ReportContext context)
    {
        if (PreviousOf(r, context) is not { } p || r.ResultValue is not { } v) return "—";
        var diff = Math.Round(v - p, Math.Clamp(r.Decimals, 0, 6));
        return (diff < 0 ? "-" : "+") + TestFormat.Number(Math.Abs(diff), r.Decimals);
    }

    /// <summary>"84.1 kV ± 1.2 kV (k=2)": the result with its measurement uncertainty when it has one (Q40).</summary>
    internal static string ResultText(TestResult r) => $"{r.ResultDisplay} {r.ResultUnit}".Trim() + (r.Uncertainty is null ? string.Empty : " " + r.UncertaintyText);

    /// <summary>"Meets Texas, 25 TAC 289.227" and one such line for each other authority verdict; "—" without any.</summary>
    internal static string VerdictsText(TestResult r) =>
        r.Verdicts.Count == 0 || r.ResultValue is null ? "—" : string.Join("\n", r.Verdicts.Select(v => v.Text));

    /// <summary>The status colour, amber for a pass near its limit (RPT.12).</summary>
    private static string StatusColorOf(TestResult r, ReportContext context) =>
        ReportInsights.IsNearLimit(r, context) ? ReportInsights.NearLimitColor : StatusColor(r.Status);

    private static string CellText(string column, TestResult r, int number, ReportContext context, string? notPerformed = null) => column switch
    {
        "number" => number.ToString(C),
        "test" => r.TestName,
        "section" => r.Section ?? "—",
        "result" => r.ResultValue is null ? "—" : ResultText(r),
        "limits" => TableBlocks.LimitText(r),
        "status" => r.MissingFeature is { } missing ? UnitFeatures.NotApplicableText(missing)
            : r.Status == TestStatus.NotPerformed && !string.IsNullOrWhiteSpace(notPerformed) ? notPerformed.Trim()
            : ReportInsights.IsNearLimit(r, context) ? $"{r.Status} · {ReportInsights.NearLimitText}" : r.IsMarginalFail ? $"{r.Status} · marginal" : r.Status,
        "previous" => Previous(r, context),
        "change" => Change(r, context),
        "verdicts" => VerdictsText(r),
        _ => string.IsNullOrWhiteSpace(r.Notes) ? "—" : r.Notes
    };

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var columns = block.Strings("columns").Select(c => c.Trim().ToLowerInvariant())
            .Where(c => KnownColumns.Contains(c)).Distinct().ToList();
        if (columns.Count == 0) columns = DefaultColumns.ToList();
        var rows = Rows(block, context);
        // Authority verdicts are part of the result: a table of results that have them shows them after the status, listed or not.
        if (!columns.Contains("verdicts") && rows.Any(r => r.Verdicts.Count > 0))
            columns.Insert(columns.Contains("status") ? columns.IndexOf("status") + 1 : columns.Count, "verdicts");
        var group = block.Flag("groupBySection");
        var testColor = block.Str("testColor") == "accent" ? context.Layout.Styles.Accent : Ink;
        var statusColor = block.Flag("statusColor", true);
        // The headers line up with the columns in order; a blank or missing one keeps the column's own name.
        var custom = block.Strings("headers");
        // RPT.02: the previous column can carry the previous visit's year ("2025") instead of "Previous".
        var previousYear = block.Flag("previousYear") && context.Previous is { } prior ? prior.TestDate.Year.ToString(CultureInfo.InvariantCulture) : null;
        string HeaderOf(int i) => i < custom.Count && !string.IsNullOrWhiteSpace(custom[i]) ? custom[i].Trim()
            : columns[i] == "previous" && previousYear is not null ? previousYear : Header(columns[i]);
        var notPerformed = block.Str("notPerformedText");

        if (block.Str("style") == "practice")
        {
            var indented = block.Strings("indent").Select(x => x.Trim()).ToHashSet(StringComparer.Ordinal);
            ComposePractice(container, columns, rows, HeaderOf, testColor, statusColor, context,
                string.IsNullOrWhiteSpace(notPerformed) ? PracticeNotPerformed : notPerformed, indented, block.Flag("compact"));
            return;
        }

        // One band per section when grouped, otherwise one list without a band.
        var bands = group
            ? rows.GroupBy(r => r.Section ?? "Other").Select(g => (Band: (string?)g.Key, Rows: g.ToList())).ToList()
            : new List<(string? Band, List<TestResult> Rows)> { (null, rows) };

        ReportStyle.Section(container, block.Str("title") ?? "Summary of results", body => body.Table(t =>
        {
            t.ColumnsDefinition(cols => { foreach (var c in columns) Width(cols, c); });
            t.Header(h =>
            {
                for (var i = 0; i < columns.Count; i++)
                    h.Cell().Element(HeaderCell).Text(HeaderOf(i)).SemiBold().FontSize(8);
            });

            var number = 0;
            var total = bands.Sum(b => b.Item2.Count());
            foreach (var (band, bandRows) in bands)
            {
                if (band is not null)
                    t.Cell().ColumnSpan((uint)columns.Count).Element(HeaderCell).Text(band).SemiBold().FontSize(8);
                foreach (var r in bandRows)
                {
                    number++;
                    var shade = number % 2 == 0;
                    var last = number == total;
                    foreach (var c in columns)
                    {
                        var text = Cell(t, shade, context, last).Text(CellText(c, r, number, context, notPerformed));
                        if (c == "number") text.FontColor(Muted);
                        else if (c == "test") text.SemiBold().FontColor(testColor);
                        else if (c == "status") text.SemiBold().FontColor(statusColor ? StatusColorOf(r, context) : Ink);
                    }
                }
            }
        }));
    }

    /// <summary>
    /// The practice's summary table: an accent header row in white, centred; compact rows of black text with a thin black line
    /// under each; every column but the test name centred. A Not performed test prints "N/A", as the practice's Excel templates do.
    /// </summary>
    private const string PracticeNotPerformed = "N/A";

    private static void ComposePractice(IContainer container, List<string> columns, List<TestResult> rows, Func<int, string> headerOf,
        string testColor, bool statusColor, ReportContext context, string notPerformed, IReadOnlySet<string> indented, bool compact)
    {
        // Compact rows fit a long summary (about 45 tests) on one page, as the Excel's summary sheet does.
        var padding = compact ? 0.25f : 1.5f;
        var size = compact ? 7f : 8f;
        var accent = context.Layout.Styles.Accent;
        container.Table(t =>
        {
            t.ColumnsDefinition(cols => { foreach (var c in columns) Width(cols, c); });
            t.Header(h =>
            {
                for (var i = 0; i < columns.Count; i++)
                    h.Cell().Background(accent).PaddingVertical(3).PaddingHorizontal(4).AlignCenter()
                        .Text(headerOf(i)).SemiBold().FontSize(8).FontColor("#FFFFFF");
            });
            var number = 0;
            foreach (var r in rows)
            {
                number++;
                var last = number == rows.Count;
                foreach (var c in columns)
                {
                    var cell = t.Cell().BorderBottom(last ? 0 : 0.5f).BorderColor(Ink).PaddingVertical(padding).PaddingHorizontal(4);
                    // An indented test is a sub-row of the test above it, as the Excel's summary prints the transducer tests.
                    if (c == "test" && indented.Contains(r.TestId)) cell = cell.PaddingLeft(14);
                    var value = c == "status" && r.Status == TestStatus.NotPerformed && r.MissingFeature is null ? notPerformed : CellText(c, r, number, context);
                    var text = (c == "test" ? cell : cell.AlignCenter()).Text(value).FontSize(size).FontColor(Ink);
                    if (c == "test") text.FontColor(testColor);
                    else if (c == "status" && statusColor) text.FontColor(StatusColorOf(r, context));
                }
            }
        });
    }
}

/// <summary>The readings block: the readings behind each result, with each test's criteria, notes, formula, shown work and step images.</summary>
internal sealed class ReadingsBlock : IBlockRenderer
{
    /// <inheritdoc />
    public string Type => "readings";

    /// <inheritdoc />
    public bool IsEmpty(ReportBlock block, ReportContext context) => Entries(block, context).Count == 0;

    internal static List<TestResult> Entries(ReportBlock block, ReportContext context)
    {
        IEnumerable<TestResult> results = context.Session.Results
            .Where(r => r.Inputs.Count > 0 || !string.IsNullOrWhiteSpace(r.Notes));
        if (TableBlocks.SectionNames(block, "sections") is { } sections)
        {
            results = results.Where(r => sections.Any(s => string.Equals(s, r.Section, StringComparison.OrdinalIgnoreCase)));
        }

        if (block.Flag("skipNotPerformed"))
            results = results.Where(r => r.Status != TestStatus.NotPerformed);
        return results.ToList();
    }

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var results = Entries(block, context);
        var group = block.Flag("groupBySection");
        var showTargets = block.Flag("showTargets", true);
        var showCriteria = block.Flag("showCriteria", true);
        var showNotes = block.Flag("showNotes", true);
        var showFormula = block.Flag("showFormula");
        var showWork = block.Flag("showWork");
        var showSteps = block.Flag("showStepImages");
        var showPages = block.Flag("showPages", true);
        var showPrevious = block.Flag("showPrevious") && context.Previous is not null;
        var width = PageContentWidth(context);

        var bands = group
            ? results.GroupBy(r => r.Section ?? "Other").Select(g => (Band: (string?)g.Key, Rows: g.ToList())).ToList()
            : new List<(string? Band, List<TestResult> Rows)> { (null, results) };

        ReportStyle.Section(container, block.Str("title") ?? "Readings", body => body.Column(col =>
        {
            col.Spacing(10);
            foreach (var (band, bandResults) in bands)
            {
                if (band is not null)
                    col.Item().PaddingTop(2).Text(band).FontSize(9).SemiBold();
                foreach (var r in bandResults)
                {
                    var pages = showPages ? context.PagesFor(block.Id, r.TestId) : Array.Empty<ReportPageTable>();
                    (showFormula || showWork || showSteps || pages.Count > 0 ? col.Item() : col.Item().ShowEntire())
                        .Column(test => ComposeTest(test, r, context, showTargets, showCriteria, showNotes, showFormula, showWork, showSteps, pages, width, showPrevious));
                }
            }
        }));
    }

    /// <summary>The width of the page body in points: the paper minus both margins.</summary>
    private static double PageContentWidth(ReportContext context)
    {
        var settings = context.Layout.Page;
        return ReportStyle.PaperSize(settings).Width - 2 * ReportStyle.ClampedMargin(settings);
    }

    private static void ComposeTest(ColumnDescriptor test, TestResult r, ReportContext context,
        bool showTargets, bool showCriteria, bool showNotes, bool showFormula, bool showWork, bool showSteps,
        IReadOnlyList<ReportPageTable> pages, double contentWidthPt, bool showPrevious = false)
    {
        var definition = context.Protocol?.Find(r.TestId);
        test.Spacing(3);
        test.Item().Text(t =>
        {
            t.Span(r.TestName).SemiBold();
            t.Span($"   {r.Status}").FontColor(StatusColor(r.Status)).SemiBold();
            if (ReportInsights.IsNearLimit(r, context)) t.Span($"   {ReportInsights.NearLimitText}").FontColor(ReportInsights.NearLimitColor).SemiBold();
        });
        if (showCriteria && definition?.Criteria is { Length: > 0 } criteria)
            test.Item().Text(criteria).FontSize(8).FontColor(Muted);

        var rows = TableBlocks.ReadingRows(r, definition, context.Suite);
        // RPT.02: the same readings of the previous test session, row by row, when the block asks for them.
        var before = showPrevious && ReportInsights.PreviousResult(r, context) is { } then
            ? TableBlocks.ReadingRows(then, definition, context.Suite).Select(x => x.Value).ToList()
            : null;
        if (rows.Count > 0)
            test.Item().Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(3);
                    if (showTargets) cols.RelativeColumn(1);
                    cols.RelativeColumn(1);
                    if (before is not null) cols.RelativeColumn(1);
                });
                t.Header(h =>
                {
                    h.Cell().Element(HeaderCell).Text("Reading").FontSize(7.5f).SemiBold();
                    if (showTargets) h.Cell().Element(HeaderCell).Text("Target").FontSize(7.5f).SemiBold();
                    h.Cell().Element(HeaderCell).Text("Entered").FontSize(7.5f).SemiBold();
                    if (before is not null)
                        h.Cell().Element(HeaderCell).Text(context.Previous!.TestDate.Year.ToString(CultureInfo.InvariantCulture)).FontSize(7.5f).SemiBold();
                });
                var j = 0;
                foreach (var (label, target, value) in rows)
                {
                    var shade = ++j % 2 == 0;
                    var last = j == rows.Count;
                    Cell(t, shade, context, last).Text(label).FontSize(8);
                    if (showTargets) Cell(t, shade, context, last).Text(target).FontSize(8);
                    Cell(t, shade, context, last).Text(value).FontSize(8);
                    if (before is not null) Cell(t, shade, context, last).Text(j - 1 < before.Count ? before[j - 1] : "—").FontSize(8).FontColor(Muted);
                }
            });

        foreach (var page in pages)
            test.Item().Element(c => PageTablesDrawing.Compose(c, page, context, contentWidthPt));

        if (showNotes && !string.IsNullOrWhiteSpace(r.Notes))
            test.Item().Text($"Notes: {r.Notes}").FontSize(8);

        // TST.02: the test's photos, three to a row, under its notes.
        if (showNotes)
        {
            var photos = new List<byte[]>();
            for (var p = 0; context.Bitmaps.TryGetValue(ReportContextBuilder.TestPhotoKey(r.TestId, p), out var photo); p++) photos.Add(photo);
            for (var p = 0; p < photos.Count; p += 3)
            {
                var rowPhotos = photos.Skip(p).Take(3).ToList();
                test.Item().ShowEntire().Row(row =>
                {
                    row.Spacing(6);
                    foreach (var photo in rowPhotos) row.RelativeItem().MaxHeight(140).Image(photo).FitArea();
                    for (var pad = rowPhotos.Count; pad < 3; pad++) row.RelativeItem();
                });
            }
        }

        // Typeset formulas, shown work and step images need the resolved suite; an unlinked legacy session has none.
        if (context.Suite is null) return;
        if (showFormula && context.Bitmaps.TryGetValue($"formula:{r.TestId}", out var formula))
            test.Item().Element(c => TableBlocks.LimitedImage(c, formula, 60, context));
        if (showWork && context.Bitmaps.TryGetValue($"work:{r.TestId}", out var work))
            test.Item().Element(c => TableBlocks.LimitedImage(c, work, 60, context));
        if (showSteps && context.Suite.Find(r.TestId)?.Test.Walkthrough?.Steps is { } steps)
            foreach (var step in steps)
            {
                if (step is null || string.IsNullOrWhiteSpace(step.Image)) continue;
                var path = step.Image;
                if (context.Bitmaps.TryGetValue($"step:{path}", out var picture))
                    test.Item().Element(c => TableBlocks.LimitedImage(c, picture, 50, context));
                else
                    test.Item().Text($"Picture missing: {path}").FontSize(8).FontColor(FailColor);
            }
    }
}

/// <summary>Draws the input pages of a test inside the readings block (spec E§7.1): tables as column groups, page cells as a list.</summary>
internal static class PageTablesDrawing
{
    private const double LabelWidthPt = 80;
    private const double NumberLabelWidthPt = 30;
    private const double CharWidthPt = 4.6;
    private const double CellPaddingPt = 10;

    public static void Compose(IContainer container, ReportPageTable page, ReportContext context, double widthPt)
    {
        container.Column(col =>
        {
            col.Spacing(4);
            col.Item().Text(page.PageName).FontSize(8.5f).SemiBold();
            foreach (var grid in page.Tables)
                col.Item().Element(c => ComposeGrid(c, grid, context, widthPt));
            if (page.Cells.Count > 0)
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cols => { cols.RelativeColumn(3); cols.RelativeColumn(2); });
                    var j = 0;
                    foreach (var cell in page.Cells)
                    {
                        var shade = ++j % 2 == 0;
                        var last = j == page.Cells.Count;
                        Cell(t, shade, context, last).Text(cell.Label).FontSize(8);
                        Cell(t, shade, context, last).Text(cell.Value).FontSize(8);
                    }
                });
        });
    }

    private static PageColumnKind KindOf(ReportPageGrid grid, int index)
    {
        switch (grid.Columns[index].Kind)
        {
            case "calculated":
                // A yes/no column is a calculated column whose printed cells are the words Yes / No.
                var texts = grid.Rows.Select(r => r.Cells[index]).Where(t => t.Length > 0).ToList();
                return texts.Count > 0 && texts.All(t => t is "Yes" or "No") ? PageColumnKind.YesNo : PageColumnKind.Calculated;
            case "choice": return PageColumnKind.Choice;
            case "text": return PageColumnKind.Text;
            default: return PageColumnKind.Reading;
        }
    }

    private static void ComposeGrid(IContainer container, ReportPageGrid grid, ReportContext context, double widthPt)
    {
        var numberLabels = grid.Rows.All(r => r.Label.Length == 0 || r.Label.All(char.IsDigit));
        var labelWidth = numberLabels ? NumberLabelWidthPt : LabelWidthPt;
        var specs = Enumerable.Range(0, grid.Columns.Count).Select(i =>
        {
            var kind = KindOf(grid, i);
            var natural = kind == PageColumnKind.Choice && grid.Rows.Count > 0
                ? grid.Rows.Max(r => r.Cells[i].Length) * CharWidthPt + CellPaddingPt
                : 0;
            return new PageColumnSpec(kind, natural);
        }).ToList();
        var groups = PageTableLayout.Plan(widthPt, labelWidth, specs);

        container.Column(col =>
        {
            col.Spacing(6);
            col.Item().Text(grid.Title).FontSize(8).FontColor(Muted);
            foreach (var group in groups)
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn((float)labelWidth);
                        foreach (var w in group.WidthsPt) cols.ConstantColumn((float)w);
                    });
                    t.Header(h =>
                    {
                        h.Cell().Element(HeaderCell).Text(grid.RowHeader).FontSize(7.5f).SemiBold();
                        foreach (var i in group.ColumnIndexes)
                            h.Cell().Element(HeaderCell).Text(grid.Columns[i].Header).FontSize(7.5f).SemiBold();
                    });
                    var j = 0;
                    foreach (var row in grid.Rows)
                    {
                        var shade = ++j % 2 == 0;
                        var last = j == grid.Rows.Count;
                        Cell(t, shade, context, last).Text(row.Label).FontSize(8);
                        foreach (var i in group.ColumnIndexes)
                            Cell(t, shade, context, last).Text(row.Cells[i]).FontSize(8);
                    }
                });
        });
    }
}
