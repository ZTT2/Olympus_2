using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// Gives the typeset formula the Symbol field of each input and suite constant of a resolved suite test. It matches the symbols the
/// test designer's preview uses (the designer keeps its own private copy).
/// </summary>
internal sealed class SuiteTestSymbols : IFormulaSymbols
{
    private readonly IReadOnlyList<SuiteInput> _inputs;
    private readonly IReadOnlyList<SuiteConstant> _constants;

    public SuiteTestSymbols(IReadOnlyList<SuiteInput> inputs, IReadOnlyList<SuiteConstant> constants)
    {
        _inputs = inputs;
        _constants = constants;
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <inheritdoc />
    public string? SymbolFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => Blank(_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol),
        VariableKind.Const => Blank(_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol),
        _ => null
    };

    /// <inheritdoc />
    public string? ValueTextFor(ReferencePath path) => path.Kind switch
    {
        VariableKind.Input => _inputs.FirstOrDefault(i => i.Id == path.Id)?.Nominal?.ToString("R", CultureInfo.InvariantCulture),
        VariableKind.Const => _constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture),
        _ => null
    };
}
