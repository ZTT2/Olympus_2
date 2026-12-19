using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// Reviewer questions for a shielding design (B5.28). The rules review (<see cref="ShieldingDesignReview"/>) always runs. With a
/// Claude API key on this computer (<see cref="ClaudeClient"/>, the RES.06 pattern) the design's inputs are sent (barrier types,
/// adjacent-area words, distances, T, U, P, materials, thicknesses and workload numbers: never the design name, designer, notes,
/// site, unit or any person) and Claude answers with short questions for the reviewer. The questions are only questions: they are
/// marked AI-made, change nothing and take no part in any calculation (the maths stays in Olympus). Nothing here runs without a key.
/// </summary>
public static class ShieldingReviewQuestions
{
    /// <summary>How long the Claude API may take before the review goes without questions.</summary>
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    public const int MaxQuestions = 8;

    public const string Instructions =
        "You help a medical physicist review a radiation shielding design made with NCRP Report 147 (and AAPM TG-108 for nuclear " +
        "medicine). You get the design's inputs only. Do not calculate thicknesses and do not say whether the design is right. " +
        "Write at most 8 short questions the reviewer should ask the designer: unusual or missing inputs, occupancy or use factors " +
        "that look unlikely for the named area, areas that may be missing (above, below, corridor, control room), workload that " +
        "does not match the method, and assumptions that should be written down. Answer with only a JSON array of strings.";

    /// <summary>The questions Claude asked, and the reason there are none (no key, no answer); never throws for an API problem.</summary>
    public static async Task<(IReadOnlyList<string> Questions, string? Note)> AskAsync(ShieldingDesign design, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (!ClaudeClient.HasKey) return ([], "No Claude API key is set on this computer, so only the rules review ran.");
        try
        {
            var text = await ClaudeClient.AskAsync(Instructions, ShieldingDesignReview.InputsText(design), 2048, Timeout, "medium", cancel)
                .ConfigureAwait(false);
            var questions = Parse(text);
            return questions.Count > 0 ? (questions, null) : ([], "The Claude API gave no questions that could be read.");
        }
        catch (ClaudeApiException e)
        {
            LogService.Warn("Shielding review: the Claude API gave no answer", e);
            return ([], "The Claude API could not be reached, so only the rules review ran.");
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            LogService.Warn("Shielding review: the Claude API did not answer in time", e);
            return ([], "The Claude API did not answer in time, so only the rules review ran.");
        }
    }

    /// <summary>The questions in an answer: a JSON array of strings, blanks dropped, at most <see cref="MaxQuestions"/>.</summary>
    public static IReadOnlyList<string> Parse(string answer)
    {
        if (ClaudeClient.FirstJson(answer ?? "", '[') is not JsonArray array) return [];
        return array.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : "")
            .Where(s => s.Length > 0).Take(MaxQuestions).ToList();
    }
}
