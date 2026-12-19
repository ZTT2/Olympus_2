using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services.Assistant;

/// <summary>
/// The Claude rewording of model lore (B4.18): with a key set (<see cref="ClaudeClient"/>), the rules' lore lines (counts counted from
/// the practice's own results, <see cref="ModelLore"/>) go to the API only to be put into plainer words for the visit briefing. Only
/// the lines are sent (test names and counts, no site, unit or patient data). A reworded line is used only when it keeps the test name,
/// the line's numbers in their order and a single sentence (<see cref="ModelLore.KeepsFacts"/>); otherwise the rules' line stays. Without a key, or when the call
/// fails, the rules' lines are used. The result is marked AI-made by the caller. Answers are kept for the session so a tab opened
/// again does not call twice.
/// </summary>
public static class ModelLoreReader
{
    /// <summary>How long the API may take before the rules' lines are used.</summary>
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    internal const string Instructions =
        "You reword short equipment findings for a medical physicist's visit briefing. Keep every number and every test name exactly as given, " +
        "add no fact and no advice, keep each line to one short sentence. Answer with JSON only: an array of strings, one per input line, in the same order.";

    private static readonly ConcurrentDictionary<string, IReadOnlyList<string>> Kept = new();

    /// <summary>The user text sent: the numbered lines and nothing else.</summary>
    public static string Prompt(IReadOnlyList<string> lines) =>
        "Reword these findings. Answer with a JSON array of " + lines.Count + " strings.\n\n" +
        string.Join("\n", lines.Select((l, i) => $"{i + 1}. {l}"));

    /// <summary>
    /// The reworded lines from the API's answer text, each only when it keeps the facts of its original (<see cref="ModelLore.KeepsFacts"/>);
    /// null when the answer is not an array of as many strings as there are lines.
    /// </summary>
    public static IReadOnlyList<string>? Parse(string text, IReadOnlyList<LoreLine> originals)
    {
        if (ClaudeClient.FirstJson(text, '[') is not JsonArray items || items.Count != originals.Count) return null;
        var result = new List<string>();
        for (var i = 0; i < originals.Count; i++)
        {
            var word = items[i]?.GetValueKind() == System.Text.Json.JsonValueKind.String ? items[i]!.GetValue<string>().Trim() : null;
            result.Add(!string.IsNullOrWhiteSpace(word) && ModelLore.KeepsFacts(originals[i], word) ? word : originals[i].Text);
        }
        return result;
    }

    /// <summary>The lines to show and whether the Claude API reworded any of them.</summary>
    public static async Task<(IReadOnlyList<string> Lines, bool Reworded)> RewordAsync(IReadOnlyList<LoreLine> lore, CancellationToken cancel = default)
    {
        IReadOnlyList<string> lines = lore.Select(l => l.Text).ToList();
        if (lines.Count == 0 || !ClaudeClient.HasKey) return (lines, false);
        var key = string.Join("\n", lines);
        if (Kept.TryGetValue(key, out var kept)) return (kept, !kept.SequenceEqual(lines));
        try
        {
            var text = await ClaudeClient.AskAsync(Instructions, Prompt(lines), 2048, Timeout, "low", cancel).ConfigureAwait(false);
            if (Parse(text, lore) is not { } words) return (lines, false);
            if (Kept.Count > 200) Kept.Clear();
            Kept[key] = words;
            return (words, !words.SequenceEqual(lines));
        }
        catch (ClaudeApiException e)
        {
            LogService.Warn("Model lore: the Claude API gave no answer", e);
            return (lines, false);
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            LogService.Warn("Model lore: the Claude API did not answer in time", e);
            return (lines, false);
        }
    }

    /// <summary>Forgets the kept answers (tests).</summary>
    internal static void Forget() => Kept.Clear();
}
