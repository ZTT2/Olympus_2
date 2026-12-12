using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Reporting;

/// <summary>One shared text (RPT.07, glossary: shared text): a named paragraph with report tokens, placed in templates by a Shared Text block.</summary>
public sealed record ReportSnippet(int? Id, string Name, string Text, DateTime? ModifiedDate = null, string? ModifiedBy = null);

/// <summary>
/// The practice's shared texts (RPT.07; table <c>ReportSnippets</c>, synced, administrator-only like the templates): paragraphs such as
/// a scope statement or a regulator reference, stored once and placed in many templates by a Shared Text block (<c>snippet</c>).
/// The text uses the same tokens as every report text and letter (<c>{name}</c>, optional <c>[[…]]</c>). A draft shows the shared
/// text as it is now; publishing a version copies the text into the block (<see cref="Freeze"/>), so a signed report never changes
/// when the shared text is edited later, and a new draft takes the live text again (<see cref="Thaw"/>).
/// </summary>
public static class ReportSnippets
{
    /// <summary>The audit trail's name for a shared text.</summary>
    public const string AuditEntity = "ReportSnippet";

    /// <summary>The block property a published version keeps the frozen text in.</summary>
    public const string FrozenTextProperty = "publishedText";

    public static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS ReportSnippets (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL UNIQUE COLLATE NOCASE,
                                   Text  TEXT NOT NULL,
                                   ModifiedDate  TEXT,
                                   ModifiedBy  TEXT);
                               """);
    }

    private static ReportSnippet Read(SqliteDataReader r) => new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.Date(3), r.Str(4));

    /// <summary>Every shared text by name; empty when the table does not exist yet.</summary>
    public static List<ReportSnippet> List()
    {
        try
        {
            return Db.Query("SELECT ID, Name, Text, ModifiedDate, ModifiedBy FROM ReportSnippets ORDER BY Name COLLATE NOCASE", Read);
        }
        catch (SqliteException)
        {
            return new List<ReportSnippet>();
        }
    }

    /// <summary>The shared texts by name (case ignored), for the report context.</summary>
    public static IReadOnlyDictionary<string, string> TextsByName() =>
        List().GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Text, StringComparer.OrdinalIgnoreCase);

    /// <summary>Null when the shared text can be saved; otherwise the problem as one sentence.</summary>
    public static string? Problem(ReportSnippet snippet, IEnumerable<ReportSnippet> existing)
    {
        if (string.IsNullOrWhiteSpace(snippet.Name)) return "A shared text needs a name.";
        if (string.IsNullOrWhiteSpace(snippet.Text)) return "A shared text needs some text.";
        if (existing.Any(s => s.Id != snippet.Id && string.Equals(s.Name.Trim(), snippet.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            return $"There is already a shared text named \"{snippet.Name.Trim()}\".";
        var unknown = ReportTokenNames.UnknownTokens(snippet.Text);
        return unknown.Count > 0
            ? $"Unknown token {{{unknown[0].Token}}}" + (unknown[0].Suggestion is { } s ? $"; did you mean {{{s}}}?" : ".")
            : null;
    }

    /// <summary>Adds or changes a shared text (administrators only, audited). Returns it with its id.</summary>
    public static ReportSnippet Save(ReportSnippet snippet)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change shared texts.");
        if (Problem(snippet, List()) is { } problem) throw new InvalidOperationException(problem);
        var name = snippet.Name.Trim();
        var text = snippet.Text.Trim();
        var now = DateTime.UtcNow;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        int id;
        if (snippet.Id is { } existing)
        {
            Db.Execute(transaction, "UPDATE ReportSnippets SET Name = $n, Text = $t, ModifiedDate = $d, ModifiedBy = $b WHERE ID = $id",
                ("$n", name), ("$t", text), ("$d", now.ToString("o", CultureInfo.InvariantCulture)), ("$b", AuditTrail.CurrentUserName), ("$id", existing));
            id = existing;
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), "Updated", newValue: name);
        }
        else
        {
            id = (int)Db.Insert(transaction, "INSERT INTO ReportSnippets (Name, Text, ModifiedDate, ModifiedBy) VALUES ($n, $t, $d, $b)",
                ("$n", name), ("$t", text), ("$d", now.ToString("o", CultureInfo.InvariantCulture)), ("$b", AuditTrail.CurrentUserName));
            AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), "Created", newValue: name);
        }

        transaction.Commit();
        return snippet with { Id = id, Name = name, Text = text, ModifiedDate = now, ModifiedBy = AuditTrail.CurrentUserName };
    }

    /// <summary>Deletes a shared text (administrators only, audited). Blocks that name it print nothing until it is set again.</summary>
    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change shared texts.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM ReportSnippets WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, AuditEntity, id.ToString(CultureInfo.InvariantCulture), "Deleted");
        transaction.Commit();
    }

    /// <summary>
    /// How many template layouts name each shared text ("used in 4 templates"), counting each template once: its draft or newest
    /// version. <paramref name="layouts"/> are (template id, layout) pairs.
    /// </summary>
    public static IReadOnlyDictionary<string, int> UseCounts(IEnumerable<(int TemplateId, ReportLayout Layout)> layouts)
    {
        var counts = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (templateId, layout) in layouts)
            foreach (var name in NamesIn(layout))
            {
                if (!counts.TryGetValue(name, out var set)) counts[name] = set = new HashSet<int>();
                set.Add(templateId);
            }

        return counts.ToDictionary(p => p.Key, p => p.Value.Count, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The shared text names the layout's Shared Text blocks name (columns included).</summary>
    public static IEnumerable<string> NamesIn(ReportLayout layout) =>
        Blocks(layout).Where(b => b.Type == "snippet").Select(b => b.Str("snippet")).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim());

    /// <summary>A copy of the layout whose Shared Text blocks hold the text they show now (publishing): a block whose shared text is missing keeps what it had.</summary>
    public static ReportLayout Freeze(ReportLayout layout, IReadOnlyDictionary<string, string> texts)
    {
        var copy = LayoutJson.Read(LayoutJson.Write(layout)).Layout ?? layout;
        foreach (var block in Blocks(copy).Where(b => b.Type == "snippet"))
            if (block.Str("snippet") is { } name && texts.TryGetValue(name.Trim(), out var text))
                block.Props[FrozenTextProperty] = text;
        return copy;
    }

    /// <summary>A copy of the layout without frozen texts, so a new draft shows the shared texts as they are now.</summary>
    public static ReportLayout Thaw(ReportLayout layout)
    {
        var copy = LayoutJson.Read(LayoutJson.Write(layout)).Layout ?? layout;
        foreach (var block in Blocks(copy).Where(b => b.Type == "snippet")) block.Props.Remove(FrozenTextProperty);
        return copy;
    }

    private static IEnumerable<ReportBlock> Blocks(ReportLayout layout)
    {
        IEnumerable<ReportBlock> Walk(IEnumerable<ReportBlock> blocks)
        {
            foreach (var block in blocks)
            {
                yield return block;
                if (block.Children is null) continue;
                foreach (var child in block.Children.SelectMany(Walk)) yield return child;
            }
        }

        return Walk(layout.Header).Concat(Walk(layout.Body)).Concat(Walk(layout.Footer));
    }
}
