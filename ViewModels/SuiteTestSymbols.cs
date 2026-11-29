using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// Gives the typeset formula the Symbol field of each input and suite constant of a suite test, and with <c>pages</c> the Symbol
/// field of each page cell and column. The test designer, the View Suite dialog and the testing walkthrough all pass the suite's pages
/// (A20-08); without pages a page reference shows as written.
/// </summary>
internal sealed class SuiteTestSymbols : IFormulaSymbols
{
    private readonly IReadOnlyList<SuiteInput> _inputs;
    private readonly IReadOnlyList<SuiteConstant> _constants;
    private readonly IReadOnlyDictionary<string, PageContext> _pages;

    public SuiteTestSymbols(IReadOnlyList<SuiteInput> inputs, IReadOnlyList<SuiteConstant> constants, IReadOnlyList<SuitePage>? pages = null)
    {
        _inputs = inputs;
        _constants = constants;
        _pages = PageContext.From(pages ?? Array.Empty<SuitePage>());
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <inheritdoc />
    public string? SymbolFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => Blank(_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol),
        VariableKind.Const => Blank(_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol),
        VariableKind.Data => PageSymbol(path),
        _ => null
    };

    /// <summary>The Symbol field of the page cell (<c>page.cell</c>) or column (<c>page.table.column</c>), as written (not blank-checked).</summary>
    private string? PageSymbol(ReferencePath path)
    {
        var parts = path.Id.Split('.');
        if (parts.Length < 2 || !_pages.TryGetValue(parts[0], out var page)) return null;
        var item = parts.Length == 2 ? page.Cells.GetValueOrDefault(parts[1]) : page.Tables.GetValueOrDefault(parts[1])?.Columns.GetValueOrDefault(parts[2]);
        return item?.Symbol;
    }

    /// <inheritdoc />
    public string? ValueTextFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => _inputs.FirstOrDefault(i => i.Id == path.Id)?.Nominal?.ToString("R", CultureInfo.InvariantCulture),
        VariableKind.Const => _constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture),
        _ => null
    };
}
