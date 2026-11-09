using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>Checks a suite definition before publishing: S401 to S407 (errors), W502 to W505 (warnings), I506 (info).</summary>
public static class SuiteValidator
{
    /// <summary>All problems in the definition and its override layers; formula codes (F2xx) come from the formula validator, prefixed with the scope.</summary>
    /// <param name="definition">The definition to check.</param>
    /// <param name="basedOn">The version it was copied from, for the warnings that compare the two; or null.</param>
    public static IReadOnlyList<SuiteProblem> Validate(SuiteDefinition definition, SuiteDefinition? basedOn = null) =>
        throw new NotImplementedException();
}
