using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.Models.Documents;

/// <summary>The kinds of record that cite a document page (block #23). Free text, so a new kind needs no schema change.</summary>
public static class CitationOwnerKinds
{
    public const string SuiteTest = "SuiteTest";
    public const string TestLimit = "TestLimit";
    public const string ReportBlock = "ReportBlock";
    public const string QcProcedure = "QcProcedure";
    public const string Cbt = "Cbt";
}

/// <summary>
/// One place that uses a document (a stored citation, or a test whose Reference text names it): the kind of record, its stable key,
/// what to show ("CT Annual › Slice Thickness") and the page when known.
/// </summary>
public sealed record DocumentUse(string OwnerKind, string OwnerKey, string OwnerLabel, int? Page, bool Stored)
{
    public string PageText => Page is { } p ? $"p. {p.ToString(CultureInfo.InvariantCulture)}" : "";
}

/// <summary>
/// Document citations (shared block #23, RES.10 and RES.18): records cite a document page and the document's Used by list finds them.
/// <list type="bullet">
/// <item><see cref="Cite"/> / <see cref="Uncite"/> / <see cref="Of"/>: the stored citations of a record, by owner kind and key.</item>
/// <item><see cref="UsedBy"/>: every stored citation of a document plus the test-suite tests whose Reference text names it.</item>
/// </list>
/// Staff only: writes go through <see cref="ClientAccess.EnsureCanEdit"/>.
/// </summary>
public static class DocumentCitations
{
    /// <summary>Records that the owner cites the referenced page; replaces the owner's citation of the same document.</summary>
    public static void Cite(string ownerKind, string ownerKey, string? ownerLabel, DocumentReference reference)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var resourceId = ResourceIdOf(transaction, reference.ResourceUid)
                         ?? throw new InvalidOperationException("The document is no longer in Resources.");
        Db.Execute(transaction, "DELETE FROM DocumentCitations WHERE OwnerKind = $k AND OwnerKey = $o AND ResourceID = $r",
            ("$k", ownerKind), ("$o", ownerKey), ("$r", resourceId));
        Db.Insert(transaction, """
                               INSERT INTO DocumentCitations (ResourceID, Page, OwnerKind, OwnerKey, OwnerLabel, CreatedAt)
                               VALUES ($r, $page, $k, $o, $label, $at)
                               """,
            ("$r", resourceId), ("$page", reference.Page), ("$k", ownerKind), ("$o", ownerKey), ("$label", ownerLabel.NullIfBlank()),
            ("$at", DateTime.UtcNow));
        transaction.Commit();
    }

    /// <summary>Removes the owner's citations (all of them, or only those of one document).</summary>
    public static void Uncite(string ownerKind, string ownerKey, DocumentReference? only = null)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var resourceId = only is null ? null : ResourceIdOf(transaction, only.ResourceUid);
        Db.Execute(transaction,
            "DELETE FROM DocumentCitations WHERE OwnerKind = $k AND OwnerKey = $o" + (resourceId is null ? "" : " AND ResourceID = $r"),
            ("$k", ownerKind), ("$o", ownerKey), ("$r", resourceId));
        transaction.Commit();
    }

    /// <summary>The references the owner cites, oldest first.</summary>
    public static List<DocumentReference> Of(string ownerKind, string ownerKey) =>
        Db.Query("""
                 SELECT r.Uid, c.Page FROM DocumentCitations c JOIN Resources r ON r.ID = c.ResourceID
                 WHERE c.OwnerKind = $k AND c.OwnerKey = $o AND r.Uid IS NOT NULL ORDER BY c.ID
                 """,
            reader => new DocumentReference(reader.GetString(0), reader.Int(1)), ("$k", ownerKind), ("$o", ownerKey));

    /// <summary>
    /// Everything that uses the document: stored citations, then each test of a published (or, without one, draft) test suite whose
    /// Reference text names the document (RES.18). Sorted by label.
    /// </summary>
    public static List<DocumentUse> UsedBy(ResourceItem document)
    {
        if (document.Id is not { } id) return new List<DocumentUse>();
        var uses = Db.Query("SELECT OwnerKind, OwnerKey, OwnerLabel, Page FROM DocumentCitations WHERE ResourceID = $id ORDER BY ID",
            reader => new DocumentUse(reader.GetString(0), reader.GetString(1), reader.Str(2) ?? reader.GetString(1), reader.Int(3), true),
            ("$id", id));

        foreach (var (key, label, reference) in SuiteTestReferences())
        {
            if (uses.Any(u => u.OwnerKind == CitationOwnerKinds.SuiteTest && u.OwnerKey == key)) continue;
            if (Matches(document, reference) is { } match) uses.Add(new DocumentUse(CitationOwnerKinds.SuiteTest, key, label, match.Page, false));
        }
        return uses.OrderBy(u => u.OwnerLabel, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>How many places use each document, by resource ID (the Library's "Used by" counts).</summary>
    public static Dictionary<int, int> CountsByDocument(IReadOnlyList<ResourceItem> documents)
    {
        var counts = Db.Query("SELECT ResourceID, COUNT(*) FROM DocumentCitations GROUP BY ResourceID",
                reader => (Id: reader.GetInt32(0), Count: reader.GetInt32(1)))
            .ToDictionary(x => x.Id, x => x.Count);
        foreach (var (_, _, reference) in SuiteTestReferences())
            foreach (var document in documents)
                if (document.Id is { } id && Matches(document, reference) is not null)
                    counts[id] = counts.GetValueOrDefault(id) + 1;
        return counts;
    }

    /// <summary>
    /// Whether a free-text reference ("ACR CT Manual p. 14", "AAPM Report 233 §4.2", or a <c>doc:</c> token) names the document; the
    /// page is read from "p. 14" / "page 14" when present. The document's title, or the part before a colon or dash, must appear whole.
    /// </summary>
    public static DocumentReference? Matches(ResourceItem document, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(document.Uid)) return null;
        if (DocumentReference.Parse(reference) is { } token)
            return string.Equals(token.ResourceUid, document.Uid, StringComparison.OrdinalIgnoreCase) ? token : null;

        var text = Normalise(reference);
        var named = TitleKeys(document.Title).Any(key => key.Length >= MinKeyLength &&
                                                         Regex.IsMatch(text, $@"(^|\W){Regex.Escape(key)}($|\W)"));
        return named ? new DocumentReference(document.Uid, PageIn(reference)) : null;
    }

    private const int MinKeyLength = 6;

    /// <summary>The title, and its short name before a colon or dash ("AAPM Report 233: Performance…" gives "aapm report 233").</summary>
    internal static IEnumerable<string> TitleKeys(string? title)
    {
        var full = Normalise(title);
        if (full.Length == 0) yield break;
        yield return full;
        var cut = full.IndexOfAny([':', '–', '—', '(']);
        if (cut > 0) yield return full[..cut].Trim();
    }

    private static string Normalise(string? text) => Regex.Replace((text ?? string.Empty).ToLowerInvariant(), @"\s+", " ").Trim();

    private static int? PageIn(string text) =>
        Regex.Match(text, @"\b(?:p\.?|pp\.?|page)\s*(\d{1,4})\b", RegexOptions.IgnoreCase) is { Success: true } m &&
        int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var page) && page > 0
            ? page
            : null;

    /// <summary>Each test with Reference text, in the latest published version of each suite (the draft when none is published).</summary>
    private static List<(string Key, string Label, string Reference)> SuiteTestReferences()
    {
        var found = new List<(string, string, string)>();
        List<TestSuite> suites;
        try { suites = SuiteManager.GetSuites(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { return found; }   // a database without the test-suite tables

        foreach (var suite in suites)
        {
            var version = SuiteManager.GetLatestPublished(suite.Id) ?? SuiteManager.GetDraft(suite.Id);
            if (version is null) continue;
            SuiteDefinition definition;
            try { definition = SuiteDefinition.FromJson(version.Definition); }
            catch (System.Text.Json.JsonException) { continue; }
            foreach (var test in definition.Tests.Where(t => !string.IsNullOrWhiteSpace(t.Reference)))
                found.Add(($"{suite.Id}/{test.Id}", $"{suite.Name} › {test.Name}", test.Reference!));
        }
        return found;
    }

    private static int? ResourceIdOf(Microsoft.Data.Sqlite.SqliteTransaction transaction, string uid) =>
        Db.QueryFirst(transaction, "SELECT ID FROM Resources WHERE Uid = $u", reader => (int?)reader.GetInt32(0), ("$u", uid));
}
