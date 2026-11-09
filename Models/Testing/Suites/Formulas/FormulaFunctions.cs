using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The functions of the Stage A formula language and their argument counts (spec §4.2).</summary>
public static class FormulaFunctions
{
    /// <summary>Name → (minimum, maximum) argument count; a maximum of <see cref="int.MaxValue"/> means any number.</summary>
    private static readonly Dictionary<string, (int Min, int Max)> Table = new(StringComparer.Ordinal)
    {
        ["frac"] = (2, 2),
        ["sqrt"] = (1, 1),
        ["root"] = (2, 2),
        ["abs"] = (1, 1),
        ["exp"] = (1, 1),
        ["ln"] = (1, 1),
        ["log"] = (1, 1),
        ["min"] = (1, int.MaxValue),
        ["max"] = (1, int.MaxValue),
        ["mean"] = (1, int.MaxValue),
        ["sd"] = (2, int.MaxValue),
        ["worst"] = (1, int.MaxValue)
    };

    public static IEnumerable<string> Names => Table.Keys;

    public static bool IsKnown(string name) => Table.ContainsKey(name);

    /// <summary>The problem with a call's argument count, or null (<c>F204</c>).</summary>
    public static string? ArityProblem(string name, int count)
    {
        if (!Table.TryGetValue(name, out var range)) return null;
        if (count >= range.Min && count <= range.Max) return null;
        var noun = range.Min == 1 ? "argument" : "arguments";
        if (range.Max == int.MaxValue) return $"{name} needs at least {range.Min} {noun}";
        return $"{name} needs {range.Min} {noun}";
    }
}
