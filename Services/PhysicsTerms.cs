using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Services;

/// <summary>One physics term: how it is written in text, what it means in plain words and the words to look for in the CBT.</summary>
public sealed record PhysicsTerm(string Term, IReadOnlyList<string> Match, string Meaning, string Cbt);

/// <summary>A term found in a text: where it starts and how long it is.</summary>
public sealed record TermHit(PhysicsTerm Term, int Start, int Length);

/// <summary>
/// Q60: the short list of physics terms Olympus explains (the embedded <c>Glossary/PhysicsTerms.json</c>: about 60 terms in plain words,
/// each with the search words for its CBT section) and the search that finds them in a text. Only the FIRST occurrence of each term in a
/// text is marked, so a long text stays quiet. A match with a capital in it (AGD, kVp, mAs) must have the same capitals; an all-lowercase
/// match ignores case. A term is never found inside another word.
/// </summary>
public static class PhysicsTerms
{
    private static IReadOnlyList<PhysicsTerm>? _all;

    /// <summary>Every term, in file order.</summary>
    public static IReadOnlyList<PhysicsTerm> All => _all ??= Load();

    private static IReadOnlyList<PhysicsTerm> Load()
    {
        var assembly = typeof(PhysicsTerms).Assembly;
        using var stream = assembly.GetManifestResourceStream("Glossary.PhysicsTerms.json");
        if (stream is null) return [];
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var raw = JsonSerializer.Deserialize<List<Row>>(stream, options) ?? [];
        return raw.Where(r => !string.IsNullOrWhiteSpace(r.Term) && r.Match is { Count: > 0 } && !string.IsNullOrWhiteSpace(r.Meaning))
            .Select(r => new PhysicsTerm(r.Term!, r.Match!, r.Meaning!, string.IsNullOrWhiteSpace(r.Cbt) ? r.Term! : r.Cbt!)).ToList();
    }

    private sealed class Row
    {
        public string? Term { get; set; }
        public List<string>? Match { get; set; }
        public string? Meaning { get; set; }
        public string? Cbt { get; set; }
    }

    /// <summary>The first occurrence of each term in <paramref name="text"/>, in text order, none overlapping another (the longer wins).</summary>
    public static IReadOnlyList<TermHit> Find(string? text, IReadOnlyList<PhysicsTerm>? terms = null)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var candidates = new List<TermHit>();
        foreach (var term in terms ?? All)
        {
            TermHit? first = null;
            foreach (var match in term.Match)
            {
                var comparison = match.Any(char.IsUpper) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                for (var from = 0; from < text.Length;)
                {
                    var i = text.IndexOf(match, from, comparison);
                    if (i < 0) break;
                    from = i + 1;
                    if (!IsWordStart(text, i) || !IsWordEnd(text, i + match.Length)) continue;
                    if (first is null || i < first.Start) first = new TermHit(term, i, match.Length);
                    break;
                }
            }
            if (first is not null) candidates.Add(first);
        }

        // Longest first, then drop what overlaps a longer hit.
        var kept = new List<TermHit>();
        foreach (var hit in candidates.OrderByDescending(h => h.Length).ThenBy(h => h.Start))
            if (kept.All(k => hit.Start >= k.Start + k.Length || hit.Start + hit.Length <= k.Start)) kept.Add(hit);
        return kept.OrderBy(h => h.Start).ToList();
    }

    private static bool IsWordStart(string text, int i) => i == 0 || !char.IsLetterOrDigit(text[i - 1]);
    private static bool IsWordEnd(string text, int end) => end >= text.Length || !char.IsLetterOrDigit(text[end]);

    /// <summary>The CBT section that explains <paramref name="term"/> (its title holds the term's CBT words), or null when the library has none.</summary>
    public static CbtNode? CbtSectionFor(PhysicsTerm term, IEnumerable<CbtNode>? nodes = null)
    {
        IEnumerable<CbtNode> source;
        try { source = nodes ?? CbtLibrary.GetAll(); }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException) { return null; }
        var words = term.Cbt.Trim();
        return source.Where(n => n.IsSection && n.Title.Contains(words, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Title.Equals(words, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(n => n.Title.Length).FirstOrDefault();
    }
}
