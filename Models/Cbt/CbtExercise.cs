using System;

namespace Olympus_2.Models.Cbt;

/// <summary>What a CBT exercise opens (CBT-10): a Sim Rad study or a Sim Med scenario.</summary>
public enum CbtExerciseTarget { SimRad, SimMed }

/// <summary>
/// The link of a CBT exercise (glossary: CBT exercise), kept in <see cref="CbtNode.Url"/>: <c>simrad:&lt;study Uid&gt;</c> opens that
/// Sim Rad study on the Sim Rad page (a trainee sees another account's study read-only, by the Sim Rad rules), <c>simmed:&lt;scenario
/// name&gt;</c> opens Sim Med on Prepare with that scenario chosen (a built-in or a saved one, found by name). Pure.
/// </summary>
public static class CbtExercise
{
    public const string SimRadScheme = "simrad:";
    public const string SimMedScheme = "simmed:";

    public static string SimRad(string studyUid) => SimRadScheme + studyUid.Trim();

    public static string SimMed(string scenarioName) => SimMedScheme + scenarioName.Trim();

    /// <summary>The target and its key (the study Uid or the scenario name); null for anything else.</summary>
    public static (CbtExerciseTarget Target, string Key)? Parse(string? url)
    {
        if (url is null) return null;
        if (url.StartsWith(SimRadScheme, StringComparison.OrdinalIgnoreCase) && url[SimRadScheme.Length..].Trim() is { Length: > 0 } uid)
            return (CbtExerciseTarget.SimRad, uid);
        if (url.StartsWith(SimMedScheme, StringComparison.OrdinalIgnoreCase) && url[SimMedScheme.Length..].Trim() is { Length: > 0 } name)
            return (CbtExerciseTarget.SimMed, name);
        return null;
    }

    public static bool IsValid(string? url) => Parse(url) is not null;

    /// <summary>The row's info pill: "Sim Rad exercise" or "Sim Med exercise".</summary>
    public static string Pill(string? url) => Parse(url)?.Target == CbtExerciseTarget.SimMed ? "Sim Med exercise" : "Sim Rad exercise";

    /// <summary>The line beside the pill: where Start Exercise goes.</summary>
    public static string Where(string? url) => Parse(url) switch
    {
        { Target: CbtExerciseTarget.SimMed } t => $"Opens \"{t.Key}\" in Sim Med Prepare",
        { Target: CbtExerciseTarget.SimRad } => "Opens the study in Sim Rad",
        _ => "No study or scenario linked"
    };
}
