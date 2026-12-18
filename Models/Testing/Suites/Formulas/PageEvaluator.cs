using System;
using System.Collections.Generic;
using System.Linq;
namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// Calculates the page items read by tests and the yes/no and text items shown for the record; with <c>everyItem</c> (every
/// display of a page: the testing dialog, View Suite, the page editor's preview and the report) every calculated item, read or not.
/// </summary>
public static class PageEvaluator
{
    public static void Evaluate(PageSlots page, IReadOnlyList<SuiteTest> tests, IReadOnlyList<SuiteConstant>? constants = null,
        IReadOnlyDictionary<string, UnitAttributeValue>? unit = null, FormulaRuleSet rules = FormulaRuleSets.Newest, bool everyItem = false) =>
        Evaluate(new Dictionary<string,PageSlots>(StringComparer.Ordinal) { [page.Definition.Id] = page },tests,constants,unit,rules,everyItem);

    /// <summary>
    /// Calculates the page items; <paramref name="rules"/> are the test session's formula rules (WP-69). <paramref name="everyItem"/>
    /// calculates every calculated cell and column for display, also those no test reads (a reference value such as the ESE page's
    /// AD column); without it an unread item stays blank.
    /// </summary>
    public static void Evaluate(IReadOnlyDictionary<string,PageSlots> pages, IReadOnlyList<SuiteTest> tests,
        IReadOnlyList<SuiteConstant>? constants = null, IReadOnlyDictionary<string, UnitAttributeValue>? unit = null,
        FormulaRuleSet rules = FormulaRuleSets.Newest, bool everyItem = false)
    {
        var definitions = pages.Values.Select(p => p.Definition).ToList();
        var graph = SuiteDependencyGraph.Build(tests,definitions).PageGraph!;
        var nodes = new Dictionary<string,(PageSlots Page,TableSlots? Table,string Id,string? Formula)>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in pages.Values)
        {
            foreach (var table in page.Tables.Values)
                foreach (var column in table.Definition.Columns.Where(c => c.Kind == PageColumn.Calculated))
                {
                    var id = page.Definition.Id+"."+table.Definition.Id+"."+column.Id;
                    nodes[id] = (page,table,column.Id,column.Formula);
                    for (var row=1;row<=table.RowCount;row++) { table.Cell(column.Id,row).Value = null; table.Cell(column.Id,row).Error = null; }
                    if (everyItem || IsYesNo(column.Formula) || IsText(column.Formula)) required.Add(id);
                }
            foreach (var cell in page.Definition.Cells.Where(c => c.Kind == PageColumn.Calculated))
            {
                var id = page.Definition.Id+"."+cell.Id; nodes[id] = (page,null,cell.Id,cell.Formula);
                page.Cells[cell.Id].Value = null; page.Cells[cell.Id].Error = null;
                if (everyItem || IsYesNo(cell.Formula) || IsText(cell.Formula)) required.Add(id);
            }
        }
        void Read(Expr root)
        {
            foreach (var reference in FormulaWalker.DataReferences(root).Where(r => !r.RowReference)) if (nodes.ContainsKey(reference.NodeId)) required.Add(reference.NodeId);
        }
        foreach (var test in tests)
            foreach (var text in new[] { test.Formula,test.Limits?.Min,test.Limits?.Max,test.Limits?.Pass,test.Applies }.Concat(test.AuthorityLimitFormulas))
                if (FormulaParser.Parse(text).Root is { } root) Read(root);
        var pending = new Queue<string>(required);
        while (pending.Count > 0)
        {
            var id = pending.Dequeue();
            var node = nodes[id]; var root = FormulaParser.Parse(node.Formula,false,node.Table is not null).Root;
            if (root is null) continue;
            var deps = FormulaWalker.DataReferences(root).Where(r => !r.RowReference).Select(r => r.NodeId).ToList();
            if (node.Table is not null) deps.AddRange(FormulaWalker.InputIds(root).Select(c => node.Page.Definition.Id+"."+node.Table.Definition.Id+"."+c));
            foreach (var dep in deps) if (nodes.ContainsKey(dep) && required.Add(dep)) pending.Enqueue(dep);
        }
        var scope = new FormulaScope { Rules = rules };
        foreach (var p in pages) scope.Pages[p.Key] = p.Value;
        scope.AddConstants(constants, lastWins: rules == FormulaRuleSet.Original);   // A07-09: the original rules let the last one win here
        scope.AddUnitValues(unit);
        foreach (var id in graph.Order.Where(required.Contains))
        {
            var node = nodes[id]; var parsed = FormulaParser.Parse(node.Formula,false,node.Table is not null);
            void Cell(CellSlot slot, RowSlot? row)
            {
                scope.Row = row;
                var evaluation = parsed.Root is { } root ? FormulaEvaluator.Evaluate(root,scope) : new EvalResult(null,parsed.Errors.FirstOrDefault());
                slot.Value = evaluation.Value; slot.Error = evaluation.Error;
            }
            if (node.Table is { } table)
                foreach (var row in table.UsedRows.Where(r => table.Has(node.Id,r))) Cell(table.Cell(node.Id,row),new RowSlot(node.Page,table,row));
            else Cell(node.Page.Cells[node.Id],null);
        }
        foreach (var id in graph.Unordered.Where(required.Contains))
        {
            var node = nodes[id]; var error = new FormulaError("F209","Circular reference: "+id,0,0);
            if (node.Table is { } table) foreach (var row in table.UsedRows) table.Cell(node.Id,row).Error = error;
            else node.Page.Cells[node.Id].Error = error;
        }
    }
    internal static bool IsYesNo(string? formula)
    {
        var root = FormulaParser.Parse(formula).Root;
        while (root is GroupExpr g) root = g.Inner;
        return root is BinaryExpr { Op: "=" or "!=" };
    }

    /// <summary>
    /// True for a text formula: a <c>cases(…)</c> whose every value is a text literal, such as
    /// <c>cases("Pass" "if" {err} &lt;= 5, "Fail" "otherwise")</c>. Shown and printed like a yes/no item; no formula can read it.
    /// </summary>
    internal static bool IsText(string? formula) => IsTextCases(FormulaParser.Parse(formula).Root);

    internal static bool IsTextCases(Expr? root)
    {
        while (root is GroupExpr g) root = g.Inner;
        return root is CasesExpr cases && cases.Branches.All(b => Literal(b.Value));

        static bool Literal(Expr value)
        {
            while (value is GroupExpr g) value = g.Inner;
            return value is StringExpr;
        }
    }
}
