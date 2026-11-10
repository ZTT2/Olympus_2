using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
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

    /// <summary>The status column of a result: its status, so a Recorded result prints "Recorded".</summary>
    internal static string StatusText(TestResult r) => r.Status;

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
            parts.Add(parsed is not null ? InCulture(text!) : string.IsNullOrWhiteSpace(text) ? "—" : text.Trim());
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
    private static readonly string[] KnownColumns = { "number", "test", "section", "result", "limits", "status", "previous", "change", "notes" };

    /// <inheritdoc />
    public string Type => "summaryTable";

    /// <inheritdoc />
    public bool IsEmpty(ReportBlock block, ReportContext context) => Rows(block, context).Count == 0;

    private static CultureInfo C => CultureInfo.CurrentCulture;

    private static List<TestResult> Rows(ReportBlock block, ReportContext context)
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
            default: cols.RelativeColumn(2f); break;
        }
    }

    /// <summary>The value the test was last measured at: the result's own, else the previous test session's result of the same test.</summary>
    private static double? PreviousOf(TestResult r, ReportContext context)
    {
        if (r.PreviousValue is { } own) return own;
        var results = context.Previous?.Results;
        if (results is null) return null;
        var ids = context.Suite?.IdsOf(r.TestId) ?? new[] { r.TestId };
        return results.Where(x => ids.Contains(x.TestId, StringComparer.OrdinalIgnoreCase) && x.ResultValue is not null)
            .Select(x => x.ResultValue).FirstOrDefault();
    }

    private static string Previous(TestResult r, ReportContext context) =>
        PreviousOf(r, context) is { } p ? TestFormat.Number(p, r.Decimals) : "—";

    private static string Change(TestResult r, ReportContext context)
    {
        if (PreviousOf(r, context) is not { } p || r.ResultValue is not { } v) return "—";
        var diff = Math.Round(v - p, Math.Clamp(r.Decimals, 0, 6));
        return (diff < 0 ? "-" : "+") + TestFormat.Number(Math.Abs(diff), r.Decimals);
    }

    private static string CellText(string column, TestResult r, int number, ReportContext context) => column switch
    {
        "number" => number.ToString(C),
        "test" => r.TestName,
        "section" => r.Section ?? "—",
        "result" => r.ResultValue is null ? "—" : $"{r.ResultDisplay} {r.ResultUnit}".Trim(),
        "limits" => TableBlocks.LimitText(r),
        "status" => TableBlocks.StatusText(r),
        "previous" => Previous(r, context),
        "change" => Change(r, context),
        _ => string.IsNullOrWhiteSpace(r.Notes) ? "—" : r.Notes
    };

    /// <inheritdoc />
    public void Compose(IContainer container, ReportBlock block, ReportContext context)
    {
        var columns = block.Strings("columns").Select(c => c.Trim().ToLowerInvariant())
            .Where(c => KnownColumns.Contains(c)).Distinct().ToList();
        if (columns.Count == 0) columns = DefaultColumns.ToList();
        var rows = Rows(block, context);
        var group = block.Flag("groupBySection");

        // One band per section when grouped, otherwise one list without a band.
        var bands = group
            ? rows.GroupBy(r => r.Section ?? "Other").Select(g => (Band: (string?)g.Key, Rows: g.ToList())).ToList()
            : new List<(string? Band, List<TestResult> Rows)> { (null, rows) };

        ReportStyle.Section(container, block.Str("title") ?? "Summary of results", body => body.Table(t =>
        {
            t.ColumnsDefinition(cols => { foreach (var c in columns) Width(cols, c); });
            t.Header(h =>
            {
                foreach (var c in columns)
                    h.Cell().Element(HeaderCell).Text(Header(c)).SemiBold().FontSize(8);
            });

            var number = 0;
            foreach (var (band, bandRows) in bands)
            {
                if (band is not null)
                    t.Cell().ColumnSpan((uint)columns.Count).Element(HeaderCell).Text(band).SemiBold().FontSize(8);
                foreach (var r in bandRows)
                {
                    number++;
                    var shade = number % 2 == 0;
                    foreach (var c in columns)
                    {
                        var text = Cell(t, shade, context).Text(CellText(c, r, number, context));
                        if (c == "number") text.FontColor(Muted);
                        else if (c == "test") text.SemiBold();
                        else if (c == "status") text.SemiBold().FontColor(StatusColor(r.Status));
                    }
                }
            }
        }));
    }
}

/// <summary>The readings block: the readings behind each result, with each test's criteria, notes, formula, shown work and step images.</summary>
internal sealed class ReadingsBlock : IBlockRenderer
{
    /// <inheritdoc />
    public string Type => "readings";

    /// <inheritdoc />
    public bool IsEmpty(ReportBlock block, ReportContext context) => Entries(block, context).Count == 0;

    private static List<TestResult> Entries(ReportBlock block, ReportContext context)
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
                    (showFormula || showWork || showSteps ? col.Item() : col.Item().ShowEntire()).Column(test => ComposeTest(test, r, context, showTargets, showCriteria, showNotes, showFormula, showWork, showSteps));
            }
        }));
    }

    private static void ComposeTest(ColumnDescriptor test, TestResult r, ReportContext context,
        bool showTargets, bool showCriteria, bool showNotes, bool showFormula, bool showWork, bool showSteps)
    {
        var definition = context.Protocol?.Find(r.TestId);
        test.Spacing(3);
        test.Item().Text(t =>
        {
            t.Span(r.TestName).SemiBold();
            t.Span($"   {TableBlocks.StatusText(r)}").FontColor(StatusColor(r.Status)).SemiBold();
        });
        if (showCriteria && definition?.Criteria is { Length: > 0 } criteria)
            test.Item().Text(criteria).FontSize(8).FontColor(Muted);

        var rows = TableBlocks.ReadingRows(r, definition, context.Suite);
        if (rows.Count > 0)
            test.Item().Table(t =>
            {
                t.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn(3);
                    if (showTargets) cols.RelativeColumn(1);
                    cols.RelativeColumn(1);
                });
                t.Header(h =>
                {
                    h.Cell().Element(HeaderCell).Text("Reading").FontSize(7.5f).SemiBold();
                    if (showTargets) h.Cell().Element(HeaderCell).Text("Target").FontSize(7.5f).SemiBold();
                    h.Cell().Element(HeaderCell).Text("Entered").FontSize(7.5f).SemiBold();
                });
                var j = 0;
                foreach (var (label, target, value) in rows)
                {
                    var shade = ++j % 2 == 0;
                    Cell(t, shade, context).Text(label).FontSize(8);
                    if (showTargets) Cell(t, shade, context).Text(target).FontSize(8);
                    Cell(t, shade, context).Text(value).FontSize(8);
                }
            });

        if (showNotes && !string.IsNullOrWhiteSpace(r.Notes))
            test.Item().Text($"Notes: {r.Notes}").FontSize(8);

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
