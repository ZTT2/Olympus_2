using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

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
    public static List<LibraryEntry> List(string? modality = null) =>
        throw new NotImplementedException("TestLibrary.List is implemented by task B4.4.");

    /// <summary>One entry, or null when there is none with that id.</summary>
    /// <param name="id">The row id.</param>
    public static LibraryEntry? Get(int id) =>
        throw new NotImplementedException("TestLibrary.Get is implemented by task B4.4.");

    /// <summary>Saves a copy of a suite test as a new library entry and returns its id. Administrators only.</summary>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The suite test to copy in.</param>
    public static int Save(string name, string? modality, SuiteTest test)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        throw new NotImplementedException("TestLibrary.Save is implemented by task B4.4.");
    }

    /// <summary>Replaces the name, modality and test of an entry. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    /// <param name="name">The entry name.</param>
    /// <param name="modality">The modality it fits, or null for any.</param>
    /// <param name="test">The edited suite test.</param>
    public static void Update(int id, string name, string? modality, SuiteTest test)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        throw new NotImplementedException("TestLibrary.Update is implemented by task B4.4.");
    }

    /// <summary>Renames an entry. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    /// <param name="name">The new name.</param>
    public static void Rename(int id, string name)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        throw new NotImplementedException("TestLibrary.Rename is implemented by task B4.4.");
    }

    /// <summary>Deletes an entry; suites that copied it keep their copy. Administrators only.</summary>
    /// <param name="id">The row id.</param>
    public static void Delete(int id)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the test library.");
        throw new NotImplementedException("TestLibrary.Delete is implemented by task B4.4.");
    }

    /// <summary>
    /// An independent copy of a library test whose id is unique within the draft's tests. It is not added to the draft;
    /// the caller does that.
    /// </summary>
    /// <param name="id">The library entry id.</param>
    /// <param name="draft">The suite definition the copy is meant for.</param>
    public static SuiteTest CopyInto(int id, SuiteDefinition draft) =>
        throw new NotImplementedException("TestLibrary.CopyInto is implemented by task B4.4.");
}
