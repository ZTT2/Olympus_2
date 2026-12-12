using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Models.Cbt;

/// <summary>A test a CBT item is linked to: the test's id in the test suites and its name.</summary>
public sealed record CbtTestLink(int NodeId, string TestKey, string TestName);

/// <summary>A test of the test suites that a CBT item can be linked to (the editor's list).</summary>
public sealed record CbtTestChoice(string TestKey, string TestName, string Suites)
{
    public override string ToString() => TestName;

    /// <summary>The test and the suites that hold it, for the editor's list.</summary>
    public string Label => string.IsNullOrEmpty(Suites) ? TestName : $"{TestName} ({Suites})";
}

/// <summary>
/// CBT items linked to real test procedures (CBT.12; glossary: Read first): table <c>CbtTestLinks</c>, one row per CBT item and test
/// (a test of the test suites, by its id, with its name). The testing dialog shows a Read first button for each item linked to the
/// test on screen (by id, or by name for the same test in another suite); the CBT item lists the tests it is used by. Synced, staff
/// only; written by administrators and physicists and audited under <see cref="CbtLibrary.Entity"/>; deleted with the item.
/// </summary>
public static class CbtTestLinks
{
    public static void CreateTables(SqliteConnection connection) =>
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS CbtTestLinks (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   NodeID  INTEGER NOT NULL,
                                   TestKey  TEXT NOT NULL,
                                   TestName  TEXT NOT NULL,
                                   CreatedAt  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_CbtTestLinks_Node ON CbtTestLinks(NodeID);
                               CREATE INDEX IF NOT EXISTS IX_CbtTestLinks_Test ON CbtTestLinks(TestKey);
                               """);

    /// <summary>Every link (one read per CBT page load); none when there is no table.</summary>
    public static List<CbtTestLink> All()
    {
        try
        {
            return Db.Query("SELECT NodeID, TestKey, TestName FROM CbtTestLinks ORDER BY TestName, ID",
                r => new CbtTestLink(r.GetInt32(0), r.Str(1) ?? string.Empty, r.Str(2) ?? string.Empty));
        }
        catch (SqliteException)
        {
            return new List<CbtTestLink>();
        }
    }

    /// <summary>The tests one CBT item is linked to.</summary>
    public static List<CbtTestLink> Of(int nodeId) => All().Where(l => l.NodeId == nodeId).ToList();

    /// <summary>
    /// The CBT items to read before a test: linked to its id, or to a test of the same name (the same test in another suite). Items
    /// that no longer exist are left out. Empty when there is no table.
    /// </summary>
    public static List<CbtNode> ForTest(string? testKey, string? testName)
    {
        var ids = All().Where(l => (!string.IsNullOrWhiteSpace(testKey) && string.Equals(l.TestKey, testKey, StringComparison.OrdinalIgnoreCase))
                                   || (!string.IsNullOrWhiteSpace(testName) && string.Equals(l.TestName.Trim(), testName.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            .Select(l => l.NodeId).Distinct().ToList();
        if (ids.Count == 0) return new List<CbtNode>();
        return CbtLibrary.GetAll().Where(n => ids.Contains(n.Id)).OrderBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Replaces the tests an item is linked to (administrators and physicists). Returns true when the set changed.</summary>
    public static bool Set(int nodeId, IEnumerable<CbtTestChoice> tests)
    {
        ClientAccess.EnsureCanEdit();
        var wanted = tests.GroupBy(t => t.TestKey, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        using var c = Db.Open();
        using var tx = Db.BeginWrite(c);
        var current = Db.Query(tx, "SELECT ID, TestKey, TestName FROM CbtTestLinks WHERE NodeID = $node", r => (Id: r.GetInt64(0), Key: r.Str(1) ?? "", Name: r.Str(2) ?? ""),
            ("$node", nodeId));
        var changed = false;
        foreach (var row in current.Where(r => wanted.All(w => !string.Equals(w.TestKey, r.Key, StringComparison.OrdinalIgnoreCase))))
        {
            Db.Execute(tx, "DELETE FROM CbtTestLinks WHERE ID = $id", ("$id", row.Id));
            AuditTrail.Record(tx, CbtLibrary.Entity, nodeId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "UsedInTest", row.Name, null);
            changed = true;
        }
        foreach (var test in wanted.Where(w => current.All(r => !string.Equals(r.Key, w.TestKey, StringComparison.OrdinalIgnoreCase))))
        {
            Db.Insert(tx, "INSERT INTO CbtTestLinks (NodeID, TestKey, TestName, CreatedAt) VALUES ($node, $key, $name, $at)",
                ("$node", nodeId), ("$key", test.TestKey), ("$name", test.TestName),
                ("$at", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
            AuditTrail.Record(tx, CbtLibrary.Entity, nodeId.ToString(CultureInfo.InvariantCulture), AuditTrail.Changed, "UsedInTest", null, test.TestName);
            changed = true;
        }
        tx.Commit();
        return changed;
    }

    /// <summary>
    /// The tests of the test suites (published version, else the draft), one per test id, with the suites that hold it. Empty when
    /// there are no test-suite tables.
    /// </summary>
    public static List<CbtTestChoice> KnownTests()
    {
        var found = new Dictionary<string, (string Name, List<string> Suites)>(StringComparer.OrdinalIgnoreCase);
        List<TestSuite> suites;
        try { suites = SuiteManager.GetSuites(); }
        catch (SqliteException) { return new List<CbtTestChoice>(); }
        foreach (var suite in suites)
        {
            var version = SuiteManager.GetLatestPublished(suite.Id) ?? SuiteManager.GetDraft(suite.Id);
            if (version is null) continue;
            SuiteDefinition definition;
            try { definition = SuiteDefinition.FromJson(version.Definition); }
            catch (System.Text.Json.JsonException) { continue; }
            foreach (var test in definition.Tests.Where(t => !string.IsNullOrWhiteSpace(t.Id) && !string.IsNullOrWhiteSpace(t.Name)))
            {
                if (!found.TryGetValue(test.Id, out var entry)) found[test.Id] = entry = (test.Name, new List<string>());
                if (!entry.Suites.Contains(suite.Name)) entry.Suites.Add(suite.Name);
            }
        }
        return found.Select(f => new CbtTestChoice(f.Key, f.Value.Name, string.Join(", ", f.Value.Suites)))
            .OrderBy(t => t.TestName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Deletes an item's links inside the caller's delete.</summary>
    internal static void DeleteFor(SqliteTransaction transaction, int nodeId) =>
        Db.Execute(transaction, "DELETE FROM CbtTestLinks WHERE NodeID = $id", ("$id", nodeId));
}
