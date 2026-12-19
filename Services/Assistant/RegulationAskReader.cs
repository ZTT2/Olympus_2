using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.Services.Assistant;

/// <summary>The answer to a question about the regulations: the text, the rows it cites and who wrote it.</summary>
public sealed record RegulationAnswer(string Text, IReadOnlyList<RegulationMatch> Cited, bool AiMade, string? Note);

/// <summary>
/// Ask the regulations, the Claude path (B4.16): with a key set (<see cref="ClaudeClient"/>) the question and the best matching stored rows
/// (their ids, text, citation; no site, unit or patient data) go to the Claude API, which answers only from those rows and cites them as [R1].
/// The answer is used only when every sentence cites a row that was sent, it cites no other, and it states no ruling
/// (<see cref="RegulationAsk.MakesRuling"/>); otherwise, and without a key or when the call fails, the keyword search's rows answer. The answer
/// is marked AI-made and always followed by <see cref="RegulationAsk.Disclaimer"/> in the view. Nothing is saved.
/// </summary>
public static class RegulationAskReader
{
    public static TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    internal const string Instructions =
        "You help a medical physicist look things up in a table of stored regulation and requirement rows. Answer only from the rows given, in two to four " +
        "plain sentences, and cite every statement with its row id in square brackets, like [R3]. If the rows do not answer the question, say so and cite nothing. " +
        "Never say or imply that a unit, a person or a practice complies or does not comply, is legal or illegal: you only say what the rows say. " +
        "Do not add rules from your own knowledge.";

    /// <summary>The user text sent: the question and the rows.</summary>
    public static string Prompt(string question, IReadOnlyList<RegulationMatch> rows)
    {
        var text = new StringBuilder("Question: ").Append(question.Trim()).Append("\n\nRows:\n");
        foreach (var m in rows)
        {
            var p = m.Passage;
            text.Append('[').Append(p.Ref).Append("] ").Append(p.Jurisdiction).Append(" · ").Append(p.Modality).Append(" · ").Append(p.Title).Append(": ").Append(p.Text);
            if (!string.IsNullOrWhiteSpace(p.Limit)) text.Append(" Limit: ").Append(p.Limit).Append('.');
            if (!string.IsNullOrWhiteSpace(p.Frequency)) text.Append(" How often: ").Append(p.Frequency).Append('.');
            text.Append(" Citation: ").Append(p.Citation).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>
    /// The rows an answer cites ([R1]), or null when it cites none, cites one that was not sent, has a sentence without a citation of a sent
    /// row, or states a ruling.
    /// </summary>
    public static IReadOnlyList<RegulationMatch>? CitedRows(string answer, IReadOnlyList<RegulationMatch> sent)
    {
        if (RegulationAsk.MakesRuling(answer)) return null;
        foreach (var sentence in Sentences(answer))
            if (!Regex.Matches(sentence, @"\[(R\d+)\]").Any(m => sent.Any(s => s.Passage.Ref == m.Groups[1].Value))) return null;
        var ids = Regex.Matches(answer, @"\[(R\d+)\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        if (ids.Count == 0) return null;
        var cited = new List<RegulationMatch>();
        foreach (var id in ids)
        {
            if (sent.FirstOrDefault(m => m.Passage.Ref == id) is not { } match) return null;
            cited.Add(match);
        }
        return cited;
    }

    /// <summary>The sentences of an answer: split after . ! or ? followed by a space, and at line breaks; a lone citation joins the sentence before it.</summary>
    internal static IReadOnlyList<string> Sentences(string answer)
    {
        var parts = Regex.Split(answer.Trim(), @"(?<=[.!?])\s+|\s*\n\s*").Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        var sentences = new List<string>();
        foreach (var part in parts)
        {
            if (sentences.Count > 0 && Regex.IsMatch(part, @"^(?:\[R\d+\][\s,;.]*)+$")) sentences[^1] += " " + part;
            else sentences.Add(part);
        }
        return sentences;
    }

    /// <summary>Answers a question from the rows: Claude when a key is set, else (or when its answer fails the checks) the keyword search.</summary>
    public static async Task<RegulationAnswer> AskAsync(string question, IReadOnlyList<RegulationPassage> passages, CancellationToken cancel = default)
    {
        var rows = RegulationAsk.Match(question, passages);
        var rules = new RegulationAnswer(RegulationAsk.RulesAnswer(rows), rows, false, null);
        if (rows.Count == 0 || !ClaudeClient.HasKey) return rules;
        try
        {
            var text = (await ClaudeClient.AskAsync(Instructions, Prompt(question, rows), 1024, Timeout, "low", cancel).ConfigureAwait(false)).Trim();
            if (CitedRows(text, rows) is { } cited) return new RegulationAnswer(text, cited, true, null);
            return rules with { Note = "the Claude API's answer did not cite the rows, so the rows answer" };
        }
        catch (ClaudeApiException e)
        {
            LogService.Warn("Ask the regulations: the Claude API gave no answer", e);
            return rules with { Note = "the Claude API could not be reached, so the rows answer" };
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            LogService.Warn("Ask the regulations: the Claude API did not answer in time", e);
            return rules with { Note = "the Claude API did not answer in time, so the rows answer" };
        }
    }
}
