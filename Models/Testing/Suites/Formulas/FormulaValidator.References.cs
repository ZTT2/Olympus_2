using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The checks of references to other tests: {test.id.result} and {fleet.id.stat}.</summary>
public static partial class FormulaValidator
{
    private static void CheckTestReference(VariableExpr v, ValidationContext ctx, List<FormulaError> errors, List<string> tests)
    {
        if (v.Property != "result")
            errors.Add(new FormulaError("F210", "Only .result is supported for another test in this version", v.Start, v.Length));

        if (string.Equals(v.Name, ctx.TestId, StringComparison.Ordinal))
        {
            errors.Add(new FormulaError("F208", "A test can't use its own result; use {result} in its limits", v.Start, v.Length));
            return;
        }

        if (!ctx.Tests.TryGetValue(v.Name, out var checklist))
        {
            var hint = FormulaError.Suggest(v.Name, ctx.Tests.Keys);
            errors.Add(new FormulaError("F206", $"Unknown test {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {hint}?"), v.Start, v.Length, hint));
            return;
        }

        if (checklist)
        {
            errors.Add(new FormulaError("F207", $"\"{v.Name}\" is a checklist and has no numeric result", v.Start, v.Length));
            return;
        }

        if (!tests.Contains(v.Name)) tests.Add(v.Name);
    }

    /// <summary>
    /// <c>{fleet.id.stat}</c>: a statistic from <see cref="FleetAverages.Statistics"/> of a numeric suite test. A test may read
    /// its own fleet value (it is not a dependency on this session), so no F208 here.
    /// </summary>
    private static void CheckFleetReference(VariableExpr v, ValidationContext ctx, List<FormulaError> errors)
    {
        if (!FleetAverages.Statistics.Contains(v.Property ?? string.Empty, StringComparer.Ordinal))
            errors.Add(new FormulaError("F210", $"{{{v.Raw}}}: use .{string.Join(", .", FleetAverages.Statistics)}", v.Start, v.Length));

        if (!ctx.Tests.TryGetValue(v.Name, out var checklist))
        {
            var hint = FormulaError.Suggest(v.Name, ctx.Tests.Keys);
            errors.Add(new FormulaError("F206", $"Unknown test {{{v.Raw}}}" + (hint is null ? string.Empty : $" — did you mean {hint}?"), v.Start, v.Length, hint));
            return;
        }

        if (checklist)
            errors.Add(new FormulaError("F207", $"\"{v.Name}\" is a checklist and has no numeric result", v.Start, v.Length));
    }
}
