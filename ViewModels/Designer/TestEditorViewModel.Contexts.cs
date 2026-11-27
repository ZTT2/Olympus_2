using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

// The formula contexts and symbols of the test form, cached behind a structural key (WP-22a, A23-06). Every edit still raises every
// property, but a formula editor handed the same context instance does not check its formula again.
public sealed partial class TestEditorViewModel
{
    private readonly Dictionary<FormulaPart, ValidationContext> _contexts = new();
    private string? _contextKey;
    private IFormulaSymbols? _symbols;
    private string? _symbolsKey;
    private (string? Text, ValidationContext? Context, string Problem) _conditionProblem;
    private (string? Text, ValidationContext? Context, string Problem) _appliesProblem;

    /// <summary>
    /// What a formula of <paramref name="part"/> is checked against. Built once per part while nothing it is made from changes: this test's id,
    /// kind, inputs (ids and readings rules) and for-each kind, the suite's modality, and the draft's constant, test and page structure
    /// (<see cref="PageEditorViewModel.Signature"/>). A change made elsewhere (a constant added in the suite header) is noticed on the next read.
    /// </summary>
    private ValidationContext ContextFor(FormulaPart part)
    {
        var key = ContextKey();
        if (!string.Equals(key, _contextKey, StringComparison.Ordinal))
        {
            _contextKey = key;
            _contexts.Clear();
        }
        if (_contexts.TryGetValue(part, out var cached)) return cached;
        var context = BuildContext(part);
        _contexts[part] = context;
        return context;
    }

    private string ContextKey()
    {
        var s = new StringBuilder();
        s.Append(Test.Id).Append('/').Append(Test.IsChecklist ? "!" : string.Empty).Append('/').Append(Test.ForEach).Append('/').Append(_context?.Modality).Append('\n');
        foreach (var input in Test.Inputs) s.Append("i:").Append(input.Id).Append('/').Append(input.ReadingRule).Append('\n');
        if (_context?.Definition is { } definition) s.Append(PageEditorViewModel.Signature(definition));
        return s.ToString();
    }

    private IFormulaSymbols CachedSymbols()
    {
        var s = new StringBuilder();
        foreach (var input in Test.Inputs)
            s.Append("i:").Append(input.Id).Append('/').Append(input.Symbol).Append('/').Append(input.Nominal?.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        if (_context?.Definition is { } definition)
        {
            foreach (var constant in definition.Constants)
                s.Append("c:").Append(constant.Id).Append('/').Append(constant.Symbol).Append('/').Append(constant.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            foreach (var page in definition.Pages)
            {
                s.Append("p:").Append(page.Id).Append('\n');
                foreach (var table in page.Tables)
                    foreach (var column in table.Columns) s.Append(' ').Append(table.Id).Append('.').Append(column.Id).Append('/').Append(column.Symbol).Append('\n');
                foreach (var cell in page.Cells) s.Append(' ').Append(cell.Id).Append('/').Append(cell.Symbol).Append('\n');
            }
        }
        var key = s.ToString();
        if (_symbols is not null && string.Equals(key, _symbolsKey, StringComparison.Ordinal)) return _symbols;
        _symbolsKey = key;
        return _symbols = BuildSymbols();
    }

    // The first error of a yes or no formula as "F201 …", checked again only when its text or its context changed.
    private static string FirstProblem(string? text, ValidationContext context, ref (string? Text, ValidationContext? Context, string Problem) memo)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        if (memo.Context is not null && ReferenceEquals(memo.Context, context) && string.Equals(memo.Text, text, StringComparison.Ordinal)) return memo.Problem;
        var problem = FormulaValidator.Validate(text, context).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;
        memo = (text, context, problem);
        return problem;
    }
}
