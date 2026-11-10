using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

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

    /// <summary>When the entry was last saved or changed.</summary>
    public DateTime? ModifiedDate { get; set; }

    /// <summary>Who last saved or changed the entry.</summary>
    public string? ModifiedBy { get; set; }
}

/// <summary>
/// Storage of the test library (<c>TestLibrary</c>): suite tests an administrator saved to reuse in other suites
/// (spec §8.4). A copy into a suite is independent of its library entry. Every write requires an administrator;
/// library changes are not audited, like draft edits.
/// </summary>
public static class TestLibrary
{
    private const string Columns = "ID, Name, Modality, Definition, ModifiedDate, ModifiedBy";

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

    /// <summary>The entries of a modality plus those with no modality; every entry when <paramref name="modality"/> is null.</summary>
    /// <param name="modality">The modality to list for, or null for all.</param>
    public static List<LibraryEntry> List(string? modality = null)
    {
        var wanted = CleanModality(modality);
        using var connection = Db.Open();
        return wanted is null
            ? Db.Query(connection, $"SELECT {Columns} FROM TestLibrary ORDER BY Name, ID", ReadEntry)
            : Db.Query(connection, $"SELECT {Columns} FROM TestLibrary WHERE Modality IS NULL OR Modality = $m ORDER BY Name, ID",
                ReadEntry, ("$m", wanted));
    }

    /// <summary>One entry, or null when there is none with that id.</summary>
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
    public static int Save(string name, string? modality, SuiteTest test)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        var clean = CleanName(name);
        ArgumentNullException.ThrowIfNull(test);
        using var connection = Db.Open();
        Db.Execute(connection,
            "INSERT INTO TestLibrary (Name, Modality, Definition, ModifiedDate, ModifiedBy) VALUES ($n, $m, $d, $when, $by)",
            ("$n", clean), ("$m", CleanModality(modality)), ("$d", ToJson(test)), ("$when", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName));
        return (int)Db.ScalarLong(connection, "SELECT last_insert_rowid()");
    }

    /// <summary>Replaces the name, modality and test of an entry. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The edited suite test.</param>
    public static void Update(int id, string name, string? modality, SuiteTest test)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        var clean = CleanName(name);
        ArgumentNullException.ThrowIfNull(test);
        using var connection = Db.Open();
        var changed = Db.Execute(connection,
            "UPDATE TestLibrary SET Name = $n, Modality = $m, Definition = $d, ModifiedDate = $when, ModifiedBy = $by WHERE ID = $id",
            ("$n", clean), ("$m", CleanModality(modality)), ("$d", ToJson(test)), ("$when", DateTime.UtcNow), ("$by", AuditTrail.CurrentUserName),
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
    public static SuiteTest CopyInto(int id, SuiteDefinition draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var entry = Get(id) ?? throw new InvalidOperationException(Missing(id));

        // A round trip through JSON gives a copy that shares no objects with the stored test or the draft.
        var copy = ParseTest(ToJson(entry.Test));
        var taken = new HashSet<string>(draft.Tests.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        var baseId = string.IsNullOrWhiteSpace(copy.Id) ? "test" : copy.Id;
        var candidate = baseId;
        for (var n = 2; taken.Contains(candidate); n++)
            candidate = $"{baseId}_{n}";
        copy.Id = candidate;
        return copy;
    }

    private static LibraryEntry ReadEntry(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.GetString(1),
        Modality = r.Str(2),
        Test = ParseTest(r.GetString(3)),
        ModifiedDate = r.Date(4),
        ModifiedBy = r.Str(5)
    };

    private static string ToJson(SuiteTest test) => JsonSerializer.Serialize(test, Json);

    private static SuiteTest ParseTest(string json) => JsonSerializer.Deserialize<SuiteTest>(json, Json) ?? new SuiteTest();

    private static string CleanName(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A library test needs a name.", nameof(name)) : name.Trim();

    private static string? CleanModality(string? modality) =>
        string.IsNullOrWhiteSpace(modality) ? null : modality.Trim();

    private static string Missing(int id) => $"There is no test library entry with id {id}.";
}
