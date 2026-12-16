using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>How well a text matched: a higher score is a better match; <see cref="Positions"/> are the title's matched characters.</summary>
public sealed record FuzzyResult(int Score, IReadOnlyList<int> Positions)
{
    public static readonly FuzzyResult Empty = new(0, []);
}

/// <summary>
/// The command bar's matching, like a code editor's: the letters typed must appear in order, not side by side ("opset" finds Open
/// Settings). Letters at the start of a word and letters side by side score higher, letters skipped cost a little. The words typed
/// match on their own, in any order, each in the title or at the start of a word of the aliases. Pure.
/// </summary>
public static class FuzzyMatch
{
    private const int Letter = 1;
    private const int WordStart = 8;
    private const int SideBySide = 5;
    private const int TitleStart = 2;
    private const int MostGapCost = 3;

    /// <summary>Per letter of a word found in an alias: below the same word in a title, above scattered letters.</summary>
    private const int AliasLetter = 4;

    /// <summary>The whole alias word is typed ("quit"): above letters scattered over a title ("Quick capture").</summary>
    private const int WholeAlias = 8;

    private const int Impossible = int.MinValue / 2;

    /// <summary>
    /// Matches every word of <paramref name="query"/> in <paramref name="title"/> or in <paramref name="aliases"/>; null when one
    /// word is in neither. An empty query matches everything with score 0.
    /// </summary>
    public static FuzzyResult? Match(string? query, string title, IEnumerable<string>? aliases = null)
    {
        var words = (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return FuzzyResult.Empty;
        var aliasWords = (aliases ?? []).SelectMany(a => a.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var score = 0;
        var positions = new SortedSet<int>();
        foreach (var word in words)
        {
            var inTitle = MatchWord(word, title);
            var inAlias = aliasWords.Where(a => a.StartsWith(word, StringComparison.OrdinalIgnoreCase))
                .Select(a => word.Length * AliasLetter + (a.Length == word.Length ? WholeAlias : 0)).DefaultIfEmpty(0).Max();
            if (inTitle is null && inAlias == 0) return null;
            if (inTitle is not null && inTitle.Score >= inAlias)
            {
                score += inTitle.Score;
                positions.UnionWith(inTitle.Positions);
            }
            else score += inAlias;
        }
        return new FuzzyResult(score, positions.ToList());
    }

    /// <summary>
    /// The best placing of one word's letters in <paramref name="text"/>. The first letter must start a word of the text, unless the
    /// whole word typed stands in the text as it is; so scattered letters inside words are no match.
    /// </summary>
    internal static FuzzyResult? MatchWord(string word, string text)
    {
        int n = word.Length, m = text.Length;
        if (n == 0) return FuzzyResult.Empty;
        if (n > m) return null;

        // best[i, j]: the best score with letter i of the word on character j of the text; from[i, j]: where letter i - 1 was.
        var best = new int[n, m];
        var from = new int[n, m];
        for (var i = 0; i < n; i++)
        for (var j = 0; j < m; j++)
        {
            best[i, j] = Impossible;
            if (char.ToLowerInvariant(word[i]) != char.ToLowerInvariant(text[j])) continue;
            var own = Letter + (StartsWord(text, j) ? WordStart : 0) + (j == 0 ? TitleStart : 0);
            if (i == 0)
            {
                if (StartsWord(text, j)) best[i, j] = own;
                continue;
            }
            for (var k = 0; k < j; k++)
            {
                if (best[i - 1, k] == Impossible) continue;
                var gap = j - k - 1;
                var total = best[i - 1, k] + own + (gap == 0 ? SideBySide : -Math.Min(gap, MostGapCost));
                if (total <= best[i, j]) continue;
                best[i, j] = total;
                from[i, j] = k;
            }
        }

        var end = Enumerable.Range(0, m).MaxBy(j => best[n - 1, j]);
        if (best[n - 1, end] == Impossible)
        {
            var at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            return at < 0 ? null : new FuzzyResult(n * Letter + (n - 1) * SideBySide, Enumerable.Range(at, n).ToList());
        }

        var places = new int[n];
        for (int i = n - 1, j = end; i >= 0; j = from[i, j], i--) places[i] = j;
        return new FuzzyResult(best[n - 1, end], places);
    }

    private static bool StartsWord(string text, int at) => char.IsLetterOrDigit(text[at]) && (at == 0 || !char.IsLetterOrDigit(text[at - 1]));
}
