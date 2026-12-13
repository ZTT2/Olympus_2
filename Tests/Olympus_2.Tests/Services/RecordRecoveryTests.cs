using System.Security.Cryptography;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>Recover a Record… (ADM.19): the compare, the restore of a changed or deleted record with its child rows, the audit, sync and the refusals.</summary>
public class RecordRecoveryTests
{
    /// <summary>A backup of the current database in a folder of its own (not the shared Backups folder).</summary>
    private static string Backup()
    {
        var path = Path.Combine(TestEnvironment.Root, "record-recovery", Guid.NewGuid().ToString("N"), "Olympus backup test.db");
        BackupService.BackupTo(path);
        return path;
    }

    private static string UidOf(TestDatabase db, string table, long id) =>
        Db.Query(db.Open(), $"SELECT Uid FROM {table} WHERE ID = $id", r => r.GetString(0), ("$id", id)).Single();

    private static long Outbox(TestDatabase db, string table, string uid) =>
        Db.ScalarLong(db.Open(), "SELECT COUNT(*) FROM SyncOutbox WHERE TableName = $t AND RowUid = $u", ("$t", table), ("$u", uid));

    private static void ClearOutbox(TestDatabase db) => Db.Execute(db.Open(), "DELETE FROM SyncOutbox");

    [Fact]
    public void A_changed_unit_is_listed_as_changed_and_compared_field_by_field()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var (_, other) = db.AddSiteAndUnit("Other Hospital", "SN-2");
            var backup = Backup();
            unit.Room = "7";
            EquipmentManager.EditUnit(unit);

            var records = RecordRecovery.Records(backup, RecoveryKind.Unit);
            var uid = UidOf(db, "Units", unit.id!.Value);
            Assert.Equal(RecoveryState.Changed, records.Single(r => r.Uid == uid).State);
            Assert.Equal(RecoveryState.Same, records.Single(r => r.Uid == UidOf(db, "Units", other.id!.Value)).State);
            Assert.Equal("Test Hospital", records.Single(r => r.Uid == uid).Detail);

            var comparison = RecordRecovery.Compare(backup, RecoveryKind.Unit, uid);
            var changed = Assert.Single(comparison.Fields, f => f.Differs);
            Assert.Equal(("Room", "3", "7"), (changed.Column, changed.Backup, changed.Current));
            Assert.Equal("Test Hospital", comparison.Fields.Single(f => f.Column == "SiteID").Backup);   // a link shows its record's name
            Assert.True(comparison.CanRestore);
            Assert.Null(comparison.Refusal);
            Assert.Empty(comparison.Brings);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Restoring_a_changed_unit_takes_the_backup_values_audits_them_and_queues_the_unit_for_sync()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var backup = Backup();
            unit.Room = "7";
            unit.Notes = "Moved";
            EquipmentManager.EditUnit(unit);
            var uid = UidOf(db, "Units", unit.id!.Value);
            ClearOutbox(db);

            var comparison = RecordRecovery.Compare(backup, RecoveryKind.Unit, uid);
            var result = RecordRecovery.Restore(backup, comparison);

            var now = EquipmentManager.GetUnits().Single(u => u.id == unit.id);
            Assert.Equal("3", now.Room);
            Assert.Null(now.Notes);
            Assert.Equal(1, result.Records);
            Assert.Equal(1, Outbox(db, "Units", uid));
            var audit = AuditTrail.For("Unit", unit.id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Contains(audit, e => e.Action == AuditTrail.Changed && e.Field == "Room" && e.OldValue == "7" && e.NewValue == "3");
            var restored = Assert.Single(audit, e => e.Action == AuditTrail.Restored);
            Assert.StartsWith("Restored from backup taken ", restored.NewValue);
            Assert.Equal(RecoveryState.Same, RecordRecovery.Records(backup, RecoveryKind.Unit).Single(r => r.Uid == uid).State);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_deleted_unit_comes_back_with_its_uid_tests_results_and_follow_ups()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 3));
            TestIssues.OpenForTest(session.Id!.Value, "a", "Noise", TestIssues.Major, new DateTime(2026, 10, 4));
            var resultCount = Db.ScalarLong(db.Open(), "SELECT COUNT(*) FROM TestResults WHERE SessionID = $id", ("$id", session.Id));
            var unitUid = UidOf(db, "Units", unit.id!.Value);
            var sessionUid = UidOf(db, "TestSessions", session.Id.Value);
            var backup = Backup();
            var backupHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(backup)));
            EquipmentManager.DeleteUnit(unit.id);
            ClearOutbox(db);

            var listed = RecordRecovery.Records(backup, RecoveryKind.Unit).Single(r => r.Uid == unitUid);
            Assert.Equal(RecoveryState.Deleted, listed.State);
            var comparison = RecordRecovery.Compare(backup, RecoveryKind.Unit, unitUid);
            Assert.Equal(["1 test", "1 follow-up"], comparison.Brings);
            Assert.True(comparison.CanRestore);

            var result = RecordRecovery.Restore(backup, comparison);

            Assert.Equal(3, result.Records);
            using var c = db.Open();
            var unitId = Db.ScalarLong(c, "SELECT ID FROM Units WHERE Uid = $u", ("$u", unitUid));
            var sessionId = Db.ScalarLong(c, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", sessionUid));
            Assert.Equal(unitId, Db.ScalarLong(c, "SELECT UnitID FROM TestSessions WHERE ID = $id", ("$id", sessionId)));
            Assert.Equal(resultCount, Db.ScalarLong(c, "SELECT COUNT(*) FROM TestResults WHERE SessionID = $id", ("$id", sessionId)));
            Assert.Equal(1, Db.ScalarLong(c, "SELECT COUNT(*) FROM TestIssues WHERE SessionID = $id", ("$id", sessionId)));
            Assert.Equal(1, Outbox(db, "Units", unitUid));
            Assert.Equal(1, Outbox(db, "TestSessions", sessionUid));
            Assert.Contains(AuditTrail.For("Unit", unitId.ToString(System.Globalization.CultureInfo.InvariantCulture)), e => e.Action == AuditTrail.Restored);
            Assert.Contains(AuditTrail.For("TestSession", sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture)), e => e.Action == AuditTrail.Restored);
            Assert.NotNull(EquipmentManager.GetUnits().Single(u => u.id == unitId).LastTested);   // the unit's status is worked out again

            // The backup itself was only read.
            Assert.Equal(backupHash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(backup))));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_changed_test_gets_the_backup_results_back()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 3));
            var backup = Backup();
            using (var c = db.Open())
                Db.Execute(c, "UPDATE TestResults SET ResultValue = 999 WHERE SessionID = $id", ("$id", session.Id));
            var uid = UidOf(db, "TestSessions", session.Id!.Value);

            var comparison = RecordRecovery.Compare(backup, RecoveryKind.Test, uid);
            Assert.Equal(RecoveryState.Changed, comparison.Record.State);
            Assert.Contains("(different values)", comparison.Fields.Single(f => f.Column == "TestResults").Current);

            RecordRecovery.Restore(backup, comparison);

            Assert.Equal(0, Db.ScalarLong(db.Open(), "SELECT COUNT(*) FROM TestResults WHERE SessionID = $id AND ResultValue = 999", ("$id", session.Id)));
            Assert.Equal(RecoveryState.Same, RecordRecovery.Compare(backup, RecoveryKind.Test, uid).Record.State);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_signed_test_a_missing_unit_and_a_change_made_meanwhile_are_refused()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var signed = TestingTestData.CompleteSession(unit, new DateTime(2026, 10, 3));
            var backup = Backup();
            TestManager.Sign(signed.Id!.Value, "Tester", "PhD", new DateTime(2026, 10, 5));

            var comparison = RecordRecovery.Compare(backup, RecoveryKind.Test, UidOf(db, "TestSessions", signed.Id.Value));
            Assert.Contains("signed", comparison.Refusal);
            Assert.False(comparison.CanRestore);
            Assert.Throws<InvalidOperationException>(() => RecordRecovery.Restore(backup, comparison));

            // The unit changed after the compare: the restore asks for a new compare.
            var unitUid = UidOf(db, "Units", unit.id!.Value);
            unit.Room = "7";
            EquipmentManager.EditUnit(unit);
            var seen = RecordRecovery.Compare(backup, RecoveryKind.Unit, unitUid);
            unit.Room = "8";
            EquipmentManager.EditUnit(unit);
            var error = Assert.Throws<InvalidOperationException>(() => RecordRecovery.Restore(backup, seen));
            Assert.Equal(RecordRecovery.ChangedMeanwhile, error.Message);
            Assert.Equal("8", EquipmentManager.GetUnits().Single(u => u.id == unit.id).Room);

            // A test whose unit is gone waits for the unit.
            var (_, second) = db.AddSiteAndUnit("Second Hospital", "SN-2");
            var draft = TestingTestData.CompleteSession(second, new DateTime(2026, 10, 3), status: TestSession.Draft);
            var draftUid = UidOf(db, "TestSessions", draft.Id!.Value);
            var later = Backup();
            EquipmentManager.DeleteUnit(second.id);
            var orphan = RecordRecovery.Compare(later, RecoveryKind.Test, draftUid);
            Assert.Equal(RecordRecovery.MissingParent("Units"), orphan.Refusal);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Only_an_administrator_reads_or_restores_a_record_from_a_backup()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit();
        var backup = Backup();
        var uid = UidOf(db, "Units", unit.id!.Value);
        var seen = RecordRecovery.Compare(backup, RecoveryKind.Unit, uid);
        GlobalConfig.currentUser = TestUsers.AddAccount("phys.recover", AccessLevels.Physicist);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => RecordRecovery.Records(backup, RecoveryKind.Unit));
            Assert.Throws<UnauthorizedAccessException>(() => RecordRecovery.Compare(backup, RecoveryKind.Unit, uid));
            Assert.Throws<UnauthorizedAccessException>(() => RecordRecovery.Restore(backup, seen));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_dialog_asks_first_and_restores_the_backup_version_or_keeps_the_current_one()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var (_, unit) = db.AddSiteAndUnit();
            var path = Backup();
            unit.Room = "7";
            EquipmentManager.EditUnit(unit);
            var info = new BackupInfo(path, DateTime.Now, new FileInfo(path).Length);

            var vm = new RecoverRecordViewModel(new DialogManager(), [info], info);
            var record = Assert.Single(vm.Records);
            Assert.Equal(RecoveryState.Changed, record.State);
            vm.SelectedRecord = record;
            Assert.True(vm.IsConflict);
            Assert.Equal("Restore Backup Version", vm.PrimaryText);
            Assert.Equal(2, vm.Table!.ItemCount);
            Assert.Contains(vm.Table.Rows, r => r.Field.Key == "Room" && r.IsDifferent);

            vm.KeepCurrentCommand.Execute(null);
            Assert.Null(vm.SelectedRecord);
            Assert.Equal("7", EquipmentManager.GetUnits().Single(u => u.id == unit.id).Room);

            vm.SelectedRecord = vm.Records.Single();
            vm.RestoreCommand.Execute(null);
            Assert.Equal("3", EquipmentManager.GetUnits().Single(u => u.id == unit.id).Room);
            Assert.Equal(1, vm.Restored);
            Assert.Empty(vm.Records);   // now the same as the backup: hidden by "Only deleted or changed"
            Assert.Contains("backup's values", vm.Message);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
