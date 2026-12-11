using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.Services;

/// <summary>
/// The plain-language first page of a shielding report (SHD.14): one headline that says whether the room passes, what failed, and
/// what to do, in words a client reads. <see cref="Passes"/> is null when the answer is not known yet (something not calculated
/// or not measured).
/// </summary>
public sealed record PlainSummary(string Headline, bool? Passes, IReadOnlyList<string> Findings, IReadOnlyList<string> Actions);

/// <summary>One barrier of a design as the plain summary reads it.</summary>
public sealed record PlainBarrier(string Name, string? AdjacentArea, string? Material, bool Calculated, double? RequiredMillimetres,
    double? RequiredLead, bool ThicknessKnown, double? AddMillimetres, bool AddInLead);

/// <summary>Builds <see cref="PlainSummary"/>s for designs and verifications. Pure.</summary>
public static class ShieldingPlainSummary
{
    private static readonly CultureInfo C = CultureInfo.CurrentCulture;

    private static string Mm(double v) => v.ToString("0.##", C) + " mm";

    private static string Where(PlainBarrier b) =>
        string.IsNullOrWhiteSpace(b.AdjacentArea) ? $"the {b.Name}" : $"the {b.Name} (next to the {b.AdjacentArea!.Trim().ToLower(C)})";

    /// <summary>The summary of a design: is the shielding there (or specified) enough, and what must be added where.</summary>
    public static PlainSummary ForDesign(IReadOnlyList<PlainBarrier> barriers)
    {
        var findings = new List<string>();
        var actions = new List<string>();
        if (barriers.Count == 0)
            return new PlainSummary("This design has no barriers yet, so it cannot say whether the room is shielded.", null, findings, actions);

        var notCalculated = barriers.Where(b => !b.Calculated).ToList();
        var needMore = barriers.Where(b => b.Calculated && b.AddMillimetres is > 0).ToList();
        var noneRequired = barriers.Count(b => b.Calculated && b.RequiredMillimetres is <= 0);
        var unknownExisting = barriers.Where(b => b.Calculated && b.RequiredMillimetres is > 0 && !b.ThicknessKnown).ToList();

        foreach (var b in needMore)
        {
            var unit = b.AddInLead ? " of lead (Pb)" : " of " + (b.Material ?? "shielding").ToLower(C);
            var lead = b.AddInLead ? b.AddMillimetres : null;
            var stock = LeadSheetStock.SuggestionFor(lead);
            findings.Add($"{Capital(Where(b))} needs {Mm(b.AddMillimetres!.Value)}{unit} more than is there now.");
            actions.Add($"Add {Mm(b.AddMillimetres.Value)}{unit} to {Where(b)}" + (stock is null ? "." : $" (for example a stock sheet of {stock})."));
        }

        foreach (var b in unknownExisting)
        {
            var lead = b.RequiredLead ?? (ShieldingMaterials.IsLead(b.Material) ? b.RequiredMillimetres : null);
            var stock = LeadSheetStock.SuggestionFor(lead);
            actions.Add($"Build {Where(b)} with at least {Mm(b.RequiredMillimetres!.Value)} of {(b.Material ?? "shielding").ToLower(C)}" +
                        (lead is { } pb && !ShieldingMaterials.IsLead(b.Material) ? $" ({Mm(pb)} lead equivalent)" : "") +
                        (stock is null ? "." : $"; in lead, a stock sheet of {stock}."));
        }

        foreach (var b in notCalculated) findings.Add($"{Capital(Where(b))} is not calculated yet.");
        if (noneRequired > 0) findings.Add($"{noneRequired.Plural("barrier")} {(noneRequired == 1 ? "needs" : "need")} no shielding at all.");

        string headline;
        bool? passes;
        if (needMore.Count > 0)
        {
            headline = $"The room needs more shielding at {needMore.Count.Plural("barrier")}. The list below says what to add and where.";
            passes = false;
        }
        else if (notCalculated.Count > 0)
        {
            headline = $"This design is not finished: {notCalculated.Count.Plural("barrier")} not calculated yet.";
            passes = null;
        }
        else if (unknownExisting.Count > 0)
        {
            headline = "The shielding below is what the room needs. Build each barrier with at least the thickness listed.";
            passes = true;
        }
        else
        {
            headline = "The room's shielding is sufficient: every barrier has at least the shielding it needs.";
            passes = true;
        }

        if (actions.Count == 0 && passes == true) actions.Add("Nothing to add. Keep this report with the room's records.");
        return new PlainSummary(headline, passes, findings, actions);
    }

    /// <summary>The plain barriers of a design's report lines.</summary>
    public static PlainBarrier From(ShieldingBarrier b, BarrierResult result, ThicknessParser.Additional? additional) => new(
        string.IsNullOrWhiteSpace(b.Name) ? "unnamed barrier" : b.Name!.Trim(), b.AdjacentArea, b.Material,
        result.Ok && result.RequiredThickness is not null, result.RequiredThickness, result.RequiredLeadEquivalent,
        additional is not null, additional?.Millimetres, additional?.InLead ?? false);

    /// <summary>The summary of a verification: did the installed barriers pass, which failed and by how much, and what to do.</summary>
    public static PlainSummary ForVerification(ShieldingVerification verification)
    {
        var findings = new List<string>();
        var actions = new List<string>();
        foreach (var barrier in verification.Barriers)
        {
            var name = "the " + barrier.Label;
            switch (barrier.Result)
            {
                case VerificationResults.Fail:
                {
                    var voids = verification.VoidsFor(barrier).Count();
                    if (ShieldingShortfall.For(verification, barrier) is { } shortfall)
                    {
                        findings.Add($"{Capital(name)} failed: it measured {shortfall.InferredLead.ToString("0.##", C)} mm lead equivalent against " +
                                     $"{shortfall.SpecifiedLead.ToString("0.##", C)} mm specified ({shortfall.ShortText}).");
                        actions.Add($"{shortfall.RemedyText} to {name}, then survey it again.");
                    }
                    else if (voids == 0)
                    {
                        findings.Add($"{Capital(name)} failed. {barrier.ResultReason}".TrimEnd());
                        actions.Add($"Repair {name} as the details pages say, then survey it again.");
                    }

                    if (voids > 0)
                    {
                        findings.Add($"{Capital(name)} has {voids.Plural("gap")} (void) in its shielding.");
                        actions.Add($"Close the {(voids == 1 ? "gap" : "gaps")} in {name} with lead backing, then survey it again.");
                    }

                    break;
                }
                case VerificationResults.Inconclusive:
                    findings.Add($"{Capital(name)} could not be shown to meet its specification (the reading was at the meter's limit).");
                    actions.Add($"Measure {name} again with a stronger source or a longer count.");
                    break;
                case VerificationResults.Incomplete:
                case VerificationResults.NotTested:
                case null:
                    findings.Add($"{Capital(name)} is not fully measured yet.");
                    break;
            }
        }

        var failed = verification.Barriers.Count(b => b.Result == VerificationResults.Fail);
        string headline;
        bool? passes;
        if (verification.Barriers.Count == 0)
        {
            headline = "This survey has no barriers.";
            passes = null;
        }
        else if (failed > 0)
        {
            headline = $"The room does not pass: {failed.Plural("barrier")} of {verification.Barriers.Count} failed. The list below says what to fix.";
            passes = false;
        }
        else if (verification.Result == VerificationResults.Pass)
        {
            headline = "The room passes: every barrier measured meets its shielding specification.";
            passes = true;
            actions.Add("Nothing to fix. Keep this report with the room's records.");
        }
        else
        {
            headline = "The survey is not finished, so the room's result is not known yet.";
            passes = null;
        }

        return new PlainSummary(headline, passes, findings, actions);
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], C) + text[1..];
}
