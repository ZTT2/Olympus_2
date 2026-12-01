using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>
/// The catalogue-driven trigger tests of Stage 1c (design OLY-19 §5.1, §16.2, §16.7 1c; architecture D146). Every tracked
/// table of the catalogue is exercised with raw SQL, so a table added later is covered without a new test.
/// </summary>
public sealed class ChangeTrackingTests
{
    [Fact]
    public void Every_tracked_record_is_queued_once_on_insert_with_the_Uid_the_trigger_filled()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var table in SyncRows.TrackedRoots(c))
        {
            SyncRows.Clear(c);
            var row = SyncRows.Insert(c, table);
            var uid = SyncRows.Uid(c, table.Name, row);
            Assert.Matches("^[0-9a-f]{32}$", uid);
            Assert.Equal([(table.Name, uid)], Db.Query(c, "SELECT TableName, RowUid FROM SyncOutbox", r => (r.GetString(0), r.GetString(1))));
        }
    }

    [Fact]
    public void An_unchanged_update_queues_nothing_and_a_real_change_queues_the_record_once()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var table in SyncRows.TrackedRoots(c))
        {
            if (SyncRows.ChangeableColumn(c, table) is not { } column) continue;
            var row = SyncRows.Insert(c, table);
            SyncRows.Clear(c);

            Db.Execute(c, $"UPDATE {table.Name} SET {column.Name} = {column.Name} WHERE rowid = $r", ("$r", row));
            Assert.True(SyncRows.Outbox(c) == 0, $"{table.Name}: an unchanged save queued a change");

            Db.Execute(c, $"UPDATE {table.Name} SET {column.Name} = $v WHERE rowid = $r", ("$v", SyncRows.Fresh(column.Type)), ("$r", row));
            Assert.True(SyncRows.Outbox(c, table.Name) == 1, $"{table.Name}.{column.Name}: a change was not queued");
            Db.Execute(c, $"UPDATE {table.Name} SET {column.Name} = $v WHERE rowid = $r", ("$v", SyncRows.Fresh(column.Type)), ("$r", row));
            Assert.Equal(2, Db.ScalarLong(c, "SELECT LocalVersion FROM SyncOutbox WHERE TableName = $t", ("$t", table.Name)));
        }
    }

    [Fact]
    public void The_update_triggers_never_watch_the_Uid_derived_or_local_only_columns()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var table in SyncRows.TrackedRoots(c))
        {
            var sql = Db.Query(c, "SELECT sql FROM sqlite_master WHERE type = 'trigger' AND name = $n", r => r.GetString(0),
                ("$n", $"sync_{table.Name}_au")).SingleOrDefault();
            if (sql is null) continue;
            var watched = sql[(sql.IndexOf(" OF ", StringComparison.Ordinal) + 4)..sql.IndexOf(" ON ", StringComparison.Ordinal)]
                .Split(',', StringSplitOptions.TrimEntries);
            Assert.DoesNotContain(SyncSchema.UidColumn, watched);
            foreach (var name in watched)
                Assert.True(table.Column(name)!.Kind is not (ColumnKind.Derived or ColumnKind.LocalOnly or ColumnKind.LocalKey),
                    $"{table.Name}.{name} is watched");
        }
    }

    [Fact]
    public void Nothing_is_queued_while_the_applier_holds_its_row()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        SyncRows.Clear(c);
        SyncStore.Untracked(c, t =>
        {
            foreach (var table in SyncRows.TrackedRoots(c).ToList()) SyncRows.Insert(t, table);
            return 0;
        });
        Assert.Equal(0, SyncRows.Outbox(c));
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncApplying"));   // never committed
    }

    [Fact]
    public void A_stale_applying_row_is_removed_at_start_up()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open()) Db.Execute(c, "INSERT INTO SyncApplying (Id) VALUES (1)");
        DatabaseSchema.EnsureCreated();
        using var check = db.Open();
        Assert.Equal(0, Db.ScalarLong(check, "SELECT COUNT(*) FROM SyncApplying"));
    }

    [Fact]
    public void A_delete_leaves_a_marker_only_for_a_record_the_server_knows_and_a_re_insert_clears_it()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var table in SyncRows.TrackedRoots(c))
        {
            SyncRows.Clear(c);
            var neverSent = SyncRows.Insert(c, table);
            Db.Execute(c, $"DELETE FROM {table.Name} WHERE rowid = $r", ("$r", neverSent));
            Assert.True(SyncRows.Outbox(c) == 0, $"{table.Name}: outbox row left behind");
            Assert.True(Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncDeleteMarkers") == 0, $"{table.Name}: marker for a record the server never saw (M1)");

            var sent = SyncRows.Insert(c, table);
            var uid = SyncRows.Uid(c, table.Name, sent);
            SyncRows.Accept(c, table.Name, uid, 42);
            Db.Execute(c, $"DELETE FROM {table.Name} WHERE rowid = $r", ("$r", sent));
            Assert.Equal(42, Db.ScalarLong(c, "SELECT BaseSeq FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid)));

            SyncRows.Insert(c, table, new Dictionary<string, object?> { [SyncSchema.UidColumn] = uid });   // same record again (M2)
            Assert.True(Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncDeleteMarkers") == 0, $"{table.Name}: M2 re-insert kept the marker");
            Assert.Equal(42, Db.ScalarLong(c, "SELECT BaseSeq FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table.Name), ("$u", uid)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_deleted_record_names_its_parent_whichever_is_deleted_first(bool parentFirst)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        var checkedAny = false;
        foreach (var table in SyncRows.TrackedRoots(c).ToList())
        {
            var (parentName, column) = SyncTriggers.DeleteParent(table);
            if (parentName is null || SyncSchema.Find(parentName) is not { } parent || !Db.TableExists(c, parentName)) continue;
            if (parentFirst && SyncRows.ForeignKeys(c, null, table.Name).Any(f => f.Table == parentName)) continue;   // SQLite refuses that order
            SyncRows.Clear(c);
            var parentRow = SyncRows.Insert(c, parent);
            var parentUid = SyncRows.Uid(c, parent.Name, parentRow);
            var row = SyncRows.Insert(c, table, new Dictionary<string, object?> { [column!] = SyncRows.Key(c, parent, parentRow) });
            var uid = SyncRows.Uid(c, table.Name, row);
            SyncRows.Accept(c, parent.Name, parentUid, 1);
            SyncRows.Accept(c, table.Name, uid, 2);

            if (parentFirst) Db.Execute(c, $"DELETE FROM {parent.Name} WHERE rowid = $r", ("$r", parentRow));
            Db.Execute(c, $"DELETE FROM {table.Name} WHERE rowid = $r", ("$r", row));
            if (!parentFirst) Db.Execute(c, $"DELETE FROM {parent.Name} WHERE rowid = $r", ("$r", parentRow));

            Assert.Equal(parentUid, Db.Query(c, "SELECT ParentUid FROM SyncDeleteMarkers WHERE TableName = $t AND RowUid = $u",
                r => r.IsDBNull(0) ? null : r.GetString(0), ("$t", table.Name), ("$u", uid)).Single());
            checkedAny = true;
        }

        Assert.True(checkedAny);
    }

    [Fact]
    public void A_change_to_an_aggregate_child_queues_its_root()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var child in SyncSchema.Tables.Where(t => t.IsChild && Db.TableExists(c, t.Name)))
        {
            var root = SyncSchema.Find(child.Parent!)!;
            if (SyncTriggers.LocalPredicate(root) == "1 = 1") continue;
            var rootRow = SyncRows.Insert(c, root);
            var rootUid = SyncRows.Uid(c, root.Name, rootRow);
            SyncRows.Clear(c);

            var childRow = SyncRows.Insert(c, child, new Dictionary<string, object?> { [child.ParentColumn!] = SyncRows.Key(c, root, rootRow) });
            Assert.True(Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", root.Name), ("$u", rootUid)) == 1,
                $"{child.Name}: insert did not queue {root.Name}");
            Assert.Equal(1, SyncRows.Outbox(c));   // only the root: a child has no entry of its own

            SyncRows.Clear(c);
            Db.Execute(c, $"DELETE FROM {child.Name} WHERE rowid = $r", ("$r", childRow));
            Assert.True(SyncRows.Outbox(c, root.Name) == 1, $"{child.Name}: delete did not queue {root.Name}");

            // Root gone first: deleting a child afterwards queues nothing and does not fail.
            if (SyncRows.ForeignKeys(c, null, child.Name).Any(f => f.Table == root.Name)) continue;   // SQLite refuses that order
            var orphan = SyncRows.Insert(c, child, new Dictionary<string, object?> { [child.ParentColumn!] = SyncRows.Key(c, root, rootRow) });
            Db.Execute(c, $"DELETE FROM {root.Name} WHERE rowid = $r", ("$r", rootRow));
            SyncRows.Clear(c);
            Db.Execute(c, $"DELETE FROM {child.Name} WHERE rowid = $r", ("$r", orphan));
            Assert.Equal(0, SyncRows.Outbox(c));
        }
    }

    [Fact]
    public void Inserting_a_row_without_a_Uid_gives_exactly_one_outbox_row_holding_the_generated_Uid()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        SyncRows.Clear(c);
        var row = SyncRows.Insert(c, SyncSchema.Find("Sites")!);
        Assert.Equal(SyncRows.Uid(c, "Sites", row), Db.Query(c, "SELECT RowUid FROM SyncOutbox", r => r.GetString(0)).Single());
    }

    [Fact]
    public void Last_insert_rowid_is_the_inserted_row_even_when_triggers_insert_rows()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        using var t = c.BeginTransaction();
        var id = SyncRows.Insert(t, SyncSchema.Find("Sites")!, new Dictionary<string, object?> { ["Photopath"] = "Sites/x.png" });   // outbox and attachment rows too
        Assert.Equal(id, Db.ScalarLong(t, "SELECT MAX(ID) FROM Sites"));
        Assert.True(Db.ScalarLong(t, "SELECT COUNT(*) FROM SyncAttachments") > 0);
    }

    [Fact]
    public void The_triggers_are_installed_once_and_rebuilt_when_one_is_lost()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        Assert.Equal(0, SyncTriggers.Install(c));   // up to date after start-up
        var count = SyncTriggers.Installed(c).Count;
        Db.Execute(c, "DROP TRIGGER sync_Sites_ai");
        Assert.Equal(count, SyncTriggers.Install(c));
        Assert.Equal(count, SyncTriggers.Installed(c).Count);
    }
}
