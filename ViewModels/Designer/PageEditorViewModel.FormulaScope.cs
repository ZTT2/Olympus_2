using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.ViewModels;

// The one place that builds what a page column or page cell formula is checked against (A22-10).
public partial class PageEditorViewModel
{
    // What every formula context of this editor is built from: the base suite as the suite validator resolves it, for the suite's modality.
    private sealed record FormulaScope(string Signature, IReadOnlyDictionary<string, PageContext> Pages, IReadOnlyList<string> ConstantIds,
        IReadOnlyDictionary<string, bool> Tests, IReadOnlyDictionary<string, UnitAttributeInfo> UnitAttributes)
    {
        public Dictionary<string, ValidationContext> Contexts { get; } = new(StringComparer.Ordinal);
    }

    private FormulaScope? _formulaScope;

    /// <summary>
    /// What a page column (<paramref name="tableId"/> given) or page cell formula is checked against: the pages, constants, tests and unit
    /// attribute keys of <see cref="PageEditorContext.Modality"/>, resolved as <see cref="SuiteValidator"/> resolves the base suite. Cached per
    /// editor behind the structural signature (<see cref="Signature"/>): an edit that changes no id, label, kind, row shape, choice list,
    /// stat column or calculated formula (a unit, the page name) keeps the same instance, so the formula editors do not check again (WP-22a); a change
    /// made here or elsewhere (a constant, test or page added, renamed or removed) is noticed on the next read.
    /// </summary>
    internal ValidationContext FormulaContextFor(FormulaPart part, string? tableId = null)
    {
        var definition = WorkingDefinition();
        var signature = Signature(definition);
        if (_formulaScope?.Signature != signature) _formulaScope = BuildScope(definition, signature);
        var key = part + ":" + tableId;
        if (_formulaScope.Contexts.TryGetValue(key, out var cached)) return cached;
        PageTableContext? table = null;
        if (tableId is not null) _formulaScope.Pages[Page.Id].Tables.TryGetValue(tableId, out table);
        var context = new ValidationContext(part, Page.Test ?? string.Empty, Array.Empty<string>(), _formulaScope.ConstantIds, _formulaScope.Tests)
        {
            Pages = _formulaScope.Pages, Table = table, UnitAttributes = _formulaScope.UnitAttributes
        };
        _formulaScope.Contexts[key] = context;
        return context;
    }

    /// <summary>What the formula editor checks a calculated page cell against.</summary>
    internal ValidationContext CellFormulaContext() => FormulaContextFor(FormulaPart.PageCell);

    // Tells every formula field to read its context and error text again; the signature decides whether the cached contexts still hold.
    private void RefreshFormulaContexts()
    {
        foreach (var table in Tables) foreach (var column in table.Columns) column.RefreshFormulaContext();
        foreach (var cell in Cells) cell.RefreshFormulaContext();
    }

    private FormulaScope BuildScope(SuiteDefinition definition, string signature)
    {
        // The base suite as the validator resolves it with no layer: the definition's own pages, tests and constants. Read only, so no copy
        // (resolving would clone every test and page, which a label keystroke would then pay for).
        var pages = definition.Pages.ToList();
        if (pages.All(p => p.Id != Page.Id)) pages.Add(Page);
        var tests = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in definition.Tests) tests.TryAdd(t.Id, t.IsChecklist);
        return new FormulaScope(signature, PageContext.From(pages), definition.Constants.Select(c => c.Id).ToList(), tests,
            UnitAttributeReader.KeysFor(_context?.Modality));
    }

    // What the scope depends on (ids, labels, kinds, row shapes, choice lists, stat columns and the formulas that decide a yes or no item); a
    // change made outside this editor changes it too. Labels are in because the F2xx messages name items by them; units are left out.
    internal static string Signature(SuiteDefinition definition)
    {
        var s = new StringBuilder();
        foreach (var c in definition.Constants) s.Append("c:").Append(c.Id).Append('\n');
        foreach (var t in definition.Tests) s.Append("t:").Append(t.Id).Append(t.IsChecklist ? "!" : string.Empty).Append('\n');
        foreach (var page in definition.Pages)
        {
            s.Append("p:").Append(page.Id).Append('/').Append(page.Test).Append('\n');
            foreach (var table in page.Tables)
            {
                s.Append(" t:").Append(table.Id).Append('/').Append(table.Label).Append('/').Append(table.Rows.Mode).Append('/').Append(table.Rows.Labels?.Count).Append('/').Append(table.Rows.MaxRows)
                    .Append('/').Append(table.StatColumns is { } stats ? string.Join(",", stats) : "-").Append('\n');
                foreach (var column in table.Columns)
                {
                    s.Append("  ").Append(column.Id).Append('/').Append(column.Label).Append('/').Append(column.Kind);
                    if (column.Items is { } items) s.Append('/').Append(string.Join("|", items));
                    if (column.Kind == PageColumn.Calculated) s.Append('=').Append(column.Formula);
                    s.Append('\n');
                }
            }
            foreach (var cell in page.Cells)
            {
                s.Append(" c:").Append(cell.Id).Append('/').Append(cell.Label).Append('/').Append(cell.Kind);
                if (cell.Kind == PageColumn.Calculated) s.Append('=').Append(cell.Formula);
                s.Append('\n');
            }
        }
        return s.ToString();
    }
}
