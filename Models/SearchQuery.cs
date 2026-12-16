using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>
/// What a global search query asks for once its search operators are read (SHL.08): the kinds of result it is limited to (<c>s:</c>
/// sites, <c>u:</c> units, <c>t:</c> tests, <c>m:</c> messages, <c>d:</c> documents, also as <c>site:</c>, <c>unit:</c>, <c>test:</c>,
/// <c>msg:</c>, <c>doc:</c>), the words a result's site must match (<c>in:north</c>), and the other words. A word typed straight after
/// an operator (<c>u:aquilion</c>) is an ordinary word. Pure.
/// </summary>
public sealed record SearchQuery(IReadOnlySet<string> Kinds, IReadOnlyList<string> SiteWords, IReadOnlyList<string> Words)
{
    /// <summary>The operators and the result kind each limits the search to.</summary>
    public static IReadOnlyDictionary<string, string> KindOperators { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["s"] = SearchHit.Site, ["site"] = SearchHit.Site,
        ["u"] = SearchHit.Unit, ["unit"] = SearchHit.Unit,
        ["t"] = SearchHit.Test, ["test"] = SearchHit.Test,
        ["m"] = SearchHit.Message, ["msg"] = SearchHit.Message,
        ["d"] = SearchHit.Document, ["doc"] = SearchHit.Document
    };

    /// <summary>The operator that searches the archived sites (Q75) instead of those in use.</summary>
    public const string ArchivedOperator = "archived";

    /// <summary>True when the query is for the records of archived sites.</summary>
    public bool Archived { get; init; }

    /// <summary>The operator that limits the results to one site's records.</summary>
    public const string InOperator = "in";

    /// <summary>The help line the search box shows: every operator in one sentence.</summary>
    public const string Help = "Narrow the search: s: sites, u: units, t: tests, m: messages, d: documents, in:<site> one site, archived: archived sites (for example u: in:north ct).";

    /// <summary>True when the query used an operator (the Actions group is then left out).</summary>
    public bool HasOperators => Kinds.Count > 0 || SiteWords.Count > 0 || Archived;

    /// <summary>True when results of <paramref name="kind"/> may be listed.</summary>
    public bool Allows(string kind) => Kinds.Count == 0 || Kinds.Contains(kind);

    /// <summary>The words that are not operators, joined again (for the document and action searches).</summary>
    public string Text => string.Join(' ', Words);

    /// <summary>True when there is nothing to search for (no word and no operator).</summary>
    public bool IsEmpty => Words.Count == 0 && !HasOperators;

    /// <summary>Reads the operators out of <paramref name="text"/> (lower case; unknown "x:" words stay ordinary words).</summary>
    public static SearchQuery Parse(string? text)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        var siteWords = new List<string>();
        var words = new List<string>();
        var archived = false;
        foreach (var token in GlobalSearch.Words(text))
        {
            var colon = token.IndexOf(':');
            if (colon <= 0)
            {
                words.Add(token);
                continue;
            }

            var name = token[..colon];
            var rest = token[(colon + 1)..];
            if (name == ArchivedOperator)
            {
                archived = true;
                if (rest.Length > 0) words.Add(rest);
                continue;
            }

            if (name == InOperator)
            {
                if (rest.Length > 0) siteWords.Add(rest);
                continue;
            }

            if (KindOperators.TryGetValue(name, out var kind))
            {
                kinds.Add(kind);
                if (rest.Length > 0) words.Add(rest);
                continue;
            }

            words.Add(token);   // a time ("08:30"), a link or a word with a colon
        }

        return new SearchQuery(kinds, siteWords, words) { Archived = archived };
    }
}
