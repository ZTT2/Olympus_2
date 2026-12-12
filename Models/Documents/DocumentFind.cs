using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Documents;

/// <summary>A place the find text appears: the page (from 1) and a short passage around it.</summary>
public sealed record DocumentFindHit(int Page, string Snippet)
{
    public string PageText => $"p. {Page}";
}

/// <summary>Find in a document (RES.09): every place a text appears in a PDF's page texts, case and spacing ignored. Pure.</summary>
public static class DocumentFind
{
    public const int MaxHits = 200;
    private const int Around = 50;

    public static List<DocumentFindHit> Find(IReadOnlyList<string> pageTexts, string? query)
    {
        var hits = new List<DocumentFindHit>();
        var words = Regex.Split(query?.Trim() ?? string.Empty, @"\s+");
        if (words.Length == 0 || words[0].Length == 0) return hits;
        var pattern = new Regex(string.Join(@"\s+", Array.ConvertAll(words, Regex.Escape)), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        for (var i = 0; i < pageTexts.Count && hits.Count < MaxHits; i++)
        {
            var text = pageTexts[i] ?? string.Empty;
            foreach (Match match in pattern.Matches(text))
            {
                var start = Math.Max(0, match.Index - Around);
                var end = Math.Min(text.Length, match.Index + match.Length + Around);
                var snippet = Regex.Replace(text[start..end], @"\s+", " ").Trim();
                hits.Add(new DocumentFindHit(i + 1, (start > 0 ? "… " : "") + snippet + (end < text.Length ? " …" : "")));
                if (hits.Count >= MaxHits) break;
            }
        }
        return hits;
    }
}
