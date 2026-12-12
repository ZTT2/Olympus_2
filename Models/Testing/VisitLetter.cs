using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>One unit's line of a visit letter: the unit, its passed and judged results, and the failed tests with the standard finding.</summary>
public sealed record VisitLetterUnit(string Unit, int Passed, int Judged, IReadOnlyList<(string Test, string? Recommendation)> Failed);

/// <summary>
/// Draft Client Letter… on a past visit (glossary: visit letter, SWS.12): the cover email's text built from the visit's results and
/// the standard findings of its failed tests, ready to edit in the Email Reports dialog with the signed reports attached. Pure.
/// </summary>
public static class VisitLetter
{
    public static string Subject(string site, DateTime day) => $"{site}: results of the visit on {day.ToIsoDay()}";

    public static string Body(string site, string? recipientName, DateTime day, IReadOnlyList<VisitLetterUnit> units, string? physicist)
    {
        var nl = Environment.NewLine;
        var text = new StringBuilder();
        text.Append(string.IsNullOrWhiteSpace(recipientName) ? "Hello," : $"Dear {recipientName.Trim()},").Append(nl).Append(nl);
        text.Append($"We tested {units.Count.Plural("unit")} at {site} on {day.ToIsoDay()}. The results are below and the signed reports are attached.")
            .Append(nl).Append(nl);
        foreach (var u in units)
        {
            text.Append("- ").Append(u.Unit).Append(": ");
            text.Append(u.Judged == 0 ? "tested" : u.Failed.Count == 0 ? $"all {u.Judged} results passed" : $"{u.Passed} of {u.Judged} results passed");
            text.Append('.').Append(nl);
            foreach (var (test, recommendation) in u.Failed)
                text.Append("    Failed: ").Append(test).Append(string.IsNullOrWhiteSpace(recommendation) ? string.Empty : $". {recommendation!.Trim()}").Append(nl);
        }

        text.Append(nl);
        text.Append(units.Any(u => u.Failed.Count > 0)
            ? "Please arrange the corrections listed above. We will follow up on each failed test with you and retest where needed."
            : "No action is needed before the next scheduled test.");
        text.Append(nl).Append(nl).Append("Kind regards,");
        if (!string.IsNullOrWhiteSpace(physicist)) text.Append(nl).Append(physicist.Trim());
        return text.ToString();
    }
}
