using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Records;

/// <summary>B5.23: each audit entry holds a hash of the one before it, and Verify names the first break.</summary>
public class AuditChainTests
{
    private static void Write(int count, string entity = "Unit")
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        for (var i = 0; i < count; i++)
            AuditTrail.Record(transaction, entity, i.ToString(), AuditTrail.Changed, "Room", "A" + i, "B" + i);
        transaction.Commit();
    }

    private static void Sql(string sql, params (string, object?)[] p)
    {
        using var connection = Db.Open();
        Db.Execute(connection, sql, p);
    }

    private static long FirstId() => Db.Query("SELECT MIN(ID) FROM AuditLog", r => r.GetInt64(0))[0];

    [Fact]
    public void A_fresh_chain_verifies_and_reports_its_head()
    {
        using var db = TestDatabase.Create();
        Write(5);

        var result = AuditChain.Verify();

        Assert.True(result.IsWhole);
        Assert.Equal(5, result.Checked);
        Assert.Equal(0, result.Legacy);
        Assert.Equal(64, result.HeadHash!.Length);
    }

    [Fact]
    public void Each_hash_covers_the_one_before_it()
    {
        using var db = TestDatabase.Create();
        Write(3);
        var hashes = Db.Query("SELECT Hash FROM AuditLog ORDER BY ID", r => r.GetString(0));
        Assert.Equal(3, hashes.Distinct().Count());
        var first = Db.Query("SELECT At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue FROM AuditLog ORDER BY ID LIMIT 1",
            r => AuditChain.Canonical(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7)))[0];
        Assert.Equal(AuditChain.HashOf(string.Empty, first), hashes[0]);
    }

    [Fact]
    public void An_edited_entry_is_the_first_break()
    {
        using var db = TestDatabase.Create();
        Write(6);
        var ids = Db.Query("SELECT ID FROM AuditLog ORDER BY ID", r => r.GetInt64(0));
        Sql("UPDATE AuditLog SET NewValue = 'forged' WHERE ID = $id", ("$id", ids[3]));

        var result = AuditChain.Verify();

        Assert.False(result.IsWhole);
        Assert.Equal(ids[3], result.FirstBreakId);
        Assert.Equal(3, result.Checked);
        Assert.Contains("breaks at entry " + ids[3], result.Summary);
    }

    [Fact]
    public void A_removed_entry_breaks_the_chain_at_the_next_one()
    {
        using var db = TestDatabase.Create();
        Write(6);
        var ids = Db.Query("SELECT ID FROM AuditLog ORDER BY ID", r => r.GetInt64(0));
        Sql("DELETE FROM AuditLog WHERE ID = $id", ("$id", ids[2]));

        Assert.Equal(ids[3], AuditChain.Verify().FirstBreakId);
    }

    [Fact]
    public void An_entry_with_its_hash_blanked_inside_the_chain_is_a_break()
    {
        using var db = TestDatabase.Create();
        Write(5);
        var ids = Db.Query("SELECT ID FROM AuditLog ORDER BY ID", r => r.GetInt64(0));
        Sql("UPDATE AuditLog SET Hash = NULL WHERE ID = $id", ("$id", ids[1]));

        Assert.Equal(ids[1], AuditChain.Verify().FirstBreakId);
    }

    [Fact]
    public void Entries_from_before_the_upgrade_are_counted_and_the_chain_starts_at_a_genesis_entry()
    {
        using var db = TestDatabase.Create();
        // Four entries as an older version wrote them: no hash, and nothing else in the trail.
        Sql("DELETE FROM AuditLog");
        for (var i = 0; i < 4; i++)
            Sql("INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action) VALUES ($at, 'old', 'Site', $i, 'Changed')", ("$at", "2026-01-0" + (i + 1)), ("$i", i.ToString()));
        using (var connection = Db.Open()) AuditChain.EnsureStarted(connection);
        Write(2);

        var result = AuditChain.Verify();

        Assert.True(result.IsWhole);
        Assert.Equal(4, result.Legacy);
        Assert.Equal(3, result.Checked);   // the genesis entry and two more
        Assert.Equal(1, Db.Query("SELECT COUNT(*) FROM AuditLog WHERE Entity = 'AuditChain' AND Action = 'Started'", r => r.GetInt64(0))[0]);
        // An old entry can still be edited (it is not covered), but the chain stays whole.
        Sql("UPDATE AuditLog SET UserName = 'x' WHERE UserName = 'old'");
        Assert.True(AuditChain.Verify().IsWhole);
    }

    [Fact]
    public void An_entry_that_arrived_by_sync_is_sealed_into_the_chain_and_then_protected()
    {
        using var db = TestDatabase.Create();
        Write(2);
        Sql("INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, NewValue) VALUES ('2026-12-01T10:00:00.0000000Z', 'other', 'Unit', '9', 'Changed', 'Room', '7')");

        Assert.True(AuditChain.Verify().IsWhole);
        Assert.Equal(3, AuditChain.Verify().Checked);
        Sql("UPDATE AuditLog SET NewValue = '8' WHERE UserName = 'other'");
        Assert.False(AuditChain.Verify().IsWhole);
    }

    [Fact]
    public void An_empty_trail_has_nothing_to_check()
    {
        using var db = TestDatabase.Create();
        Assert.Equal(0, AuditChain.Verify().Checked);
        Assert.True(AuditChain.Verify().IsWhole);
    }
}
