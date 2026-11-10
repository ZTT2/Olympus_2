using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Reporting;

/// <summary>One finding about a test report template (R601 to R607, W651).</summary>
/// <param name="Code">The problem code, such as R602.</param>
/// <param name="Severity">One of <see cref="ProblemSeverity"/>.</param>
/// <param name="BlockId">The block it concerns, or null.</param>
/// <param name="Message">Plain-English text for the administrator.</param>
public sealed record TemplateProblem(string Code, string Severity, string? BlockId, string Message);

/// <summary>Checks the validator cannot make itself: whether a template image exists and whether a font is installed.</summary>
public sealed record TemplateChecks(Func<string, bool>? ImageExists = null, Func<string, bool>? FontInstalled = null);

/// <summary>Validates a test report template before it is published (spec section 6).</summary>
public static class TemplateValidator
{
    /// <summary>The problems in a layout, for a template of the given scope and, when known, the resolved suite it will be used with.</summary>
    public static IReadOnlyList<TemplateProblem> Validate(ReportLayout layout, string scope, ResolvedSuite? suite, TemplateChecks? checks = null)
        => throw new NotImplementedException();
}
