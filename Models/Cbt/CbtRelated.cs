using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Cbt;

/// <summary>A staff choice about one related item: pinned (always listed first) or hidden (never suggested).</summary>
public sealed record CbtRelatedChoice(int NodeId, int RelatedId, string Kind)
{
    public const string Pin = "Pin";
    public const string Hide = "Hide";
}

/// <summary>
/// Related items under a CBT item (CBT.14; glossary: Related items): up to <see cref="MaxShown"/> content blocks found by shared words
/// in their titles and text, with a bonus for the same section; staff pin a suggestion (it stays first) or hide one (table
/// <c>CbtRelatedLinks</c>, synced, staff only, audited under <see cref="CbtLibrary.Entity"/>). The suggestion is pure and runs on the
/// index the page already builds for its search.
/// </summary>
public static class CbtRelated
{
    public const int MaxShown = 4;

    /// <summary>Words too common to relate two items.</summary>
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "this", "that", "are", "was", "were", "you", "your", "can", "not", "but", "all", "any",
        "how", "what", "when", "why", "who", "use", "used", "using", "into", "about", "has", "have", "its", "our", "out", "per", "one",
        "two", "more", "less", "than", "then", "there", "their", "them", "they", "will", "should", "must", "may", "also", "each",
        "page", "text", "video", "picture", "file", "link", "section", "item", "items", "see", "note", "notes"
    };

    public static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtRelatedLinks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   NodeID  INTEGER NOT NULL,
                                   RelatedID  INTEGER NOT NULL,
                                   Kind  TEXT NOT NULL);
                               CREATE INDEX IF NOT EXISTS IX_CbtRelatedLinks_Node ON CbtRelatedLinks(NodeID);
                               """);

    /// <summary>The significant words of a text (lower case, three letters or more, no common words).</summary>
    public static HashSet<string> Words(string? text) =>
        (text ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim().ToLowerInvariant()).Where(w => w.Length >= 3 && !Common.Contains(w) && !w.All(char.IsDigit))
            .ToHashSet(StringComparer.Ordinal);

    private static readonly char[] Separators = " \t\r\n.,;:!?()[]{}\"'`*_#=+-/\\|<>~@$%^&".ToCharArray();

    /// <summary>
    /// The related items of <paramref name="node"/> (pure): pinned ones first (in the order pinned), then the content blocks on pages
    /// with the most shared words (a title word counts twice, the same section adds one), never hidden ones, the item itself, its
    /// addenda or attached files. At most <see cref="MaxShown"/>, and none that share fewer than two words unless pinned.
    /// </summary>
    public static List<CbtNode> Find(IReadOnlyList<CbtNode> all, CbtNode node, IReadOnlyDictionary<int, string> index,
        IEnumerable<CbtRelatedChoice> choices, int max = MaxShown)
    {
        var byId = all.ToDictionary(n => n.Id);
        var mine = choices.Where(c => c.NodeId == node.Id).ToList();
        var hidden = mine.Where(c => c.Kind == CbtRelatedChoice.Hide).Select(c => c.RelatedId).ToHashSet();
        var pinned = mine.Where(c => c.Kind == CbtRelatedChoice.Pin).Select(c => c.RelatedId)
            .Where(id => id != node.Id && byId.ContainsKey(id) && !hidden.Contains(id)).Distinct().Select(id => byId[id]).ToList();
        if (pinned.Count >= max) return pinned.Take(max).ToList();

        var titleWords = Words(node.Title);
        var words = Words(index.GetValueOrDefault(node.Id) ?? node.Title);
        words.UnionWith(titleWords);
        if (words.Count == 0) return pinned;
        bool OnPage(CbtNode n) => n.ParentId is null || (byId.TryGetValue(n.ParentId.Value, out var p) && p.IsSection);
        var scored = all
            .Where(n => n.Id != node.Id && CbtKinds.IsBlock(n.Kind) && OnPage(n) && !hidden.Contains(n.Id) && pinned.All(p => p.Id != n.Id)
                        && n.ParentId != node.Id)
            .Select(n =>
            {
                var theirs = Words(index.GetValueOrDefault(n.Id) ?? n.Title);
                var theirTitle = Words(n.Title);
                var shared = words.Count(theirs.Contains);
                var score = shared + titleWords.Count(theirTitle.Contains) + (n.ParentId == node.ParentId ? 1 : 0);
                return (Node: n, Shared: shared, Score: score);
            })
            .Where(s => s.Shared >= 2)
            .OrderByDescending(s => s.Score).ThenBy(s => s.Node.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => s.Node);
        return pinned.Concat(scored).Take(max).ToList();
    }

    /// <summary>Every pin and hide choice (one read per page load); none when there is no table yet.</summary>
    public static List<CbtRelatedChoice> AllChoices()
    {
        try
        {
            return Db.Query("SELECT NodeID, RelatedID, Kind FROM CbtRelatedLinks ORDER BY ID",
                r => new CbtRelatedChoice(r.GetInt32(0), r.GetInt32(1), r.Str(2) ?? CbtRelatedChoice.Pin));
        }
        catch (SqliteException)
        {
            return new List<CbtRelatedChoice>();
        }
    }

    /// <summary>
    /// Pins or hides <paramref name="relatedId"/> under <paramref name="nodeId"/> (null <paramref name="kind"/> clears the choice:
    /// it is suggested again only if its words match). Administrators and physicists.
    /// </summary>
    public static void Choose(int nodeId, int relatedId, string? kind)
    {
        ClientAccess.EnsureCanEdit();
        if (kind is not (null or CbtRelatedChoice.Pin or CbtRelatedChoice.Hide)) throw new ArgumentException("Unknown related-item choice.");
        // The title names the related item in the audit trail on every computer (a local ID differs from one computer to the next).
        var title = CbtLibrary.Get(relatedId)?.Title ?? "an item no longer in the library";
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        // One row per pair (its natural key on the sync service, D321): a change of kind updates the row there is, so a pin turned
        // into a hide is never a second row the service refuses as a duplicate.
        var existing = Db.Query(tx, "SELECT ID FROM CbtRelatedLinks WHERE NodeID = $node AND RelatedID = $related ORDER BY ID",
            r => r.GetInt64(0), ("$node", nodeId), ("$related", relatedId));
        if (kind is null)
            Db.Execute(tx, "DELETE FROM CbtRelatedLinks WHERE NodeID = $node AND RelatedID = $related", ("$node", nodeId), ("$related", relatedId));
        else if (existing.Count == 0)
            Db.Insert(tx, "INSERT INTO CbtRelatedLinks (NodeID, RelatedID, Kind) VALUES ($node, $related, $kind)",
                ("$node", nodeId), ("$related", relatedId), ("$kind", kind));
        else
        {
            Db.Execute(tx, "UPDATE CbtRelatedLinks SET Kind = $kind WHERE ID = $id AND Kind IS NOT $kind", ("$kind", kind), ("$id", existing[0]));
            foreach (var extra in existing.Skip(1)) Db.Execute(tx, "DELETE FROM CbtRelatedLinks WHERE ID = $id", ("$id", extra));
        }
        AuditTrail.Record(tx, CbtLibrary.Entity, nodeId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "Related",
            null, $"{kind ?? "Cleared"} related item \"{title}\"");
        tx.Commit();
    }

    /// <summary>Deletes the choices of and about an item inside the caller's delete.</summary>
    internal static void DeleteFor(SqliteTransaction transaction, int nodeId) =>
        Db.Execute(transaction, "DELETE FROM CbtRelatedLinks WHERE NodeID = $id OR RelatedID = $id", ("$id", nodeId));
}
