using System;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>The severity words of a <see cref="SuiteProblem"/>.</summary>
public static class ProblemSeverity
{
    public const string Error = "error";
    public const string Warning = "warning";
    public const string Info = "info";
}

/// <summary>One finding about a suite definition (validation, or an override op that could not apply).</summary>
/// <param name="Code">S401 to S408, W502 to W505, I506, or a formula code (F2xx).</param>
/// <param name="Severity">One of <see cref="ProblemSeverity"/>.</param>
/// <param name="Scope">"base", "Siemens" or "Siemens / Ysio Max": which layer the problem is in.</param>
/// <param name="TestId">The suite test it concerns, or null.</param>
/// <param name="Message">Plain-English text for the administrator.</param>
public sealed record SuiteProblem(string Code, string Severity, string Scope, string? TestId, string Message)
{
    /// <summary>True when the severity is <see cref="ProblemSeverity.Error"/> (blocks publishing).</summary>
    public bool IsError => Severity == ProblemSeverity.Error;

    /// <summary>True when the problem is about an input page (F218 to F227, S414 to S424, W509 to W512).</summary>
    public bool IsPageProblem => IsPageCode(Code);

    /// <summary>True when <paramref name="code"/> is an input page code (F218 to F227, S414 to S424, W509 to W512).</summary>
    public static bool IsPageCode(string code)
    {
        if (code.Length != 4 || !int.TryParse(code.AsSpan(1), out var number)) return false;
        return code[0] switch { 'F' => number is >= 218 and <= 227, 'S' => number is >= 414 and <= 424, 'W' => number is >= 509 and <= 512, _ => false };
    }
}
