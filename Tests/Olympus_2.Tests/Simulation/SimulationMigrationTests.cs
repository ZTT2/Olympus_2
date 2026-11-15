using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>The simulation tables (D90): created by the schema step on an older database, additive and idempotent.</summary>
public class SimulationMigrationTests
{
    private static readonly string[] Tables = ["Phantoms", "SimulatedUnits", "UserSimulationSettings", "SimulatedStudies", "SimulationReconstructions"];

    private static void DropSimulationTables(TestDatabase db)
    {
        using var c = db.Open();
        foreach (var t in Tables) Db.Execute(c, $"DROP TABLE IF EXISTS {t}");
    }

    [Fact]
    public void An_older_database_gets_the_simulation_tables_with_their_uids_and_a_second_run_changes_nothing()
    {
        using var db = TestDatabase.Create();
        DropSimulationTables(db);   // a database from before the simulation tables

        DatabaseSchema.EnsureCreated(includeSuites: false);
        var phantomId = PhantomManager.Save(new Phantom { Name = "Water cylinder", DefinitionJson = "{\"key\":\"x\"}" });
        var uidBefore = PhantomManager.Get(phantomId)!.Uid;
        DatabaseSchema.EnsureCreated(includeSuites: false);

        using var c = db.Open();
        foreach (var t in Tables) Assert.True(Db.TableExists(c, t), $"{t} exists");
        // Uid from the sync step for the definition tables (with its fill trigger); declared by the table for the others.
        foreach (var t in new[] { "Phantoms", "SimulatedUnits", "UserSimulationSettings" })
        {
            Assert.True(Db.HasColumn(c, t, "Uid"), $"{t}.Uid");
            Assert.Equal(1L, Db.ScalarLong(c, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND name = $n", ("$n", $"sync_uid_{t}")));
        }

        foreach (var t in new[] { "SimulatedStudies", "SimulationReconstructions" })
            Assert.Equal(0L, Db.ScalarLong(c, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND name = $n", ("$n", $"sync_uid_{t}")));
        Assert.Equal(1L, Db.ScalarLong(c, "SELECT COUNT(*) FROM Phantoms"));
        Assert.Matches("^[0-9a-f]{32}$", uidBefore);
        Assert.Equal(uidBefore, PhantomManager.Get(phantomId)!.Uid);
    }

    [Fact]
    public void A_study_cannot_name_both_a_built_in_and_a_saved_source()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        const string Insert = """
                              INSERT INTO SimulatedStudies (Uid, Name, PhantomID, BuiltInPhantomKey, PhantomSnapshotJson, SimulatedUnitID,
                                  BuiltInUnitKey, UnitSnapshotJson, PlacementJson, ParametersJson, PhysicsJson, Quality, Seed, State, CreatedBy, CreatedAt)
                              VALUES ($uid, 'S', $p, $pk, '{}', $u, $uk, '{}', '{}', '{}', '{}', 'Realistic', 1, 'Draft', 'x', '2026-11-15')
                              """;
        var both = Assert.Throws<SqliteException>(() => Db.Execute(c, Insert,
            ("$uid", "a1"), ("$p", 1), ("$pk", "acr-ct-464@1"), ("$u", null), ("$uk", "generic-ct-64@1")));
        Assert.Equal(19, both.SqliteErrorCode);   // SQLITE_CONSTRAINT (CHECK)
        Assert.Throws<SqliteException>(() => Db.Execute(c, Insert,
            ("$uid", "a2"), ("$p", null), ("$pk", "acr-ct-464@1"), ("$u", 2), ("$uk", "generic-ct-64@1")));
        // Neither is allowed by the database: a deleted saved phantom leaves the study with its snapshot only.
        Db.Execute(c, Insert, ("$uid", "a3"), ("$p", null), ("$pk", null), ("$u", null), ("$uk", "generic-ct-64@1"));
    }

    [Fact]
    public void One_account_has_one_settings_row()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        Db.Execute(c, "INSERT INTO UserSimulationSettings (UserID) VALUES (1)");
        Assert.Throws<SqliteException>(() => Db.Execute(c, "INSERT INTO UserSimulationSettings (UserID) VALUES (1)"));
        Assert.Equal("Ribbon", Db.Query(c, "SELECT Layout FROM UserSimulationSettings", r => r.GetString(0)).Single());
    }
}
