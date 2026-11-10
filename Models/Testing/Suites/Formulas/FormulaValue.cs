using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// A value in a formula: a number, a true/false value, a list of numbers (the readings of a multi-reading input) or
/// text (a text unit attribute or a <c>"text"</c> literal). Look at <see cref="IsNumber"/>, <see cref="IsBoolean"/>,
/// <see cref="IsList"/> or <see cref="IsText"/> before reading the matching member; the others hold empty defaults.
/// </summary>
public readonly struct FormulaValue
{
    private readonly IReadOnlyList<double>? _list;
    private readonly string? _text;

    private FormulaValue(double number, bool boolean, bool isBoolean, IReadOnlyList<double>? list, string? text)
    {
        Number = number;
        Boolean = boolean;
        IsBoolean = isBoolean;
        _list = list;
        _text = text;
    }

    public double Number { get; }
    public bool Boolean { get; }
    public bool IsBoolean { get; }

    /// <summary>The numbers of a list value, in reading order; empty for any other value.</summary>
    public IReadOnlyList<double> List => _list ?? Array.Empty<double>();

    /// <summary>The text of a text value; empty for any other value.</summary>
    public string Text => _text ?? string.Empty;

    /// <summary>True for a single number.</summary>
    public bool IsNumber => !IsBoolean && !IsList && !IsText;

    /// <summary>True for a list of numbers.</summary>
    public bool IsList => _list is not null;

    /// <summary>True for text.</summary>
    public bool IsText => _text is not null;

    public static FormulaValue Of(double number) => new(number, false, false, null, null);
    public static FormulaValue Of(bool value) => new(0, value, true, null, null);

    /// <summary>A list of numbers.</summary>
    public static FormulaValue Of(IReadOnlyList<double> list) => new(0, false, false, list, null);

    /// <summary>A piece of text.</summary>
    public static FormulaValue Of(string text) => new(0, false, false, null, text);
}
