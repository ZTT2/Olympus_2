using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>One match from the global search: what it is, a line to show, and where it lives.</summary>
/// <param name="Id">The site, unit or test session id (by <paramref name="Kind"/>).</param>
public sealed record SearchHit(string Kind, string Title, string Subtitle, int Id, int? SiteId = null, int? UnitId = null)
{
    public const string Site = "Site";
    public const string Unit = "Unit";
    public const string Test = "Test";

    /// <summary>A site group (Q31, staff only): opens the Site Groups page on it.</summary>
    public const string SiteGroup = "Site group";

    /// <summary>A document whose text matches (<see cref="Olympus_2.Services.DocumentIndex"/>): <see cref="FilePath"/> is opened.</summary>
    public const string Document = "Document";

    /// <summary>The caption above the first document in the results.</summary>
    public const string DocumentsCaption = "Documents";

    /// <summary>A search action (<see cref="SearchActions"/>): <see cref="Action"/> says what it does.</summary>
    public const string ActionKind = "Action";

    /// <summary>What a search action does (null for a site, unit or test).</summary>
    public SearchAction? Action { get; init; }

    /// <summary>The group caption shown above this row ("Documents" or "Actions" on the first of its group), or null.</summary>
    public string? GroupHeader { get; init; }

    /// <summary>A document's file (null for anything else).</summary>
    public string? FilePath { get; init; }

    /// <summary>A document's text around the match (null for anything else).</summary>
    public string? Snippet { get; init; }

    /// <summary>A conversation of the Messages page whose subject or messages match (MSG.09): <see cref="ConversationKey"/> opens it.</summary>
    public const string Message = "Message";

    /// <summary>A conversation's Messages row key (null for anything else).</summary>
    public string? ConversationKey { get; init; }

    /// <summary>
    /// The result's state as a status pill (SHL.09): a unit's register word ("Overdue", "Current"), a test's outcome ("Pass", "Fail",
    /// "Draft"); null for anything else.
    /// </summary>
    public string? Status { get; init; }

    /// <summary>The pill's tone (<see cref="Testing.UnitStatusWord.Tone"/>: Ok, Warn, Bad, Info or Neutral).</summary>
    public string? StatusTone { get; init; }

    /// <summary>A unit's next due date ("Due 2027-01-04"), under its pill; null for anything else.</summary>
    public string? DueText { get; init; }

    /// <summary>A record of an archived site (Q75): only the archived: operator finds it.</summary>
    public bool Archived { get; init; }

    public bool HasStatus => Status is not null;
    public bool IsOkTone => StatusTone == Testing.UnitStatusWord.Tone.Ok;
    public bool IsWarnTone => StatusTone == Testing.UnitStatusWord.Tone.Warn;
    public bool IsBadTone => StatusTone == Testing.UnitStatusWord.Tone.Bad;
    public bool IsInfoTone => StatusTone == Testing.UnitStatusWord.Tone.Info;
    public bool IsNeutralTone => Status is not null && !IsOkTone && !IsWarnTone && !IsBadTone && !IsInfoTone;

    /// <summary>Ask Olympus (SHL.20): a plain question read into unit filters. The row that asks carries <see cref="AskQuestion"/>.</summary>
    public const string Ask = "Ask";

    /// <summary>A command from the app command palette (unified omnibox, &gt; prefix or plain match).</summary>
    public const string CommandKind = "Command";

    /// <summary>The <c>AppCommand.Id</c> of a command hit (null for anything else).</summary>
    public string? CommandId { get; init; }

    /// <summary>The question an Ask row reads when opened (null on an Ask row that only tells something).</summary>
    public string? AskQuestion { get; init; }

    public string Icon => Kind switch
    {
        Site => "Hospital", SiteGroup => "Building", Unit => "Monitor", ActionKind => "Play", CommandKind => "Zap", Ask => "Sparkles", Document => "FileText", Message => "MessagesSquare", _ => "ClipboardList"
    };
}

/// <summary>
/// What the search box searches: sites, units and tests the signed-in account may see, read once when the box is
/// used so each keystroke filters in memory instead of querying the database.
/// </summary>
public sealed class SearchIndex
{
    internal readonly List<(SearchHit Hit, string[] Fields)> Entries = new();

    /// <summary>Each unit's hit with the facts Ask Olympus filters on (SHL.20).</summary>
    internal readonly List<AskUnit> Units = new();
    public int Count => Entries.Count;
}

/// <summary>
/// Finds sites, units and tests from one box (Ctrl+K). Clients only see matches at their own sites, using the
/// same rule as the rest of the app. Matching is case-insensitive; every word typed must appear in one of a hit's
/// fields. Sites come first, then units, then tests (newest first).
/// </summary>
public static class GlobalSearch
{
    public const int DefaultLimit = 50;

    /// <summary>Reads everything the signed-in account may search.</summary>
    public static SearchIndex BuildIndex()
    {
        var index = new SearchIndex();
        var visible = ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);
        bool InSite(int? siteId) => visible is null || (siteId is { } id && visible.Contains(id));

        // Archived sites (Q75) are in the index for the archived: operator; nothing else finds them.
        var sites = EquipmentManager.GetAllSites().Where(s => InSite(s.SiteID)).ToList();
        var tags = Records.TagIndex.Read();   // Q70: a tag finds its sites and units; empty for a client
        var archived = sites.Where(s => s.IsArchived).Select(s => s.SiteID).ToHashSet();
        var siteNames = sites.Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
        foreach (var site in sites)
            index.Entries.Add((new SearchHit(SearchHit.Site, site.Name ?? "(unnamed site)",
                    string.Join(", ", new[] { site.FacilityName, site.City, site.State }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    site.SiteID ?? 0, site.SiteID) { Archived = site.IsArchived },
                new[] { site.Name, site.Shortcode, site.FacilityName, site.City, site.State }.Concat(tags.OfSite(site.SiteID)).Select(Norm).ToArray()));

        // The site groups come after the sites; none for a client or a trainee.
        var groups = visible is null && ClientAccess.CanEdit(GlobalConfig.currentUser) ? HealthSystemTree.Read() : HealthSystemTree.Empty;
        foreach (var group in groups.Nodes)
            index.Entries.Add((new SearchHit(SearchHit.SiteGroup, group.System.Name,
                    string.Join(" · ", new[] { group.System.Kind, group.Parent?.Path, groups.SitesBelow(group.System.Id).Count.Plural("site") }.Where(x => !string.IsNullOrWhiteSpace(x))), group.System.Id),
                new[] { group.System.Name, group.System.Kind, "site group" }.Select(Norm).ToArray()));

        var units = EquipmentManager.GetAllUnits().Where(u => InSite(u.SiteID)).ToList();
        var unitsById = new Dictionary<int, Units>();
        // Each unit's register status and next due date (SHL.09), from the same schedule as the register.
        var due = TestSchedule.GetSchedule(units.Where(u => !archived.Contains(u.SiteID)), sites, DateTime.Today).Where(d => d.Unit.id is not null)
            .GroupBy(d => d.Unit.id!.Value).ToDictionary(g => g.Key, g => g.First());
        foreach (var unit in units)
        {
            if (unit.id is { } id) unitsById[id] = unit;
            var siteName = unit.SiteID is { } s && siteNames.TryGetValue(s, out var n) ? n : null;
            var next = unit.id is { } uid ? due.GetValueOrDefault(uid) : null;
            var status = next is null ? ((string, string)?)null : UnitStatusWord.Of(unit, next);
            var unitHit = new SearchHit(SearchHit.Unit, $"{Units.MakeModelLabel(unit)} · {unit.Modality}",
                string.Join(" · ", new[] { siteName, Prefixed("S/N ", unit.SerialNumber), Prefixed("Room ", unit.Room) }
                    .Where(x => !string.IsNullOrWhiteSpace(x))),
                unit.id ?? 0, unit.SiteID, unit.id)
            {
                Archived = archived.Contains(unit.SiteID), Status = status?.Item1, StatusTone = status?.Item2,
                DueText = next?.NextDue is { } d && unit is { IsRetired: false, IsInService: true } ? "Due " + d.ToIsoDay() : null
            };
            index.Entries.Add((unitHit,
                new[] { unit.SerialNumber, unit.Make, unit.Model, unit.Room, unit.LocalID, unit.Modality, unit.Department, siteName }
                    .Concat(tags.OfUnit(unit.id, unit.SiteID)).Select(Norm).ToArray()));
            if (!unitHit.Archived) index.Units.Add(new AskUnit(unitHit, unit.Modality, unit.Make, unit.Model));
        }

        if (unitsById.Count > 0)
        {
            // One query for every session (not one per unit).
            var sessions = Db.Query("""
                                    SELECT ID, UnitID, TestDate, TestType, Physicist, Status, ProtocolName, OverallResult
                                    FROM TestSessions ORDER BY TestDate DESC, ID DESC
                                    """,
                r => (Id: r.Int(0) ?? 0, UnitId: r.Int(1) ?? 0, Date: r.Date(2), Type: r.Str(3), Physicist: r.Str(4),
                    Status: r.Str(5), Protocol: r.Str(6), Result: r.Str(7)));
            var canSeeDrafts = ClientAccess.CanEdit(GlobalConfig.currentUser) || GlobalConfig.currentUser is null;
            foreach (var s in sessions)
            {
                if (!unitsById.TryGetValue(s.UnitId, out var unit)) continue;
                if (!canSeeDrafts && s.Status != TestSession.Complete) continue;
                var date = s.Date?.ToIsoDay() ?? "";
                var outcome = TestOutcome(s.Status, s.Result);
                index.Entries.Add((new SearchHit(SearchHit.Test, $"{s.Type} · {date}",
                        $"{Units.MakeModelLabel(unit)} · S/N {unit.SerialNumber} · {s.Status}{(s.Result is null ? "" : " · " + s.Result)}",
                        s.Id, unit.SiteID, unit.id) { Archived = archived.Contains(unit.SiteID), Status = outcome.Word, StatusTone = outcome.Tone },
                    new[] { s.Type, date, s.Physicist, s.Status, s.Protocol, s.Result, unit.SerialNumber, unit.Make, unit.Model }
                        .Select(Norm).ToArray()));
            }
        }

        AddConversations(index, InSite, siteNames);
        return index;
    }

    /// <summary>
    /// Conversations of the Messages page (MSG.09), newest first, after the tests: the subject, the site and the words of every
    /// message. A client account gets only its own sites' conversations (the same rule as the page); trainees none.
    /// </summary>
    private static void AddConversations(SearchIndex index, Func<int?, bool> inSite, IReadOnlyDictionary<int, string?> siteNames)
    {
        if (GlobalConfig.currentUser is { IsTrainee: true }) return;
        using var connection = Db.Open();
        if (!Db.TableExists(connection, "Conversations") || !Db.TableExists(connection, "Messages")) return;
        var area = ClientAccess.AreaRowsOf(GlobalConfig.currentUser);   // Q77: a limited client's conversations and messages
        var bodies = Db.Query(connection, "SELECT ConversationID, Body, SentByName, SentDate, ID FROM Messages ORDER BY SentDate, ID",
                r => (Conversation: r.Int(0) ?? 0, Body: r.Str(1), By: r.Str(2), At: r.Date(3), Id: r.Int(4)))
            .Where(m => area is null || area.Shows(connection, "Messages", m.Id))
            .GroupBy(m => m.Conversation).ToDictionary(g => g.Key, g => g.ToList());
        var conversations = Db.Query(connection, "SELECT ID, CAST(SiteID AS INTEGER), Subject, Kind, RequestID, TestIssueID, StartedDate FROM Conversations WHERE " + LiveRecords.SiteId("SiteID"),
            r => (Id: r.Int(0) ?? 0, Site: r.Int(1), Subject: r.Str(2), Kind: r.Str(3), Request: r.Int(4), Issue: r.Int(5), Started: r.Date(6)));
        foreach (var c in conversations
                     .Where(c => inSite(c.Site) && (area is null || area.Shows(connection, "Conversations", c.Id)))
                     .Select(c => (c, Messages: bodies.TryGetValue(c.Id, out var list) ? list : []))
                     .OrderByDescending(x => x.Messages.LastOrDefault().At ?? x.c.Started))
        {
            var siteName = c.c.Site is { } s && siteNames.TryGetValue(s, out var n) ? n : null;
            var key = c.c.Request is { } r ? Messages.ConversationList.RequestKey(r)
                : c.c.Issue is { } i ? Messages.ConversationList.FollowUpKey(i)
                : Messages.ConversationList.MessageKey(c.c.Id);
            var last = c.Messages.LastOrDefault();
            var subtitle = string.Join(" · ", new[] { siteName, last.At?.ToIsoDay(), last.By }.Where(x => !string.IsNullOrWhiteSpace(x)));
            index.Entries.Add((new SearchHit(SearchHit.Message, c.c.Subject ?? "Conversation", subtitle, c.c.Id, c.c.Site) { ConversationKey = key },
                new[] { c.c.Subject, siteName }.Concat(c.Messages.Select(m => m.Body)).Concat(c.Messages.Select(m => m.By)).Select(Norm).ToArray()));
        }
    }

    /// <summary>
    /// Hits for the query from a prepared index. Search operators (SHL.08, <see cref="SearchQuery"/>) limit the kinds of result and the
    /// site: "u: in:north ct" lists the CT units at sites whose name or shortcode holds "north". An operator alone lists every result
    /// it allows.
    /// </summary>
    public static List<SearchHit> Find(SearchIndex index, string? query, int limit = DefaultLimit)
    {
        var q = SearchQuery.Parse(query);
        if (q.IsEmpty) return new List<SearchHit>();
        var sites = SitesMatching(index, q.SiteWords);
        return index.Entries
            .Where(e => e.Hit.Archived == q.Archived)
            .Where(e => q.Allows(e.Hit.Kind) && (sites is null || e.Hit.SiteId is { } site && sites.Contains(site)))
            .Where(e => q.Words.All(w => e.Fields.Any(f => f.Contains(w, StringComparison.Ordinal))))
            .Select(e => e.Hit)
            .Take(Math.Max(1, limit))
            .ToList();
    }

    /// <summary>The sites whose name, shortcode or facility holds every word of an in: operator; null when there is none.</summary>
    internal static HashSet<int>? SitesMatching(SearchIndex index, IReadOnlyList<string> siteWords)
    {
        if (siteWords.Count == 0) return null;
        return index.Entries
            .Where(e => e.Hit.Kind == SearchHit.Site && siteWords.All(w => e.Fields.Any(f => f.Contains(w, StringComparison.Ordinal))))
            .Select(e => e.Hit.Id)
            .ToHashSet();
    }

    /// <summary>
    /// The Documents group for a query with its operators read (SHL.08): none when the kinds asked for leave documents out; with in:
    /// only the documents of those sites. <paramref name="find"/> searches the document index (<c>DocumentIndex.Hits</c>).
    /// </summary>
    public static List<SearchHit> ScopedDocuments(SearchIndex? index, string? query, Func<string, List<SearchHit>> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        var q = SearchQuery.Parse(query);
        if (!q.HasOperators) return find(query ?? string.Empty);
        if (!q.Allows(SearchHit.Document) || q.Words.Count == 0) return new List<SearchHit>();
        var hits = find(q.Text);
        if (q.SiteWords.Count == 0) return hits;
        var sites = index is null ? new HashSet<int>() : SitesMatching(index, q.SiteWords)!;
        var kept = hits.Where(h => h.SiteId is { } site && sites.Contains(site)).Select(h => h with { GroupHeader = null }).ToList();
        if (kept.Count > 0) kept[0] = kept[0] with { GroupHeader = SearchHit.DocumentsCaption };
        return kept;
    }

    /// <summary>The Actions group for a query: none once an operator limits the search (SHL.08), else <see cref="SearchActions.Find"/>.</summary>
    public static List<SearchHit> ScopedActions(SearchIndex? index, string? query, User? user) =>
        SearchQuery.Parse(query).HasOperators ? new List<SearchHit>() : SearchActions.Find(index, query, user).ToList();

    /// <summary>The words of a test's outcome pill (SHL.09): Draft (Info), a failed result (Bad), a passed one (Ok), else the status.</summary>
    internal static (string Word, string Tone) TestOutcome(string? status, string? result)
    {
        if (status != TestSession.Complete) return (status ?? TestSession.Draft, UnitStatusWord.Tone.Info);
        if (string.IsNullOrWhiteSpace(result)) return (TestSession.Complete, UnitStatusWord.Tone.Neutral);
        var tone = result.Contains("fail", StringComparison.OrdinalIgnoreCase) ? UnitStatusWord.Tone.Bad
            : result.Contains("pass", StringComparison.OrdinalIgnoreCase) ? UnitStatusWord.Tone.Ok
            : UnitStatusWord.Tone.Neutral;
        return (result.Trim(), tone);
    }

    /// <summary>Reads the index and searches it (for one-off searches and tests).</summary>
    public static List<SearchHit> Find(string? query, int limit = DefaultLimit) => Find(BuildIndex(), query, limit);

    /// <summary>The query's words, lower case.</summary>
    internal static string[] Words(string? query) =>
        (query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(w => w.ToLowerInvariant()).ToArray();

    private static string Norm(string? s) => (s ?? string.Empty).ToLowerInvariant();
    private static string? Prefixed(string prefix, string? s) => string.IsNullOrWhiteSpace(s) ? null : prefix + s;
}
