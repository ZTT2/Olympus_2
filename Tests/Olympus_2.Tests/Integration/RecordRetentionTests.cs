using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Records;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The record retention schedule with legal holds (B3.28): rules propose records past their time, an administrator chooses, a legal hold on
/// a site, a unit or a record always wins (also when placed between the review and the apply), signed tests are never proposed, and every
/// change is audited. Only administrators change the schedule.
/// </summary>
public sealed class RecordRetentionTests : IDisposable
{
    private static readonly DateTime Today = new(2026, 12, 19);
    private readonly TestDatabase _db = TestDatabase.Create();
    private readonly Sites _site;
    private readonly Units _unit;
    private readonly Sites _other;

    public RecordRetentionTests()
    {
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        (_site, _unit) = _db.AddSiteAndUnit("North Clinic", "SN-1");
        (_other, _) = _db.AddSiteAndUnit("South Hospital", "SN-2");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static int Session(int unit, DateTime date, string? signed)
    {
        using var c = Db.Open();
        Db.Execute(c, """
                      INSERT INTO TestSessions (UnitID, UnitType, TestDate, Status, OverallResult, SignedDate, Physicist)
                      VALUES ($unit, 'CT', $date, 'Complete', 'Pass', $signed, 'Admin')
                      """, ("$unit", unit), ("$date", date.ToString("yyyy-MM-dd")), ("$signed", signed));
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private static long Count(string sql, params (string Name, object? Value)[] parameters)
    {
        using var c = Db.Open();
        return Db.ScalarLong(c, sql, parameters);
    }

    private int OldUnsigned() => Session(_unit.id!.Value, Today.AddYears(-8), null);

    [Fact]
    public void Nothing_is_proposed_without_a_rule_and_only_records_past_their_time_are()
    {
        var old = OldUnsigned();
        Session(_unit.id!.Value, Today.AddYears(-2), null);
        Assert.Empty(RecordRetention.Review(Today));

        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);

        var found = RecordRetention.Review(Today);
        Assert.Equal(old, Assert.Single(found).Id);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", old)));   // review deletes nothing
    }

    [Fact]
    public void Signed_tests_are_never_proposed()
    {
        Session(_unit.id!.Value, Today.AddYears(-20), Today.AddYears(-20).ToString("yyyy-MM-dd"));
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 1, Today);

        Assert.Empty(RecordRetention.Review(Today));
    }

    [Fact]
    public void A_rule_for_the_state_wins_over_the_rule_for_every_state()
    {
        var rules = new List<RetentionRule>
        {
            new(1, RetentionRecordTypes.DoseReport, null, 7), new(2, RetentionRecordTypes.DoseReport, "Alaska", 10), new(3, RetentionRecordTypes.DoseReport, "alaska", 12)
        };
        Assert.Equal(12, RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.DoseReport, "Alaska"));   // the longer of two for one state
        Assert.Equal(7, RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.DoseReport, "Texas"));
        Assert.Null(RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.ImageSeries, "Texas"));

        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 5, Today);
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, "Alaska", 10, Today);   // North Clinic is in Alaska
        Assert.DoesNotContain(RecordRetention.Review(Today), c => c.Id == old);
    }

    [Theory]
    [InlineData("site")]
    [InlineData("unit")]
    [InlineData("record")]
    public void A_legal_hold_keeps_a_record_out_of_the_apply(string on)
    {
        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var candidate = Assert.Single(RecordRetention.Review(Today));
        Assert.Null(candidate.HeldBy);

        _ = on switch
        {
            "site" => LegalHolds.Place(_site.SiteID, null, null, null, "Litigation 2026-14", Today),
            "unit" => LegalHolds.Place(null, _unit.id, null, null, "Litigation 2026-14", Today),
            _ => LegalHolds.Place(null, null, RetentionRecordTypes.UnsignedTest, candidate.Uid, "Litigation 2026-14", Today)
        };

        // Placed after the review: the apply checks again and leaves the record.
        var outcome = RecordRetention.Apply([candidate], Today, Today);
        Assert.Equal(0, outcome.Deleted);
        Assert.Contains("legal hold", Assert.Single(outcome.Skipped));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", old)));
        Assert.NotNull(Assert.Single(RecordRetention.Review(Today)).HeldBy);

        LegalHolds.Release(LegalHolds.Active().Single().Id, Today);
        Assert.Null(Assert.Single(RecordRetention.Review(Today)).HeldBy);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM LegalHolds WHERE ReleasedDate IS NOT NULL"));   // a released hold is kept
    }

    [Fact]
    public void A_hold_on_another_site_does_not_stop_the_apply_which_is_audited()
    {
        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        LegalHolds.Place(_other.SiteID, null, null, null, "Audit", Today);

        var outcome = RecordRetention.Apply(RecordRetention.Review(Today), Today, Today);

        Assert.Equal(1, outcome.Deleted);
        Assert.Empty(outcome.Skipped);
        Assert.Equal(0, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", old)));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM AuditLog WHERE Entity = 'TestSession' AND EntityID = $id AND Action = $a",
            ("$id", old.ToString()), ("$a", RecordRetention.AuditAction)));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM AuditLog WHERE Entity = 'TestSession' AND EntityID = $id AND Action = 'Deleted'", ("$id", old.ToString())));
    }

    [Fact]
    public void A_client_with_no_recent_test_is_archived_never_deleted()
    {
        Session(_unit.id!.Value, Today.AddYears(-12), Today.AddYears(-12).ToString("yyyy-MM-dd"));
        Session(EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2").id!.Value, Today.AddMonths(-3), null);
        RecordRetention.SaveRule(RetentionRecordTypes.Client, null, 10, Today);

        var candidate = Assert.Single(RecordRetention.Review(Today));
        Assert.Equal(_site.SiteID, candidate.Id);
        Assert.Equal(RetentionRecordTypes.Archive, candidate.Action);

        var outcome = RecordRetention.Apply([candidate], Today, Today);

        Assert.Equal(1, outcome.Archived);
        Assert.True(SiteArchive.IsArchived(_site.SiteID));
        Assert.Equal(2, Count("SELECT COUNT(*) FROM TestSessions"));   // nothing of either site is deleted
    }

    [Fact]
    public void Only_an_administrator_changes_the_schedule()
    {
        var pat = TestSupport.TestUsers.AddAccount("pat", AccessLevels.Physicist);
        GlobalConfig.currentUser = pat;
        Assert.ThrowsAny<Exception>(() => RecordRetention.SaveRule(RetentionRecordTypes.DoseReport, null, 7, Today));
        Assert.ThrowsAny<Exception>(() => LegalHolds.Place(_site.SiteID, null, null, null, "x", Today));
        Assert.ThrowsAny<Exception>(() => RecordRetention.Review(Today));
        Assert.ThrowsAny<Exception>(() => RecordRetention.Apply([], Today, Today));
    }

    [Fact]
    public void A_hold_needs_a_reason_and_one_target()
    {
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(_site.SiteID, null, null, null, " ", Today));
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(_site.SiteID, _unit.id, null, null, "x", Today));
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(null, null, null, null, "x", Today));
        Assert.NotNull(RecordRetention.Problem(RetentionRecordTypes.DoseReport, null, 0));
        Assert.Null(RecordRetention.Problem(RetentionRecordTypes.DoseReport, "Texas", 7));
    }

    [Fact]
    public void The_card_asks_before_it_deletes_and_held_rows_cannot_be_ticked()
    {
        var kept = OldUnsigned();
        var gone = Session(_unit.id!.Value, Today.AddYears(-9), null);
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var vm = new RecordRetentionViewModel(() => Today);
        vm.FindRecordsCommand.Execute(null);
        Assert.Equal(2, vm.Review.Count);

        vm.HoldReason = "Regulator's request";
        vm.HoldRecordCommand.Execute(vm.Review.Single(r => r.Candidate.Id == kept));
        var held = vm.Review.Single(r => r.Candidate.Id == kept);
        Assert.False(held.CanChoose);

        vm.ChooseAllCommand.Execute(null);
        Assert.False(held.IsChosen);
        vm.ApplyCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        Assert.Equal(2, Count("SELECT COUNT(*) FROM TestSessions"));   // nothing until confirmed

        vm.ConfirmApplyCommand.Execute(null);
        Assert.Equal(0, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", gone)));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", kept)));
    }
}
