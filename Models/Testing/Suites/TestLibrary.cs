using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>One saved suite test in the test library (a row of <c>TestLibrary</c>).</summary>
public sealed class LibraryEntry
{
    /// <summary>The row id.</summary>
    public int Id { get; set; }

    /// <summary>The name shown in the Test Library tab.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The modality the entry belongs to, or null when it fits any modality.</summary>
    public string? Modality { get; set; }

    /// <summary>The suite test, parsed from the stored definition (one test, schema as the suite definition).</summary>
    public SuiteTest Test { get; set; } = new();

    /// <summary>The input pages the test owns (S§7.2a); empty for a bare row.</summary>
    public List<SuitePage> Pages { get; set; } = new();

    /// <summary>When the entry was last saved or changed.</summary>
    public DateTime? ModifiedDate { get; set; }

    /// <summary>Who last saved or changed the entry.</summary>
    public string? ModifiedBy { get; set; }

    /// <summary>
    /// True for the placeholder of a row whose stored test can't be read (A08-17): <see cref="Test"/> is empty and the row
    /// can only be deleted, not opened, renamed or added to a suite.
    /// </summary>
    public bool IsUnreadable { get; init; }

    /// <summary>What the Test Library tab says under an unreadable entry; null for a readable one.</summary>
    public string? UnreadableMessage => IsUnreadable ? TestLibrary.UnreadableMessage : null;
}

/// <summary>
/// Storage of the test library (<c>TestLibrary</c>): suite tests an administrator saved to reuse in other suites
/// (spec §8.4). A copy into a suite is independent of its library entry. Every write requires an administrator;
/// library changes are not audited, like draft edits.
/// </summary>
public static class TestLibrary
{
    private const string Columns = "ID, Name, Modality, Definition, ModifiedDate, ModifiedBy";

    /// <summary>The line the Test Library tab shows under an entry whose stored test can't be read.</summary>
    public const string UnreadableMessage = "This test can't be read. Delete it, or restore it from a backup.";

    // The same JSON settings as SuiteDefinition, so a library test reads and writes in the suite file's own shape.
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Creates the <c>TestLibrary</c> table (additive) with the suite tables.</summary>
    internal static void CreateTable(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestLibrary (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Modality  TEXT,
                                   Definition  TEXT NOT NULL,
                                   ModifiedDate  TEXT,
                                   ModifiedBy  TEXT);
                               """);

    /// <summary>
    /// The entries of a modality plus those with no modality; every entry when <paramref name="modality"/> is null. A row
    /// whose stored test can't be read gives a placeholder (<see cref="LibraryEntry.IsUnreadable"/>) instead of failing the
    /// whole list (A08-17).
    /// </summary>
    /// <param name="modality">The modality to list for, or null for all.</param>
    public static List<LibraryEntry> List(string? modality = null)
    {
        var wanted = modality.NullIfBlank();
        using var connection = Db.Open();
        return wanted is null
            ? Db.Query(connection, $"SELECT {Columns} FROM TestLibrary ORDER BY Name, ID", ReadListedEntry)
            : Db.Query(connection, $"SELECT {Columns} FROM TestLibrary WHERE Modality IS NULL OR Modality = $m ORDER BY Name, ID",
                ReadListedEntry, ("$m", wanted));
    }

    /// <summary>One entry, or null when there is none with that id. Strict: throws when the stored test can't be read.</summary>
    /// <param name="id">The row id.</param>
    public static LibraryEntry? Get(int id)
    {
        using var connection = Db.Open();
        return Db.Query(connection, $"SELECT {Columns} FROM TestLibrary WHERE ID = $id", ReadEntry, ("$id", id)).FirstOrDefault();
    }

    /// <summary>Saves a copy of a suite test as a new library entry and returns its id. Administrators only.</summary>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The suite test to copy in.</param>
    public static int Save(string name, string? modality, SuiteTest test) => Save(name, modality, test, null);

    /// <summary>Saves a copy of a suite test and the input pages it owns as a new library entry. Administrators only.</summary>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The suite test to copy in.</param>
    /// <param name="pages">The pages the test owns; null or empty writes a bare test row.</param>
    public static int Save(string name, string? modality, SuiteTest test, IReadOnlyList<SuitePage>? pages)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        var clean = CleanName(name);
        ArgumentNullException.ThrowIfNull(test);
        using var connection = Db.Open();
        return (int)Db.Insert(connection,
            "INSERT INTO TestLibrary (Name, Modality, Definition, ModifiedDate, ModifiedBy) VALUES ($n, $m, $d, $when, $by)",
            ("$n", clean), ("$m", modality.NullIfBlank()), ("$d", ToJson(test, pages)), ("$when", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName));
    }

    /// <summary>Replaces the name, modality and test of an entry. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The edited suite test.</param>
    /// <param name="pages">The pages the test owns; null keeps the pages already stored in the row, a list replaces them.</param>
    public static void Update(int id, string name, string? modality, SuiteTest test, IReadOnlyList<SuitePage>? pages = null)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        var clean = CleanName(name);
        ArgumentNullException.ThrowIfNull(test);
        using var connection = Db.Open();
        if (pages is null)
        {
            var stored = Db.Query(connection, "SELECT Definition FROM TestLibrary WHERE ID = $id", r => r.GetString(0), ("$id", id)).FirstOrDefault();
            if (stored is null) throw new InvalidOperationException(Missing(id));
            try { pages = ParseDefinition(stored).Pages; }
            catch (JsonException) { pages = null; }   // an unreadable row has no pages to keep
        }
        var changed = Db.Execute(connection,
            "UPDATE TestLibrary SET Name = $n, Modality = $m, Definition = $d, ModifiedDate = $when, ModifiedBy = $by WHERE ID = $id",
            ("$n", clean), ("$m", modality.NullIfBlank()), ("$d", ToJson(test, pages)), ("$when", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName),
            ("$id", id));
        if (changed == 0) throw new InvalidOperationException(Missing(id));
    }

    /// <summary>Renames an entry. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    /// <param name="name">The new name.</param>
    public static void Rename(int id, string name)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        var clean = CleanName(name);
        using var connection = Db.Open();
        var changed = Db.Execute(connection,
            "UPDATE TestLibrary SET Name = $n, ModifiedDate = $when, ModifiedBy = $by WHERE ID = $id",
            ("$n", clean), ("$when", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName), ("$id", id));
        if (changed == 0) throw new InvalidOperationException(Missing(id));
    }

    /// <summary>Deletes an entry; suites that copied it keep their copy. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        using var connection = Db.Open();
        var changed = Db.Execute(connection, "DELETE FROM TestLibrary WHERE ID = $id", ("$id", id));
        if (changed == 0) throw new InvalidOperationException(Missing(id));
    }

    /// <summary>
    /// An independent copy of a library test whose id is unique within the draft's tests. It is not added to the draft;
    /// the caller does that.
    /// </summary>
    /// <param name="id">The library entry id.</param>
    /// <param name="draft">The suite definition the copy is meant for.</param>
    public static SuiteTest CopyInto(int id, SuiteDefinition draft) => CopyIntoWithPages(id, draft).Test;

    /// <summary>
    /// An independent copy of a library test and the pages it owns: test and page ids are unique within the draft and
    /// formulas, limits, <c>applies</c> and calculated columns are rewritten to the new page ids (E§4.3). Nothing is added
    /// to the draft; the caller does that.
    /// </summary>
    /// <param name="id">The library entry id.</param>
    /// <param name="draft">The suite definition the copy is meant for.</param>
    public static LibraryCopy CopyIntoWithPages(int id, SuiteDefinition draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var entry = Get(id) ?? throw new InvalidOperationException(Missing(id));
        return TestPageCopier.Copy(entry.Test, entry.Pages, draft);
    }

    /// <summary>A row for <see cref="List"/>: the entry, or a placeholder when its stored test can't be read.</summary>
    private static LibraryEntry ReadListedEntry(SqliteDataReader r)
    {
        try
        {
            return ReadEntry(r);
        }
        catch (Exception e) when (e is JsonException or InvalidCastException or NotSupportedException or InvalidOperationException or FormatException)
        {
            var id = r.GetInt32(0);
            LogService.Warn($"Test library entry {id} can't be read and is listed as unreadable.", e);
            return new LibraryEntry
            {
                Id = id,
                Name = (r.IsDBNull(1) ? null : r.GetValue(1) as string).NullIfBlank() ?? $"Library test {id}",
                Modality = r.GetValue(2) as string,
                ModifiedDate = r.Date(4),
                ModifiedBy = r.GetValue(5) as string,
                IsUnreadable = true
            };
        }
    }

    private static LibraryEntry ReadEntry(SqliteDataReader r)
    {
        var (test, pages) = ParseDefinition(r.GetString(3));
        return new LibraryEntry
        {
            Id = r.GetInt32(0),
            Name = r.GetString(1),
            Modality = r.Str(2),
            Test = test,
            Pages = pages,
            ModifiedDate = r.Date(4),
            ModifiedBy = r.Str(5)
        };
    }

    /// <summary>The stored shape of a row that owns pages (S§7.2a).</summary>
    private sealed class Wrapper
    {
        public int SchemaVersion { get; set; }
        public SuiteTest? Test { get; set; }
        public List<SuitePage>? Pages { get; set; }
    }

    private static string ToJson(SuiteTest test, IReadOnlyList<SuitePage>? pages) =>
        pages is { Count: > 0 }
            ? JsonSerializer.Serialize(new Wrapper { SchemaVersion = SuiteDefinition.CurrentSchemaVersion, Test = test, Pages = pages.ToList() }, Json)
            : JsonSerializer.Serialize(test, Json);

    /// <summary>
    /// Reads a stored <c>Definition</c>: a wrapper (<c>schemaVersion</c> and <c>test</c>) gives its test and pages, anything
    /// else is a bare test. Lenient about unknown keys; throws <see cref="JsonException"/> when the text is not readable JSON.
    /// </summary>
    /// <param name="json">The stored definition text.</param>
    internal static (SuiteTest Test, List<SuitePage> Pages) ParseDefinition(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var isWrapper = root.ValueKind == JsonValueKind.Object
                        && root.EnumerateObject().Any(p => string.Equals(p.Name, "schemaVersion", StringComparison.OrdinalIgnoreCase))
                        && root.EnumerateObject().Any(p => string.Equals(p.Name, "test", StringComparison.OrdinalIgnoreCase));
        if (isWrapper)
        {
            var wrapper = root.Deserialize<Wrapper>(Json);
            return (wrapper?.Test ?? new SuiteTest(), wrapper?.Pages ?? new List<SuitePage>());
        }
        return (root.Deserialize<SuiteTest>(Json) ?? new SuiteTest(), new List<SuitePage>());
    }

    private static string CleanName(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A library test needs a name.", nameof(name)) : name.Trim();

    private static string Missing(int id) => $"There is no test library entry with id {id}.";
}
