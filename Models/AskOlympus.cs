using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>A unit in the search index with the facts Ask Olympus filters on (SHL.20).</summary>
public sealed record AskUnit(SearchHit Hit, string? Modality, string? Make, string? Model);

/// <summary>
/// What an Ask Olympus question asks for, as the Equipment Manager's own filters: modality groups (<see cref="ModalityGroup"/>
/// names), register status words (<see cref="UnitStatusWord"/>), words of a site's name and a make. Empty lists mean "any".
/// <see cref="ReadByAi"/> says the Claude API read the question (the answer is then marked AI-made).
/// </summary>
public sealed record AskFilter(IReadOnlyList<string> Modalities, IReadOnlyList<string> Statuses, string? Site, string? Make, bool ReadByAi)
{
    /// <summary>True when nothing in the question was understood.</summary>
    public bool IsEmpty => Modalities.Count == 0 && Statuses.Count == 0 && string.IsNullOrWhiteSpace(Site) && string.IsNullOrWhiteSpace(Make);

    /// <summary>The filters in one line, for the user to check: "CT · Overdue · at North Clinic".</summary>
    public string Summary => string.Join(" · ", new[]
    {
        Modalities.Count == 0 ? null : string.Join(", ", Modalities),
        string.IsNullOrWhiteSpace(Make) ? null : Make,
        Statuses.Count == 0 ? null : string.Join(", ", Statuses),
        string.IsNullOrWhiteSpace(Site) ? null : "at " + Site
    }.Where(s => s is not null));
}

/// <summary>
/// Ask Olympus in the search box (SHL.20): a plain question ("which CT units are overdue at North Clinic?") is read into unit filters
/// and answered from the search index, so the answer holds only units the account may see. The rules here read the question without
/// AI; <c>Services/Assistant/AskOlympusReader</c> asks the Claude API first when a key is set. Only the filters come from the reader;
/// the list is always built here from the index. Pure.
/// </summary>
public static class AskOlympus
{
    /// <summary>The caption above the Ask row and the answer.</summary>
    public const string GroupCaption = "Ask Olympus";

    public const int DefaultLimit = 40;

    private static readonly string[] QuestionStarts =
        ["which", "what", "show", "list", "find", "how many", "are there", "any ", "where", "who", "give me", "do we", "does"];

    /// <summary>Words a user types for each modality group (lower case).</summary>
    private static readonly (string Word, string Group)[] ModalityWords =
    [
        ("ct", ModalityGroup.CT), ("cat scan", ModalityGroup.CT), ("computed tomography", ModalityGroup.CT),
        ("mri", ModalityGroup.MRI), ("mr", ModalityGroup.MRI), ("magnetic resonance", ModalityGroup.MRI),
        ("x-ray", ModalityGroup.XRay), ("xray", ModalityGroup.XRay), ("x ray", ModalityGroup.XRay), ("radiography", ModalityGroup.XRay),
        ("radiographic", ModalityGroup.XRay), ("portable", ModalityGroup.XRay),
        ("fluoro", ModalityGroup.Fluoroscopy), ("fluoroscopy", ModalityGroup.Fluoroscopy), ("c-arm", ModalityGroup.Fluoroscopy),
        ("c-arms", ModalityGroup.Fluoroscopy), ("c arm", ModalityGroup.Fluoroscopy), ("cath lab", ModalityGroup.Fluoroscopy),
        ("mammo", ModalityGroup.Mammography), ("mammography", ModalityGroup.Mammography), ("mammogram", ModalityGroup.Mammography),
        ("stereotactic", ModalityGroup.Mammography),
        ("ultrasound", ModalityGroup.Ultrasound), ("sonography", ModalityGroup.Ultrasound),
        ("nuclear", ModalityGroup.NuclearMedicine), ("nm", ModalityGroup.NuclearMedicine), ("pet", ModalityGroup.NuclearMedicine),
        ("gamma camera", ModalityGroup.NuclearMedicine), ("spect", ModalityGroup.NuclearMedicine),
        ("dental", ModalityGroup.Dental), ("panoramic", ModalityGroup.Dental), ("pano", ModalityGroup.Dental), ("cbct", ModalityGroup.Dental),
        ("intraoral", ModalityGroup.Dental),
        ("dexa", ModalityGroup.BoneDensitometry), ("dxa", ModalityGroup.BoneDensitometry), ("bone density", ModalityGroup.BoneDensitometry),
        ("bone densitometry", ModalityGroup.BoneDensitometry)
    ];

    /// <summary>Phrases for each status word, longest first so "never tested" wins over "tested".</summary>
    private static readonly (string Phrase, string Status)[] StatusPhrases =
    [
        ("out of service", UnitStatusWord.OutOfService), ("not in service", UnitStatusWord.OutOfService),
        ("never tested", UnitStatusWord.NeverTested), ("never been tested", UnitStatusWord.NeverTested), ("untested", UnitStatusWord.NeverTested),
        ("not scheduled", UnitStatusWord.NotScheduled), ("no schedule", UnitStatusWord.NotScheduled),
        ("past due", UnitStatusWord.Overdue), ("overdue", UnitStatusWord.Overdue), ("over due", UnitStatusWord.Overdue), ("late", UnitStatusWord.Overdue),
        ("due soon", UnitStatusWord.DueSoon), ("coming due", UnitStatusWord.DueSoon), ("due this month", UnitStatusWord.DueSoon),
        ("due next month", UnitStatusWord.DueSoon), ("upcoming", UnitStatusWord.DueSoon), ("due shortly", UnitStatusWord.DueSoon),
        ("up to date", UnitStatusWord.Current), ("up-to-date", UnitStatusWord.Current), ("current", UnitStatusWord.Current),
        ("in date", UnitStatusWord.Current),
        ("retired", UnitStatusWord.Retired), ("decommissioned", UnitStatusWord.Retired)
    ];

    private static readonly HashSet<string> SiteStopWords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "site", "sites", "clinic's", "our", "my", "units", "unit", "now", "today", "please", "this", "month", "week", "year"
    };

    /// <summary>
    /// True when the text reads like a question to Olympus rather than search words: it starts with "?" (with text after it),
    /// ends with "?", or starts with a question word ("which", "show", "how many", …) and has three words or more.
    /// A query with search operators is never a question unless prefixed with "?".
    /// </summary>
    public static bool LooksLikeQuestion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.StartsWith('?')) return t[1..].Trim().Length > 1;
        if (SearchQuery.Parse(t).HasOperators) return false;
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        if (words < 3) return false;
        if (t.EndsWith('?')) return true;
        var lower = t.ToLowerInvariant();
        return QuestionStarts.Any(s => lower.StartsWith(s.EndsWith(' ') ? s : s + " ", StringComparison.Ordinal));
    }

    /// <summary>Removes a leading "?" prefix and surrounding whitespace from an Ask Olympus question.</summary>
    public static string StripPrefix(string? question)
    {
        var t = (question ?? "").Trim();
        return t.StartsWith('?') ? t[1..].Trim() : t;
    }

    /// <summary>The row that asks: shown first in the results while a question is typed.</summary>
    public static SearchHit AskRow(string question, bool aiAvailable)
    {
        var clean = StripPrefix(question);
        return new(SearchHit.Ask, "Ask Olympus: " + clean,
            aiAvailable
                ? "Press Enter to list the units it asks for. The Claude API reads the question (only its words are sent)."
                : "Press Enter to list the units it asks for (read by rules, no AI).",
            0)
        {
            AskQuestion = clean,
            GroupHeader = GroupCaption
        };
    }

    /// <summary>Reads the question by rules (no AI): modality and status words, a site named in it, a make of a unit in the index.</summary>
    public static AskFilter ReadByRules(string question, SearchIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        var text = " " + Clean(StripPrefix(question)) + " ";
        var modalities = ModalityWords.Where(m => text.Contains(" " + m.Word + " ", StringComparison.Ordinal)).Select(m => m.Group).Distinct()
            .ToList();

        var statuses = new List<string>();
        var rest = text;
        foreach (var (phrase, status) in StatusPhrases)
        {
            if (!rest.Contains(" " + phrase + " ", StringComparison.Ordinal)) continue;
            rest = rest.Replace(" " + phrase + " ", " ", StringComparison.Ordinal);
            if (!statuses.Contains(status)) statuses.Add(status);
        }

        return new AskFilter(modalities, statuses, SiteIn(text, index), MakeIn(text, index), false);
    }

    /// <summary>The site the question names: a site's whole name or shortcode in it, else the words after "at", "in" or "for".</summary>
    private static string? SiteIn(string text, SearchIndex index)
    {
        var sites = index.Entries.Where(e => e.Hit.Kind == SearchHit.Site && !e.Hit.Archived).ToList();
        var named = sites
            .Select(e => (e.Hit.Title, Name: Clean(e.Hit.Title), Short: e.Fields.Length > 1 ? e.Fields[1] : ""))
            .Where(s => s.Name.Length > 0 && text.Contains(" " + s.Name + " ", StringComparison.Ordinal) ||
                        s.Short.Length > 1 && text.Contains(" " + s.Short + " ", StringComparison.Ordinal))
            .OrderByDescending(s => s.Name.Length)
            .FirstOrDefault();
        if (named.Title is not null) return named.Title;

        foreach (var preposition in new[] { " at ", " in ", " for " })
        {
            var at = text.LastIndexOf(preposition, StringComparison.Ordinal);
            if (at < 0) continue;
            var words = text[(at + preposition.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !SiteStopWords.Contains(w)).ToList();
            // "at north are overdue": the longest run of words after the preposition that names a site.
            for (var take = words.Count; take > 0; take--)
            {
                var run = words.Take(take).ToList();
                if (GlobalSearch.SitesMatching(index, run) is not { Count: > 0 } ids) continue;
                return ids.Count == 1 ? sites.First(e => e.Hit.Id == ids.First()).Hit.Title : string.Join(' ', run);
            }
        }
        return null;
    }

    /// <summary>A make of a unit in the index that the question names as a whole word ("Siemens", "GE").</summary>
    private static string? MakeIn(string text, SearchIndex index) =>
        index.Units.Select(u => u.Make).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(m => text.Contains(" " + Clean(m) + " ", StringComparison.Ordinal))
            .OrderByDescending(m => m!.Length)
            .FirstOrDefault();

    /// <summary>
    /// The units of the index that pass every filter, most urgent status first. The first carries the caption with the filters read
    /// (and "AI-made: check the filters" when the Claude API read them). No unit: one Ask row that says so (it opens nothing).
    /// </summary>
    public static List<SearchHit> Answer(SearchIndex index, AskFilter filter, string? note = null, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(filter);
        var by = filter.ReadByAi ? "AI-made (Claude): check the filters" : "read by rules";
        if (filter.IsEmpty)
            return [Info("Olympus could not read this question", "Name a modality, a status (overdue, due soon) or a site, for example: CT units overdue at North Clinic.", note)];

        List<string> siteWords = string.IsNullOrWhiteSpace(filter.Site) ? [] : GlobalSearch.Words(Clean(filter.Site)).ToList();
        HashSet<int>? sites = siteWords.Count == 0 ? null : GlobalSearch.SitesMatching(index, siteWords) ?? new HashSet<int>();
        var make = filter.Make?.Trim();
        var hits = index.Units
            .Where(u => filter.Modalities.Count == 0 || ModalityGroup.ForModality(u.Modality) is { } g && filter.Modalities.Contains(g.Name))
            .Where(u => filter.Statuses.Count == 0 || u.Hit.Status is { } s && filter.Statuses.Contains(s))
            .Where(u => sites is null || u.Hit.SiteId is { } id && sites.Contains(id))
            .Where(u => string.IsNullOrEmpty(make) || (u.Make ?? "").Contains(make, StringComparison.OrdinalIgnoreCase) ||
                        (u.Model ?? "").Contains(make, StringComparison.OrdinalIgnoreCase))
            .OrderBy(u => UnitStatusWord.Rank(u.Hit.Status)).ThenBy(u => u.Hit.Subtitle, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(u => u.Hit.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => u.Hit with { GroupHeader = null })
            .ToList();
        if (hits.Count == 0) return [Info("No units match", $"{filter.Summary} · {by}", note)];

        var count = hits.Count;
        var shown = hits.Take(Math.Max(1, limit)).ToList();
        var units = count == 1 ? "1 unit" : count.ToString(CultureInfo.InvariantCulture) + " units";
        shown[0] = shown[0] with { GroupHeader = $"{GroupCaption} · {units} · {filter.Summary} · {by}{(note is null ? "" : " · " + note)}" };
        return shown;
    }

    private static SearchHit Info(string title, string subtitle, string? note) =>
        new(SearchHit.Ask, title, note is null ? subtitle : subtitle + " · " + note, 0) { GroupHeader = GroupCaption };

    /// <summary>The instructions sent to the Claude API with the question: the allowed values and the JSON to answer with.</summary>
    public static string ClaudeInstructions =>
        "You turn a question about a medical physics practice's imaging equipment into search filters. Answer with one JSON object only: " +
        "{\"modalities\": [...], \"statuses\": [...], \"site\": words of the site name or null, \"make\": manufacturer or null}. " +
        "modalities may hold only: " + string.Join(", ", ModalityGroup.Names) + ". statuses may hold only: " +
        string.Join(", ", UnitStatusWord.All) + ". Use empty lists and null for what the question does not ask.";

    /// <summary>Reads the Claude API's JSON answer into a filter; values outside the allowed lists are dropped. Null when unreadable.</summary>
    public static AskFilter? ParseClaude(JsonNode? answer)
    {
        if (answer is not JsonObject o) return null;
        static List<string> Allowed(JsonNode? node, IEnumerable<string> allowed)
        {
            var list = allowed.ToList();
            return (node as JsonArray ?? [])
                .Select(n => n?.ToString())
                .Select(v => list.FirstOrDefault(a => string.Equals(a, v?.Trim(), StringComparison.OrdinalIgnoreCase)))
                .Where(v => v is not null).Select(v => v!).Distinct().ToList();
        }

        static string? Text(JsonNode? node) =>
            node is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

        return new AskFilter(Allowed(o["modalities"], ModalityGroup.Names), Allowed(o["statuses"], UnitStatusWord.All), Text(o["site"]),
            Text(o["make"]), true);
    }

    /// <summary>Lower case, punctuation (but "-" and "'") turned to spaces, single spaces.</summary>
    private static string Clean(string? text)
    {
        var chars = (text ?? "").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) || c is '-' or '\'' ? c : ' ').ToArray();
        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
