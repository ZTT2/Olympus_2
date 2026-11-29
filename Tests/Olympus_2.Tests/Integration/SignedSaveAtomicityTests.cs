using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-68 (review A04-18, A04-19): a sign refuses a row that was signed after it was read, a save and a sign read the
/// stored row inside their write transaction (no other writer can come between the read and the write), and the
/// follow-ups of a completed test or verification commit with its save or not at all.
/// </summary>
public class SignedSaveAtomicityTests
{
    private static readonly DateTime SignedAt = new(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc);

    private static TestSession CompleteSession(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        return TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
    }

    private static ShieldingVerification CompleteVerification(TestDatabase db)
    {
        var (unitId, design) = VerificationFollowUpTests.AddDesign(db);
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            SourceName = "Cs-137", SourceNuclide = "Cs-137", SourceActivity = 10, SourceActivityUnit = ActivityUnits.MicroCurie,
            SourceReferenceDate = new DateTime(2020, 1, 1), Background = 0.1, Status = VerificationStatuses.Complete,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        // The North wall fails (98 % transmission through 1/16 in lead), so a completed save opens a follow-up.
        v.Points.Add(new ShieldingVerificationPoint
            { BarrierKey = "w1", Label = "N1", SourceDistance = 0.3, DetectorDistance = 0.05, OpenReading = 100, ShieldedReading = 98 });
        ShieldingVerificationCalculator.Evaluate(v, design);
        Assert.Equal(VerificationResults.Fail, v.Barriers[0].Result);
        return v;
    }

    private static List<AuditEntry> SignedRows(string entity, int id) =>
        AuditTrail.For(entity, id.ToString()).Where(e => e.Action == AuditTrail.Signed).ToList();

    /// <summary>
    /// Signs the row from a second connection that does not wait for a lock: true when the write went in, false when
    /// the database was locked by the save or sign in progress.
    /// </summary>
    private static bool SignElsewhere(string table, int id)
    {
        using var other = new SqliteConnection(GlobalConfig.ConnectionString);
        other.Open();
        using var command = other.CreateCommand();
        command.CommandText = "PRAGMA busy_timeout = 0";
        command.ExecuteNonQuery();
        command.CommandText = $"UPDATE {table} SET SignedBy = 'Dr Elsewhere', SignedCredentials = 'ABR', SignedDate = $date WHERE ID = $id";
        command.Parameters.AddWithValue("$date", SignedAt);
        command.Parameters.AddWithValue("$id", id);
        command.CommandTimeout = 1;   // Microsoft.Data.Sqlite retries a busy database until the command timeout
        try
        {
            command.ExecuteNonQuery();
            return true;
        }
        catch (SqliteException e) when (e.SqliteErrorCode is 5 or 6)   // SQLITE_BUSY, SQLITE_LOCKED
        {
            return false;
        }
    }

    /// <summary>Makes every insert into TestIssues fail, as a locked or failing disk would.</summary>
    private static void FailFollowUpInserts(TestDatabase db)
    {
        using var connection = db.Open();
        Db.Execute(connection, "CREATE TRIGGER FailFollowUps BEFORE INSERT ON TestIssues BEGIN SELECT RAISE(ABORT, 'follow-up write failed'); END;");
    }

    // ------------------------------------------------------------------ the guard on the signature UPDATE

    [Fact]
    public void Signing_a_test_that_was_signed_after_it_was_read_is_refused_and_writes_nothing()
    {
        using var db = TestDatabase.Create();
        var id = CompleteSession(db).Id!.Value;
        // Stands in for a signature the sign's read did not see: written in the sign's own transaction, after the check.
        TestManager.AfterStoredRead.Value = transaction => Db.Execute(transaction,
            "UPDATE TestSessions SET SignedBy = 'Dr First', SignedCredentials = 'ABR', SignedDate = $d WHERE ID = $id", ("$d", SignedAt), ("$id", id));
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => TestManager.Sign(id, "Dr Second", "DABR", SignedAt));
            Assert.Contains("elsewhere", error.Message);
        }
        finally { TestManager.AfterStoredRead.Value = null; }

        Assert.Empty(SignedRows("TestSession", id));
        Assert.NotEqual("Dr Second", TestManager.GetSession(id)!.SignedBy);
    }

    [Fact]
    public void Signing_a_verification_that_was_signed_after_it_was_read_is_refused_and_writes_nothing()
    {
        using var db = TestDatabase.Create();
        var v = CompleteVerification(db);
        ShieldingVerificationManager.Save(v);
        var id = v.Id!.Value;
        ShieldingVerificationManager.AfterStoredRead.Value = transaction => Db.Execute(transaction,
            "UPDATE ShieldingVerifications SET SignedBy = 'Dr First', SignedCredentials = 'ABR', SignedDate = $d WHERE ID = $id",
            ("$d", SignedAt), ("$id", id));
        try
        {
            var error = Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Sign(id, "Dr Second", "DABR", SignedAt));
            Assert.Contains("elsewhere", error.Message);
        }
        finally { ShieldingVerificationManager.AfterStoredRead.Value = null; }

        Assert.Empty(SignedRows(ShieldingVerificationManager.Entity, id));
        var stored = ShieldingVerificationManager.Get(id)!;
        Assert.NotEqual("Dr Second", stored.SignedBy);
        Assert.Equal(VerificationStatuses.Complete, stored.Status);
    }

    // ------------------------------------------------------------------ the stored row is read inside the write transaction

    [Fact]
    public void Signing_a_test_reads_it_under_the_write_lock_so_no_other_signature_comes_between()
    {
        using var db = TestDatabase.Create();
        var id = CompleteSession(db).Id!.Value;
        bool? otherGotIn = null;
        TestManager.AfterStoredRead.Value = _ => otherGotIn = SignElsewhere("TestSessions", id);
        try { TestManager.Sign(id, "Dr Second", "DABR", SignedAt); }
        finally { TestManager.AfterStoredRead.Value = null; }

        Assert.False(otherGotIn, "another writer signed the test between the sign's read and its write");
        Assert.Equal("Dr Second", TestManager.GetSession(id)!.SignedBy);
        Assert.Single(SignedRows("TestSession", id));
    }

    [Fact]
    public void Saving_a_test_reads_the_stored_row_under_the_write_lock_so_a_signature_is_never_cleared()
    {
        using var db = TestDatabase.Create();
        var id = CompleteSession(db).Id!.Value;
        var edit = TestManager.GetSession(id)!;
        edit.Notes = "Edited on a screen opened before the test was signed";
        bool? otherGotIn = null;
        TestManager.AfterStoredRead.Value = _ => otherGotIn = SignElsewhere("TestSessions", id);
        try { TestManager.SaveSession(edit); }
        finally { TestManager.AfterStoredRead.Value = null; }

        Assert.False(otherGotIn, "another writer signed the test between the save's read and its write (the save then cleared the signature)");
        var stored = TestManager.GetSession(id)!;
        Assert.Equal(edit.Notes, stored.Notes);
        Assert.False(stored.IsSigned);
    }

    [Fact]
    public void Signing_a_verification_reads_it_under_the_write_lock_so_no_other_signature_comes_between()
    {
        using var db = TestDatabase.Create();
        var v = CompleteVerification(db);
        ShieldingVerificationManager.Save(v);
        var id = v.Id!.Value;
        bool? otherGotIn = null;
        ShieldingVerificationManager.AfterStoredRead.Value = _ => otherGotIn = SignElsewhere("ShieldingVerifications", id);
        try { ShieldingVerificationManager.Sign(id, "Dr Second", "DABR", SignedAt); }
        finally { ShieldingVerificationManager.AfterStoredRead.Value = null; }

        Assert.False(otherGotIn, "another writer signed the verification between the sign's read and its write");
        Assert.Equal("Dr Second", ShieldingVerificationManager.Get(id)!.SignedBy);
        Assert.Single(SignedRows(ShieldingVerificationManager.Entity, id));
    }

    [Fact]
    public void Saving_a_verification_reads_the_stored_row_under_the_write_lock_so_a_signature_is_never_cleared()
    {
        using var db = TestDatabase.Create();
        var v = CompleteVerification(db);
        ShieldingVerificationManager.Save(v);
        var id = v.Id!.Value;
        var edit = ShieldingVerificationManager.Get(id)!;
        edit.Notes = "Edited on a screen opened before the verification was signed";
        bool? otherGotIn = null;
        ShieldingVerificationManager.AfterStoredRead.Value = _ => otherGotIn = SignElsewhere("ShieldingVerifications", id);
        try { ShieldingVerificationManager.Save(edit); }
        finally { ShieldingVerificationManager.AfterStoredRead.Value = null; }

        Assert.False(otherGotIn, "another writer signed the verification between the save's read and its write (the save then cleared the signature)");
        var stored = ShieldingVerificationManager.Get(id)!;
        Assert.Equal(edit.Notes, stored.Notes);
        Assert.False(stored.IsSigned);
    }

    // ------------------------------------------------------------------ follow-ups commit with the save

    [Fact]
    public void A_failure_opening_a_tests_follow_ups_rolls_the_whole_save_back()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), status: TestSession.Draft);
        var id = draft.Id!.Value;
        var auditBefore = AuditTrail.For("TestSession", id.ToString()).Count;
        var edit = TestManager.GetSession(id)!;
        edit.Status = TestSession.Complete;
        edit.Results[0].Status = TestStatus.Fail;
        FailFollowUpInserts(db);

        Assert.Throws<SqliteException>(() => TestManager.SaveSession(edit));

        var stored = TestManager.GetSession(id)!;
        Assert.Equal(TestSession.Draft, stored.Status);
        Assert.NotEqual(TestStatus.Fail, stored.Results[0].Status);
        Assert.Equal(auditBefore, AuditTrail.For("TestSession", id.ToString()).Count);
        Assert.Empty(TestIssues.Get(includeResolved: true));
    }

    [Fact]
    public void A_failure_opening_a_verifications_follow_ups_rolls_the_whole_save_back()
    {
        using var db = TestDatabase.Create();
        var v = CompleteVerification(db);
        FailFollowUpInserts(db);

        Assert.Throws<SqliteException>(() => ShieldingVerificationManager.Save(v));

        Assert.Empty(ShieldingVerificationManager.GetForUnit(v.UnitId));
        Assert.Empty(TestIssues.Get(includeResolved: true));
    }

    [Fact]
    public void An_amendment_that_leaves_out_a_failed_test_commits_with_its_follow_ups_or_not_at_all()
    {
        // WP-69 merged onto WP-68 (D139): the row kept for the left-out test stays in the record but opens no follow-up,
        // and the amendment and the follow-up of the counted failure are one transaction.
        using var db = TestDatabase.Create();
        var id = CompleteSession(db).Id!.Value;
        TestManager.Sign(id, "Dr First", "ABR", SignedAt);
        var auditBefore = AuditTrail.For("TestSession", id.ToString()).Count;
        var amendment = TestManager.GetSession(id)!;
        amendment.AmendmentReason = "Revised rules leave the first test out";
        amendment.Results[0].Status = TestStatus.Fail;
        amendment.Results[0].LeftOutByRules = true;
        amendment.Results[1].Status = TestStatus.Fail;
        var counted = amendment.Results[1].TestId;
        FailFollowUpInserts(db);

        Assert.Throws<SqliteException>(() => TestManager.SaveSession(amendment));

        var stored = TestManager.GetSession(id)!;
        Assert.Equal(1, stored.Version);
        Assert.DoesNotContain(stored.Results, r => r.LeftOutByRules || r.Status == TestStatus.Fail);
        Assert.Equal(auditBefore, AuditTrail.For("TestSession", id.ToString()).Count);
        Assert.Empty(TestIssues.Get(includeResolved: true));

        using (var connection = db.Open()) Db.Execute(connection, "DROP TRIGGER FailFollowUps");
        var retry = TestManager.GetSession(id)!;
        retry.AmendmentReason = amendment.AmendmentReason;
        retry.Results[0].Status = TestStatus.Fail;
        retry.Results[0].LeftOutByRules = true;
        retry.Results[1].Status = TestStatus.Fail;
        TestManager.SaveSession(retry);

        var amended = TestManager.GetSession(id)!;
        Assert.Equal(2, amended.Version);
        Assert.True(amended.Results[0].LeftOutByRules);                     // kept in the record
        Assert.Equal(TestStatus.Fail, amended.OverallResult);
        Assert.Equal(new[] { counted }, TestIssues.Get(includeResolved: true).Select(i => i.TestId));
    }
}
