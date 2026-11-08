using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>A value a formula can produce or consume.</summary>
public abstract record FormulaValue;

/// <summary>A number.</summary>
public sealed record NumberValue(double Value) : FormulaValue;

/// <summary>A true/false value (comparisons, unit attributes).</summary>
public sealed record BoolValue(bool Value) : FormulaValue;

/// <summary>A list of numbers, such as the readings of an input.</summary>
public sealed record ListValue(IReadOnlyList<double> Values) : FormulaValue;

/// <summary>A piece of text (unit attributes, string literals); only comparable with = and !=.</summary>
public sealed record TextValue(string Value) : FormulaValue;

/// <summary>The readings and optional target of one input of a test.</summary>
public sealed record InputValues(IReadOnlyList<double> Readings, double? Target);

/// <summary>The result of evaluating a formula: a value, or a problem message (never both).</summary>
public sealed record FormulaResult(FormulaValue? Value, string? Problem)
{
    public bool Ok => Problem is null;
}
