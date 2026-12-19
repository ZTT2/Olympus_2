using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// Draft a suite from a standards PDF, the Claude path (B4.15): with a key set (<see cref="ClaudeClient"/>) the standard's page text (nothing
/// else) goes to the Claude API, which proposes tests with inputs, formula, limits, a page and the words it read them from, paraphrasing the
/// requirement. Every proposal passes <see cref="StandardDraft.Verify"/>: a limit stays only with a page and evidence found on it. Without a
/// key, or when the call fails, the rules pass reads tables and tolerance lines only. The result is marked AI-made and never published.
/// </summary>
public static class StandardDraftReader
{
    private const int MaxTextChars = 80_000;
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(180);

    internal const string Instructions =
        "You help a medical physicist turn a standard or protocol for imaging equipment quality control into draft test definitions. " +
        "Answer with JSON only. Never copy the standard's sentences: paraphrase the requirement. Give a numeric limit only when the page states it, and always its page and the exact words you read it from.";

    /// <summary>The user text sent: the instructions for the answer and the page texts.</summary>
    public static string Prompt(IReadOnlyList<string> pages)
    {
        var text = new StringBuilder();
        for (var i = 0; i < pages.Count && text.Length < MaxTextChars; i++)
            text.Append("=== Page ").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" ===\n").Append(pages[i]).Append('\n');
        return "Read this standard and propose draft tests. Answer with a JSON array of objects {\"name\", \"section\", \"kind\": \"numeric\"|\"checklist\"|\"informational\", " +
               "\"requirement\": your own paraphrase, \"inputs\": [{\"id\": lowerCamelCase, \"label\", \"unit\"}], \"formula\": uses {id} of the inputs, e.g. \"{x}\" or \"percenterror({x}, {reference})\", " +
               "\"resultUnit\", \"min\": number or null, \"max\": number or null, \"page\": page number, \"evidence\": the exact words on that page}.\n\n" +
               (text.Length > MaxTextChars ? text.ToString(0, MaxTextChars) : text.ToString());
    }

    /// <summary>The verified proposals read from a Claude answer's text.</summary>
    public static List<StandardDraftTest> ParseText(string answer, IReadOnlyList<string> pages) => StandardDraft.Verify(StandardDraft.ParseAnswer(answer), pages);

    /// <summary>The proposals and a note about who read: Claude when a key is set and the call works, else the rules.</summary>
    public static async Task<(List<StandardDraftTest> Tests, string? Note)> ReadAsync(IReadOnlyList<string> pages, CancellationToken cancel = default)
    {
        if (ClaudeClient.HasKey)
        {
            try
            {
                var answer = await ClaudeClient.AskAsync(Instructions, Prompt(pages), 16_000, Timeout, "medium", cancel).ConfigureAwait(false);
                var tests = ParseText(answer, pages);
                if (tests.Count > 0) return (tests, "Read by the Claude API: every test is marked AI-made, so check each one against the standard.");
            }
            catch (ClaudeApiException e)
            {
                LogService.Warn("Draft from standard: the Claude API gave no answer", e);
                return (StandardDraft.Verify(StandardDraft.RulesPass(pages), pages), "The Claude API could not be reached, so only tables and tolerance lines were read by the rules.");
            }
            catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
            {
                LogService.Warn("Draft from standard: the Claude API did not answer in time", e);
                return (StandardDraft.Verify(StandardDraft.RulesPass(pages), pages), "The Claude API did not answer in time, so only tables and tolerance lines were read by the rules.");
            }
        }
        return (StandardDraft.Verify(StandardDraft.RulesPass(pages), pages),
            ClaudeClient.HasKey ? "Claude proposed nothing usable, so the rules read tolerance lines only." : "No Claude key is set, so the rules read tolerance lines only.");
    }
}
