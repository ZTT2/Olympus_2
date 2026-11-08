using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>What a formula is expected to give: a number (test formula, limits) or true/false (conditions).</summary>
public enum FormulaKind { Number, Condition }

/// <summary>
/// One input a formula may refer to. <c>Readings</c> is <c>"1"</c>, a fixed count such as <c>"3"</c>,
/// or <c>"n"</c> for as many as are entered; <c>Symbol</c> is the optional Typst symbol.
/// </summary>
public sealed record InputSchema(string Id, string Readings, bool HasTarget, string? Symbol = null);

/// <summary>
/// The names a formula may use, for <see cref="FormulaValidator"/>: the test's inputs, the ids of the
/// tests earlier in the suite, the unit attribute names and the constant ids (<c>pi</c> and <c>e</c>
/// are always allowed in addition).
/// </summary>
public sealed record FormulaSchema(IReadOnlyList<InputSchema> Inputs, IReadOnlyList<string> EarlierTestIds,
                                   IReadOnlyList<string> UnitAttributes, IReadOnlyList<string> Constants)
{
    /// <summary>A schema that knows no names at all.</summary>
    public static FormulaSchema Empty { get; } = new(
        Array.Empty<InputSchema>(), Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
}
