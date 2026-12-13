using System;

namespace Olympus_2.Models.Dashboard;

/// <summary>
/// The up-to-date target on the Dashboard's headline (DSH.08): a percentage of the scheduled units the practice aims to keep up to date,
/// chosen per account (Customise). The headline bar marks it and says how many units are short.
/// </summary>
public static class UpToDateTarget
{
    /// <summary>The units needed to reach the target, less those up to date; 0 when met or with no target.</summary>
    public static int Short(int? targetPercent, int upToDate, int scheduled) =>
        targetPercent is not { } t || scheduled <= 0 ? 0 : Math.Max(0, (int)Math.Ceiling(scheduled * t / 100.0 - 1e-9) - upToDate);

    /// <summary>"Target 95% · 3 units short", "Target 95% · met"; empty with no target or no units scheduled.</summary>
    public static string Text(int? targetPercent, int upToDate, int scheduled)
    {
        if (targetPercent is not { } t || scheduled <= 0) return string.Empty;
        var shortBy = Short(t, upToDate, scheduled);
        return shortBy == 0 ? $"Target {t}% · met" : $"Target {t}% · {shortBy.Plural("unit")} short";
    }
}
