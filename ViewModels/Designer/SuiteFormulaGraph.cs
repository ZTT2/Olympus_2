using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>What a node of the formula graph stands for: a value the physicist types, a value Olympus calculates on a page, or a test.</summary>
public enum GraphNodeKind
{
    /// <summary>A reading column or page cell (typed by the physicist).</summary>
    Reading,

    /// <summary>A calculated column or page cell.</summary>
    Calculated,

    /// <summary>A suite test.</summary>
    Test
}

/// <summary>One node of the formula graph.</summary>
/// <param name="Id">The test id, or the page item's path (<c>page.table.col</c>, <c>page.cell</c>).</param>
/// <param name="Label">What the node shows.</param>
/// <param name="Kind">What it stands for.</param>
/// <param name="Lane">Its column, left to right: 0 typed values, 1 calculated values, 2 tests, 3 tests that read other tests.</param>
public sealed record GraphNode(string Id, string Label, GraphNodeKind Kind, int Lane);

/// <summary>The formula dependency graph of a suite (redesign C1, stage 3): which page values and tests each test reads.</summary>
public sealed class SuiteFormulaGraph
{
    private SuiteFormulaGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<(string From, string To)> edges)
    {
        Nodes = nodes;
        Edges = edges;
    }

    /// <summary>The nodes, lane by lane.</summary>
    public IReadOnlyList<GraphNode> Nodes { get; }

    /// <summary>The edges: <c>From</c> is read by <c>To</c>.</summary>
    public IReadOnlyList<(string From, string To)> Edges { get; }

    /// <summary>The nodes <paramref name="id"/> reads directly.</summary>
    public IEnumerable<GraphNode> ReadsFrom(string id) => Edges.Where(e => e.To == id).Select(e => Node(e.From)).OfType<GraphNode>();

    /// <summary>The nodes that read <paramref name="id"/> directly.</summary>
    public IEnumerable<GraphNode> UsedBy(string id) => Edges.Where(e => e.From == id).Select(e => Node(e.To)).OfType<GraphNode>();

    /// <summary>The tests that read <paramref name="id"/>, directly or through other tests and page values (TST-05: whose samples an edit changes).</summary>
    public IReadOnlySet<string> TestsReading(string id) => TestsReached(id, UsedBy);

    /// <summary>The tests <paramref name="id"/> reads, directly or through other tests and page values (TST-05: what a partial pass needs).</summary>
    public IReadOnlySet<string> TestsReadBy(string id) => TestsReached(id, ReadsFrom);

    private static HashSet<string> TestsReached(string start, Func<string, IEnumerable<GraphNode>> next)
    {
        var tests = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal) { start };
        var queue = new Queue<string>([start]);
        while (queue.TryDequeue(out var id))
            foreach (var node in next(id))
            {
                if (!seen.Add(node.Id)) continue;   // a cycle ends here
                if (node.Kind == GraphNodeKind.Test) tests.Add(node.Id);
                queue.Enqueue(node.Id);
            }
        return tests;
    }

    /// <summary>The node with this id, or null.</summary>
    public GraphNode? Node(string id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>Builds the graph from the tests' formulas, limits and conditions and the calculated items of the pages they read.</summary>
    public static SuiteFormulaGraph Build(SuiteDefinition definition)
    {
        var data = new Dictionary<string, GraphNode>(StringComparer.Ordinal);
        var edges = new HashSet<(string, string)>();
        var testIds = definition.Tests.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var readsTests = new HashSet<string>(StringComparer.Ordinal);

        // The node of one page column or page cell. It is stored before its own formula is followed, so a cycle of calculated
        // items (a column that reads itself, two cells that read each other) ends instead of recursing for ever.
        GraphNode? ItemNode(SuitePage page, PageTable? table, string item)
        {
            var id = page.Id + "." + (table is null ? item : table.Id + "." + item);
            if (data.TryGetValue(id, out var known)) return known;
            string label;
            string? formula;
            bool calculated;
            if (table is null)
            {
                var cell = page.Cells.FirstOrDefault(c => c.Id == item);
                if (cell is null) return null;
                label = $"{page.Name}: {cell.Label ?? cell.Id}";
                calculated = cell.Kind == PageColumn.Calculated;
                formula = cell.Formula;
            }
            else
            {
                var column = table.Columns.FirstOrDefault(c => c.Id == item);
                if (column is null) return null;
                label = $"{page.Name}: {table.Label ?? table.Id} › {column.Label ?? column.Id}";
                calculated = column.Kind == PageColumn.Calculated;
                formula = column.Formula;
            }
            var node = new GraphNode(id, label, calculated ? GraphNodeKind.Calculated : GraphNodeKind.Reading, calculated ? 1 : 0);
            data[id] = node;
            if (calculated) Link(formula, id, page, table);
            return node;
        }

        // The nodes a data reference reads: one column or cell, or every statistic column of a row (a row reference).
        IEnumerable<GraphNode> DataNodes(DataReference r)
        {
            if (r.IsRows) yield break;
            var page = definition.Pages.FirstOrDefault(p => p.Id == r.Page);
            if (page is null) yield break;
            var table = r.Table is null ? null : page.Tables.FirstOrDefault(t => t.Id == r.Table);
            if (r.Table is not null && table is null) yield break;
            if (r.IsRow)
            {
                foreach (var column in table!.StatColumns ?? new List<string>())
                    if (ItemNode(page, table, column) is { } stat) yield return stat;
                yield break;
            }
            if (ItemNode(page, table, r.Item) is { } node) yield return node;
        }

        void Link(string? formula, string to, SuitePage? page, PageTable? table)
        {
            if (string.IsNullOrWhiteSpace(formula) || FormulaParser.Parse(formula, rowVariables: table is not null).Root is not { } root) return;
            foreach (var r in FormulaWalker.DataReferences(root))
                foreach (var node in DataNodes(r).ToList())
                    if (node.Id != to) edges.Add((node.Id, to));
            if (page is not null && table is not null)
                foreach (var v in FormulaWalker.RowReferences(root))
                    if (v.Property is { } item && ItemNode(page, table, item) is { } node && node.Id != to) edges.Add((node.Id, to));
            if (page is null)
                foreach (var test in FormulaWalker.TestIds(root))
                    if (testIds.Contains(test) && test != to)
                    {
                        edges.Add((test, to));
                        readsTests.Add(to);
                    }
        }

        foreach (var test in definition.Tests)
        {
            foreach (var text in new[] { test.Formula, test.Limits?.Min, test.Limits?.Max, test.Limits?.Pass, test.Applies })
                Link(text, test.Id, null, null);
            // The test's own inputs are typed values too: a node each, read by the test.
            foreach (var input in test.Inputs.Where(i => !string.IsNullOrWhiteSpace(i.Id)))
            {
                var id = test.Id + ":" + input.Id;
                data[id] = new GraphNode(id, $"{(string.IsNullOrWhiteSpace(test.Name) ? test.Id : test.Name)}: {(string.IsNullOrWhiteSpace(input.Label) ? input.Id : input.Label)}", GraphNodeKind.Reading, 0);
                edges.Add((id, test.Id));
            }
        }

        var nodes = data.Values.OrderBy(n => n.Lane).ThenBy(n => n.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        nodes.AddRange(definition.Tests.Select(t => new GraphNode(t.Id, string.IsNullOrWhiteSpace(t.Name) ? t.Id : t.Name, GraphNodeKind.Test, readsTests.Contains(t.Id) ? 3 : 2)));
        return new SuiteFormulaGraph(nodes, edges.ToList());
    }
}
