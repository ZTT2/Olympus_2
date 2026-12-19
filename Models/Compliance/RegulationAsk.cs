using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Compliance;

/// <summary>One stored row the question box can answer from: a regulatory requirement or a regulation, with its citation and link.</summary>
public sealed record RegulationPassage(
    string Ref, string Jurisdiction, string Modality, string Kind, string Title, string Text, string? Limit, string? Frequency, string Citation, string? Url)
{
    /// <summary>Everything that can match a word of the question.</summary>
    public string Haystack => string.Join(' ', Title, Text, Limit, Frequency, Citation, Jurisdiction, Modality, Kind);
}

/// <summary>A passage that matched, with its score.</summary>
public sealed record RegulationMatch(RegulationPassage Passage, double Score);

/// <summary>
/// Ask the regulations (B4.16): a question answered from the stored regulations and requirements rows of the chosen jurisdictions, citing the
/// rows and their source links. This is the rules path (keyword search over the rows, no network); with a Claude key set
/// <see cref="Services.Assistant.RegulationAskReader"/> writes the answer from the same rows. It is a pointer to the rows, never a ruling:
/// <see cref="Disclaimer"/> is always shown and nothing here says that a unit or practice complies. Pure apart from <see cref="Passages"/>.
/// </summary>
public static class RegulationAsk
{
    public const string Disclaimer =
        "A summary of the rows stored in Olympus, not the regulation itself and not legal advice. Olympus cannot say that a unit or a practice complies: read the cited regulation.";

    /// <summary>Rows shown (and sent to Claude) at most.</summary>
    public const int MaxMatches = 6;

    private static readonly HashSet<string> Stop = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "and", "or", "of", "to", "in", "on", "for", "is", "are", "be", "do", "does", "did", "how", "what", "which", "who", "when",
        "where", "why", "i", "we", "my", "our", "it", "its", "that", "this", "with", "at", "by", "as", "can", "must", "need", "needs", "have", "has",
        "should", "there", "any", "about", "from", "me", "us", "you", "your", "much", "many", "often", "required", "require", "requirement", "requirements",
        "rule", "rules", "regulation", "regulations", "law", "state", "federal"
    };

    /// <summary>The words of a question that count for matching: lower case, letters and digits, no stop words, a plural 's' removed.</summary>
    public static IReadOnlyList<string> Terms(string? question)
    {
        if (string.IsNullOrWhiteSpace(question)) return [];
        return Regex.Matches(question.ToLowerInvariant(), @"[\p{L}\p{N}][\p{L}\p{N}\-]*")
            .Select(m => m.Value).Where(w => w.Length > 1 && !Stop.Contains(w)).Select(Stem).Distinct().ToList();
    }

    private static string Stem(string word) =>
        word.Length > 4 && word.EndsWith("ies", StringComparison.Ordinal) ? word[..^3] + "y"
        : word.Length > 3 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;

    /// <summary>
    /// The rows that best match <paramref name="question"/>, best first (at most <see cref="MaxMatches"/>). A word counts when a word of the row starts with it
    /// (so "annual" finds "annually"); a word in the title or citation counts triple, one in the requirement text or limit double, one anywhere else once.
    /// A row with no matching word is left out, so an unrelated question finds nothing.
    /// </summary>
    public static IReadOnlyList<RegulationMatch> Match(string? question, IReadOnlyList<RegulationPassage> passages, int max = MaxMatches)
    {
        var terms = Terms(question);
        if (terms.Count == 0) return [];
        var found = new List<RegulationMatch>();
        foreach (var p in passages)
        {
            var strong = WordsOf(p.Title + " " + p.Citation);
            var body = WordsOf(p.Text + " " + p.Limit + " " + p.Frequency);
            var rest = WordsOf(p.Jurisdiction + " " + p.Modality + " " + p.Kind);
            double score = 0;
            var hit = 0;
            foreach (var t in terms)
            {
                var s = Has(strong, t) ? 3 : Has(body, t) ? 2 : Has(rest, t) ? 1 : 0;
                if (s > 0) hit++;
                score += s;
            }
            if (hit == 0) continue;
            score += hit == terms.Count ? terms.Count : 0;   // every word found: a better answer than the same score spread thin
            found.Add(new RegulationMatch(p, score));
        }
        return found.OrderByDescending(m => m.Score).ThenBy(m => m.Passage.Ref, StringComparer.Ordinal).Take(max).ToList();
    }

    private static List<string> WordsOf(string text) =>
        Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}][\p{L}\p{N}\-]*").Select(m => m.Value).ToList();

    private static bool Has(List<string> words, string term) => words.Any(w => w.StartsWith(term, StringComparison.Ordinal));

    /// <summary>The rules' answer: the matching rows in plain words with their citations, or a line that says nothing matched. Never a ruling.</summary>
    public static string RulesAnswer(IReadOnlyList<RegulationMatch> matches) =>
        matches.Count == 0
            ? "No stored row matches the question. Try other words, or choose more jurisdictions."
            : $"{(matches.Count == 1 ? "One stored row matches" : $"{matches.Count} stored rows match")} the question, best first. Read the cited regulation before relying on any of them.";

    /// <summary>The rows of the chosen jurisdictions (the built-in ones with the practice's changes; removed requirements left out).</summary>
    public static List<RegulationPassage> Passages(IReadOnlySet<string>? jurisdictions)
    {
        bool In(string place) => jurisdictions is null || jurisdictions.Contains(place);
        var list = new List<RegulationPassage>();
        var n = 0;
        foreach (var r in RegulatoryRequirements.All().Where(r => r.Status != RequirementStatus.Removed && In(r.Jurisdiction)))
            list.Add(new RegulationPassage("R" + ++n, r.Jurisdiction, r.Modality, "Requirement", r.Topic, r.Requirement, r.Limit, r.Frequency, r.Citation, r.Url));
        foreach (var g in Regulations.All().Where(g => In(g.Jurisdiction) && !string.IsNullOrWhiteSpace(g.Requirement ?? g.Title)))
            list.Add(new RegulationPassage("R" + ++n, g.Jurisdiction, g.Modality, "Regulation", g.Title, g.Requirement ?? g.Title, null, null, g.Citation, g.Url));
        return list;
    }

    private static readonly Regex Ruling = new(
        @"\b(?:is|are|was|were|remains?)\s+(?:legally\s+|fully\s+)?(?:in\s+compliance|compliant|non-?compliant|in\s+violation|violating|legal|illegal|lawful|unlawful)|\bcompl(?:y|ies)\s+with\b|\bdoes\s+not\s+comply\b|\bdo\s+not\s+comply\b|\bnot\s+compliant\b|\byou\s+(?:are|have)\s+(?:compliant|complied)" +
        @"|\bmeets?\s+(?:the|this|these|all|its|their)?\s*requirements?\b|\bsatisf(?:y|ies|ied)\b|\b(?:is|are)\s+acceptable\b|\bpass(?:es|ed)\b|\b(?:is|are)\s+permitted\b|\bcomplies\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>True when an answer text states that something complies or violates. Such an answer is never shown (the rules' rows are).</summary>
    public static bool MakesRuling(string answer) => Ruling.IsMatch(answer);
}
