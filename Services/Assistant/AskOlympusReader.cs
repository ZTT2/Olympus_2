using System;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// Reads an Ask Olympus question (SHL.20) into filters: with a Claude API key set on this computer, the Claude API reads it first
/// (<see cref="ClaudeClient"/>; only the question's words and the allowed modality and status words are sent, never site, unit or
/// patient data); without a key, or when the call fails or the answer can't be read, the rules read it (<see cref="AskOlympus"/>).
/// The units listed always come from the local search index.
/// </summary>
public static class AskOlympusReader
{
    /// <summary>How long the Claude API may take before the rules answer instead.</summary>
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>The filters for <paramref name="question"/> and a note when the Claude API was asked but the rules answered.</summary>
    public static async Task<(AskFilter Filter, string? Note)> ReadAsync(string question, SearchIndex index, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        question = AskOlympus.StripPrefix(question);
        var rules = AskOlympus.ReadByRules(question, index);
        if (!ClaudeClient.HasKey) return (rules, null);
        try
        {
            var text = await ClaudeClient.AskAsync(AskOlympus.ClaudeInstructions, "Question: " + question, 4096, Timeout, "low", cancel)
                .ConfigureAwait(false);
            if (AskOlympus.ParseClaude(ClaudeClient.FirstJson(text, '{')) is { IsEmpty: false } read) return (read, null);
            return (rules, "the Claude API could not read it, so the rules did");
        }
        catch (ClaudeApiException e)
        {
            LogService.Warn("Ask Olympus: the Claude API gave no answer", e);
            return (rules, "the Claude API could not be reached, so the rules read it");
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            LogService.Warn("Ask Olympus: the Claude API did not answer in time", e);
            return (rules, "the Claude API did not answer in time, so the rules read it");
        }
    }
}
