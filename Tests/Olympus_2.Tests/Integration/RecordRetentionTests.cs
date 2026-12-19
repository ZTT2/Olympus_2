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

    private static int Insert(string sql, params (string Name, object? Value)[] parameters)
    {
        using var c = Db.Open();
        Db.Execute(c, sql, parameters);
        return (int)Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    private int Series(DateTime date, int? session = null, bool baseline = false, int? issue = null, int? qc = null) =>
        Insert($"""
               INSERT INTO ImageSeries (Uid, UnitID, Kind, ScanSetting, Modality, AcquisitionDate, ImageCount, SizeBytes, Folder, Anonymised, SourceUidHash,
                                        IsBaseline, TestSessionID, TestIssueID, QcRecordID, CreatedBy, CreatedAt, ModifiedAt)
               VALUES ('{Guid.NewGuid():N}', $u, 'Test', 'Head', 'CT', $d, 1, 1, 'Images/x/y', 1, 'h', $b, $s, $i, $q, 'Admin', $d, $d)
               """, ("$u", _unit.id), ("$d", date.ToString("yyyy-MM-dd")), ("$b", baseline ? 1 : 0), ("$s", session), ("$i", issue), ("$q", qc));

    private int DoseReport(DateTime date) =>
        Insert("INSERT INTO DoseReports (SiteID, PatientMRN, ExamType, ExamDate, CreatedDate, ModifiedDate) VALUES ($s, 'MRN-1', 'CT abdomen', $d, $d, $d)",
            ("$s", _site.SiteID), ("$d", date.ToString("yyyy-MM-dd")));

    private static RecordRetentionViewModel Card(bool? pulled = null) => new(() => Today, _ => Task.FromResult(pulled));

    [Fact]
    public void Nothing_is_proposed_without_a_rule_and_only_records_past_their_time_are()
    {
        var old = OldUnsigned();
        Session(_unit.id!.Value, Today.AddYears(-2), null);
        Assert.Empty(RecordRetention.Review(Today, TestContext.Current.CancellationToken));

        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);

        var found = RecordRetention.Review(Today, TestContext.Current.CancellationToken);
        Assert.Equal(old, Assert.Single(found).Id);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", old)));   // review deletes nothing
    }

    [Fact]
    public void Signed_tests_are_never_proposed()
    {
        Session(_unit.id!.Value, Today.AddYears(-20), Today.AddYears(-20).ToString("yyyy-MM-dd"));
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 1, Today);

        Assert.Empty(RecordRetention.Review(Today, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void The_longest_rule_that_applies_wins()
    {
        var rules = new List<RetentionRule>
        {
            new(1, RetentionRecordTypes.DoseReport, null, 7), new(2, RetentionRecordTypes.DoseReport, "Alaska", 10), new(3, RetentionRecordTypes.DoseReport, "alaska", 12),
            new(4, RetentionRecordTypes.ImageSeries, null, 15), new(5, RetentionRecordTypes.ImageSeries, "Texas", 5)
        };
        Assert.Equal(12, RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.DoseReport, "Alaska"));   // the longer of two for one state
        Assert.Equal(7, RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.DoseReport, "Texas"));
        Assert.Equal(15, RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.ImageSeries, "Texas"));   // a shorter state rule never shortens the stay
        Assert.Null(RecordRetention.KeepYearsFor(rules, RetentionRecordTypes.UnsignedTest, "Texas"));

        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 5, Today);
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, "Alaska", 10, Today);   // North Clinic is in Alaska
        Assert.DoesNotContain(RecordRetention.Review(Today, TestContext.Current.CancellationToken), c => c.Id == old);
    }

    [Theory]
    [InlineData("site")]
    [InlineData("unit")]
    [InlineData("record")]
    public void A_legal_hold_keeps_a_record_out_of_the_apply(string on)
    {
        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var candidate = Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken));
        Assert.Null(candidate.HeldBy);

        _ = on switch
        {
            "site" => LegalHolds.Place(_site.SiteID, null, null, null, "Litigation 2026-14", Today),
            "unit" => LegalHolds.Place(null, _unit.id, null, null, "Litigation 2026-14", Today),
            _ => LegalHolds.Place(null, null, RetentionRecordTypes.UnsignedTest, candidate.Uid, "Litigation 2026-14", Today)
        };

        // Placed after the review: the apply checks again and leaves the record.
        var outcome = RecordRetention.Apply([candidate], Today, Today, cancel: TestContext.Current.CancellationToken);
        Assert.Equal(0, outcome.Deleted);
        Assert.Contains("legal hold", Assert.Single(outcome.Skipped));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", old)));
        Assert.NotNull(Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken)).HeldBy);

        Assert.Throws<ArgumentException>(() => LegalHolds.Release(LegalHolds.Active().Single().Id, " ", Today));   // a release needs a reason
        LegalHolds.Release(LegalHolds.Active().Single().Id, "Case closed", Today);
        Assert.Null(Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken)).HeldBy);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM LegalHolds WHERE ReleasedDate IS NOT NULL"));   // a released hold is kept
    }

    [Fact]
    public void A_hold_on_another_site_does_not_stop_the_apply_which_is_audited()
    {
        var old = OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        LegalHolds.Place(_other.SiteID, null, null, null, "Audit", Today);

        var outcome = RecordRetention.Apply(RecordRetention.Review(Today, TestContext.Current.CancellationToken), Today, Today, cancel: TestContext.Current.CancellationToken);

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

        var candidate = Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken));
        Assert.Equal(_site.SiteID, candidate.Id);
        Assert.Equal(RetentionRecordTypes.Archive, candidate.Action);

        var outcome = RecordRetention.Apply([candidate], Today, Today, cancel: TestContext.Current.CancellationToken);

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
        Assert.ThrowsAny<Exception>(() => RecordRetention.Review(Today, TestContext.Current.CancellationToken));
        Assert.ThrowsAny<Exception>(() => RecordRetention.Apply([], Today, Today, cancel: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_hold_needs_a_reason_and_one_target()
    {
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(_site.SiteID, null, null, null, " ", Today));
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(_site.SiteID, _unit.id, null, null, "x", Today));
        Assert.Throws<ArgumentException>(() => LegalHolds.Place(null, null, null, null, "x", Today));
        Assert.NotNull(RecordRetention.Problem(RetentionRecordTypes.DoseReport, null, 0));
        Assert.Null(RecordRetention.Problem(RetentionRecordTypes.DoseReport, "Texas", 7));
        Assert.NotNull(RecordRetention.Problem(RetentionRecordTypes.DoseReport, "TX", 7));   // the state comes from the list
        Assert.NotNull(RecordRetention.Problem(RetentionRecordTypes.DoseReport, "Narnia", 7));
    }

    [Fact]
    public async Task The_card_asks_before_it_deletes_and_held_rows_cannot_be_ticked()
    {
        var kept = OldUnsigned();
        var gone = Session(_unit.id!.Value, Today.AddYears(-9), null);
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var vm = Card();
        await vm.FindRecordsCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Review.Count);

        vm.HoldReason = "Regulator's request";
        await vm.HoldRecordCommand.ExecuteAsync(vm.Review.Single(r => r.Candidate.Id == kept));
        var held = vm.Review.Single(r => r.Candidate.Id == kept);
        Assert.False(held.CanChoose);

        vm.ChooseAllCommand.Execute(null);
        Assert.False(held.IsChosen);
        vm.ApplyCommand.Execute(null);
        Assert.True(vm.IsConfirming);
        Assert.False(vm.CanTick);   // the list is locked while the confirm shows
        Assert.Contains(RecordRetentionViewModel.TestTakes, vm.ConfirmText);
        Assert.Equal(2, Count("SELECT COUNT(*) FROM TestSessions"));   // nothing until confirmed

        await vm.ConfirmApplyCommand.ExecuteAsync(null);
        Assert.Equal(0, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", gone)));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", kept)));
    }

    [Fact]
    public async Task A_tick_change_drops_the_confirm_and_the_confirm_applies_what_was_ticked()
    {
        var first = OldUnsigned();
        var second = Session(_unit.id!.Value, Today.AddYears(-9), null);
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var vm = Card();
        await vm.FindRecordsCommand.ExecuteAsync(null);
        vm.Review.Single(r => r.Candidate.Id == first).IsChosen = true;
        vm.ApplyCommand.Execute(null);
        Assert.True(vm.IsConfirming);

        vm.Review.Single(r => r.Candidate.Id == second).IsChosen = true;
        Assert.False(vm.IsConfirming);   // the confirm named one record; now two are ticked
        await vm.ConfirmApplyCommand.ExecuteAsync(null);
        Assert.Equal(2, Count("SELECT COUNT(*) FROM TestSessions"));   // nothing without a fresh confirm
    }

    [Fact]
    public async Task The_apply_is_refused_when_the_sync_before_it_fails()
    {
        OldUnsigned();
        RecordRetention.SaveRule(RetentionRecordTypes.UnsignedTest, null, 7, Today);
        var vm = Card(pulled: false);
        await vm.FindRecordsCommand.ExecuteAsync(null);
        vm.ChooseAllCommand.Execute(null);
        vm.ApplyCommand.Execute(null);

        await vm.ConfirmApplyCommand.ExecuteAsync(null);

        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions"));
        Assert.Contains("sync", vm.Message);
    }

    [Fact]
    public void The_ordinary_deletes_refuse_a_held_record()
    {
        var test = OldUnsigned();
        var report = DoseReport(Today.AddYears(-1));
        LegalHolds.Place(_site.SiteID, null, null, null, "Litigation 2026-14", Today);

        Assert.Contains("legal hold", Assert.Throws<InvalidOperationException>(() => TestManager.DeleteSession(test)).Message);
        Assert.Contains("legal hold", Assert.Throws<InvalidOperationException>(() => Models.Dosimetry.DoseReports.Delete(report)).Message);
        Assert.Contains("legal hold", Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteUnit(_unit.id)).Message);
        Assert.Equal(1, Count("SELECT COUNT(*) FROM TestSessions WHERE ID = $id", ("$id", test)));
    }

    [Fact]
    public void A_hold_on_an_unsigned_test_covers_its_image_series()
    {
        var test = OldUnsigned();
        var series = Series(Today.AddYears(-8), session: test);
        var uid = Db.Query("SELECT Uid FROM TestSessions WHERE ID = $id", r => r.Str(0), ("$id", test)).Single();
        LegalHolds.Place(null, null, RetentionRecordTypes.UnsignedTest, uid, "Audit", Today);
        RecordRetention.SaveRule(RetentionRecordTypes.ImageSeries, null, 1, Today);

        Assert.NotNull(Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken), c => c.Id == series).HeldBy);
        Assert.Throws<InvalidOperationException>(() => Models.Imaging.ImageSeriesManager.Delete(series));
    }

    [Fact]
    public void Baselines_and_qc_evidence_are_never_proposed()
    {
        Series(Today.AddYears(-8), baseline: true);
        Series(Today.AddYears(-8), qc: 1);
        var plain = Series(Today.AddYears(-8));
        RecordRetention.SaveRule(RetentionRecordTypes.ImageSeries, null, 1, Today);

        Assert.Equal(plain, Assert.Single(RecordRetention.Review(Today, TestContext.Current.CancellationToken)).Id);
    }

    [Fact]
    public void A_client_with_a_recent_dose_report_is_not_proposed()
    {
        Session(_unit.id!.Value, Today.AddYears(-12), Today.AddYears(-12).ToString("yyyy-MM-dd"));
        DoseReport(Today.AddMonths(-2));
        RecordRetention.SaveRule(RetentionRecordTypes.Client, null, 10, Today);

        Assert.Empty(RecordRetention.Review(Today, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Deleting_a_dose_report_unlinks_its_fetal_dose_request_with_an_audit_row()
    {
        var report = DoseReport(Today.AddYears(-1));
        var request = Insert("""
                             INSERT INTO FetalDoseRequests (RequestID, ExamDate, Exams, Urgency, CreatedDate, DoseReportID)
                             VALUES (77, '2026-01-01', 'CT', 'Routine', '2026-01-01', $r)
                             """, ("$r", report));

        Models.Dosimetry.DoseReports.Delete(report);

        Assert.Equal(0, Count("SELECT COUNT(*) FROM FetalDoseRequests WHERE DoseReportID IS NOT NULL"));
        Assert.Equal(1, Count("SELECT COUNT(*) FROM AuditLog WHERE Entity = 'FetalDoseRequest' AND EntityID = $id", ("$id", request.ToString())));
    }

    [Fact]
    public void A_hold_and_its_release_name_the_target_in_the_audit_trail_and_a_state_rule_with_no_client_is_flagged()
    {
        var id = LegalHolds.Place(_site.SiteID, null, null, null, "Litigation 2026-14", Today);
        LegalHolds.Release(id, "Case closed", Today);

        Assert.Equal(2, Count("SELECT COUNT(*) FROM AuditLog WHERE Entity = 'LegalHold' AND NewValue LIKE '%North Clinic%'"));
        Assert.Single(LegalHolds.Released());

        RecordRetention.SaveRule(RetentionRecordTypes.DoseReport, "Wyoming", 7, Today);
        RecordRetention.SaveRule(RetentionRecordTypes.DoseReport, "Alaska", 7, Today);
        Assert.Contains("Wyoming", Assert.Single(RecordRetention.Warnings(RecordRetention.Rules())));
    }
}
