using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.Services.Reporting;

/// <summary>
/// The session values a test report reads beyond its stored results: the input page values (stored entries plus every
/// calculated cell), the formula scope of the data chart, and the scope of a block's <c>when</c>. Pure: no database.
/// </summary>
public static class ReportPageData
{
    /// <summary>The block types that read the input page values.</summary>
    private static readonly HashSet<string> SlotReaders = new(StringComparer.Ordinal) { "pageData", "dataChart", "notes" };

    /// <summary>
    /// The context with <see cref="ReportContext.Slots"/> filled, once per render, when a block of the layout reads them and the
    /// session has a suite with input pages; otherwise the context unchanged. A failure is logged and leaves the slots out.
    /// </summary>
    public static ReportContext Prepare(ReportContext context, ReportLayout layout)
    {
        if (context.Slots is not null || context.Suite is not { Pages.Count: > 0 } suite) return context;
        if (!ReportContextBuilder.AllBlocks(layout).Any(b => SlotReaders.Contains(b.Type))) return context;
        try
        {
            return context with { Slots = SlotsOf(context.Session, suite) };
        }
        catch (Exception ex)
        {
            LogService.Warn("The input pages of the test session could not be read for the report; leaving them out.", ex);
            return context;
        }
    }

    /// <summary>
    /// The page slots of every input page of the suite from the session's stored entries, with every calculated cell and column
    /// worked out (the page evaluator only calculates what a test reads, so one probe test per calculated item is added).
    /// </summary>
    public static Dictionary<string, PageSlots> SlotsOf(TestSession session, ResolvedSuite suite)
    {
        var slots = new Dictionary<string, PageSlots>(StringComparer.Ordinal);
        foreach (var page in suite.Pages)
        {
            var entries = new PageEntries();
            foreach (var (key, value) in PageRevisions.Load(session.Results, page.Id).Keys)
            {
                if (string.IsNullOrEmpty(value) || !PageKeys.TryParse(key, out var k) || k.IsRevision) continue;
                if (k.Table is null) { if (k.Cell is not null) entries.Cell(k.Cell, value); }
                else if (k.Column is not null && k.Row is { } row) entries.TableCell(k.Table, k.Column, row, value);
            }
            slots[page.Id] = PageSlots.From(page, entries);
        }

        var withProbes = suite.TestList.ToList();
        foreach (var page in suite.Pages)
        {
            foreach (var cell in page.Cells.Where(c => c.Kind == PageColumn.Calculated))
                withProbes.Add(new SuiteTest { Id = "probe_" + withProbes.Count, Name = "Probe", Formula = "{data." + page.Id + "." + cell.Id + "}" });
            foreach (var table in page.Tables)
                foreach (var column in table.Columns.Where(c => c.Kind == PageColumn.Calculated))
                    withProbes.Add(new SuiteTest { Id = "probe_" + withProbes.Count, Name = "Probe", Formula = "{data." + page.Id + "." + table.Id + "." + column.Id + "}" });
        }
        PageEvaluator.Evaluate(slots, withProbes, suite.Constants, UnitAttributeReader.FromSnapshot(session.UnitAttributes, session.UnitType), session.Rules);
        return slots;
    }

    /// <summary>
    /// The printed text of a cell: calculated cells at their decimals (yes/no as Yes / No, an error as its code, or blank when an input is not entered yet), others as stored.
    /// <paramref name="forceDecimals"/> also rounds a numeric reading.
    /// </summary>
    public static string CellText(CellSlot slot, string kind, int? decimals, string? fallback, bool forceDecimals = false)
    {
        if (kind == PageColumn.Calculated)
        {
            // An input not entered yet (E314 to E319) prints blank, as the Excel does; any other error prints its code.
            if (slot.Error is { } error) return string.CompareOrdinal(error.Code, "E314") >= 0 && string.CompareOrdinal(error.Code, "E319") <= 0 ? string.Empty : error.Code;
            if (slot.Value is not { } v) return string.Empty;
            if (v.IsBoolean) return v.Boolean ? "Yes" : "No";
            return v.IsNumber ? TestFormat.Number(v.Number, decimals ?? 2) : v.IsText ? v.Text : string.Empty;
        }
        var text = string.IsNullOrEmpty(slot.Text) ? fallback ?? string.Empty : slot.Text;
        if (forceDecimals && decimals is { } d && kind == PageColumn.Reading && ReadingKeys.ParseNumber(text) is { } n)
            return TestFormat.Number(n, d);
        return text;
    }

    /// <summary>The unit attributes a report formula reads: the context's, else the snapshot stored with the session.</summary>
    public static IReadOnlyDictionary<string, UnitAttributeValue> UnitValues(ReportContext context) =>
        context.UnitAttributes.Count > 0
            ? context.UnitAttributes
            : UnitAttributeReader.FromSnapshot(context.Session.UnitAttributes, context.Session.UnitType);

    /// <summary>
    /// Whether each test of the session was performed, by test id (case ignored): in the session and not Not performed, which
    /// covers a false applies condition and the physicist's own mark. A for-each test counts as performed when any instance was.
    /// </summary>
    public static IReadOnlyDictionary<string, bool> Performed(TestSession session)
    {
        var performed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var result in session.Results)
        {
            if (string.IsNullOrEmpty(result.TestId)) continue;
            var done = result.Status != TestStatus.NotPerformed;
            foreach (var id in new[] { result.TestId, ForEachKinds.BaseId(result.TestId) })
                performed[id] = (performed.TryGetValue(id, out var before) && before) || done;
        }
        return performed;
    }

    /// <summary>
    /// The scope a data chart formula is evaluated in, as test evaluation builds it: the session's page slots
    /// (<c>{data.page.table.col}</c>, <c>{data.page.cell}</c>), the suite constants, the unit attributes and the other tests' results.
    /// </summary>
    public static FormulaScope ChartScope(ReportContext context)
    {
        var session = context.Session;
        var scope = new FormulaScope { Rules = session.Rules };
        if (context.Slots is { } slots)
            foreach (var (id, page) in slots) scope.Pages[id] = page;
        scope.AddConstants(context.Suite?.Constants, lastWins: session.Rules == FormulaRuleSet.Original);
        scope.AddUnitValues(UnitValues(context));
        foreach (var result in session.Results)
        {
            if (string.IsNullOrEmpty(result.TestId) || scope.Tests.ContainsKey(result.TestId)) continue;
            var state = result.Status == TestStatus.NotPerformed ? OutcomeState.NotPerformed
                : result.ResultValue is not null ? OutcomeState.Value : OutcomeState.Incomplete;
            scope.Tests[result.TestId] = new TestOutcome(result.TestName ?? result.TestId, state, result.ResultValue);
        }
        return scope;
    }

    /// <summary>
    /// The printed texts of one input page item, <c>page.cell</c> (one text) or <c>page.table.column</c> (one per used row, in row order),
    /// blank ones left out. Empty when the item or the page values are missing.
    /// </summary>
    public static IReadOnlyList<string> ItemTexts(ReportContext context, string? item)
    {
        var parts = (item ?? string.Empty).Split('.', StringSplitOptions.TrimEntries);
        if (context.Slots is not { } slots || parts.Length is not (2 or 3) || !slots.TryGetValue(parts[0], out var page)) return Array.Empty<string>();
        if (parts.Length == 2)
        {
            var cell = page.Definition.Cells.FirstOrDefault(c => c.Id == parts[1]);
            if (cell is null || !page.Cells.TryGetValue(cell.Id, out var slot)) return Array.Empty<string>();
            var text = CellText(slot, cell.Kind, cell.Decimals, null);
            return string.IsNullOrWhiteSpace(text) ? Array.Empty<string>() : new[] { text };
        }

        if (!page.Tables.TryGetValue(parts[1], out var table) || table.Definition.Columns.FirstOrDefault(c => c.Id == parts[2]) is not { } column)
            return Array.Empty<string>();
        return table.UsedRows.Select(row => CellText(table.Cell(column.Id, row), column.Kind, column.Decimals, null))
            .Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
    }

    /// <summary>The numbers a formula value stands for: one number, every value of a list, nothing for text or true/false.</summary>
    public static IReadOnlyList<double> Numbers(EvalResult result)
    {
        if (!result.Ok || result.Value is not { } v) return Array.Empty<double>();
        if (v.IsList) return v.List.Where(double.IsFinite).ToList();
        return v.IsNumber && double.IsFinite(v.Number) ? new[] { v.Number } : Array.Empty<double>();
    }

    /// <summary>A number as a chart label: up to four decimals, invariant.</summary>
    internal static string Label(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
