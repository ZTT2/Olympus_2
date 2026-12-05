using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>The practice's dose notification levels (the notification-levels decision): storage, audit, access, parsing and how a report is checked.</summary>
public class DoseNotificationLevelsTests
{
    private static DoseReport Report(string examType, string key, double mgy) => new()
    {
        ExamType = examType, Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [key] = mgy }
    };

    [Fact]
    public void Every_exam_type_starts_with_no_level_set()
    {
        using var db = TestDatabase.Create();
        var all = DoseNotificationLevels.GetAll();
        Assert.Equal(DoseReport.ExamTypes.OrderBy(t => t), all.Keys.OrderBy(t => t));
        Assert.All(all.Values, Assert.Empty);
        Assert.Equal(DoseReport.ExamTypes, DoseNotificationLevels.Quantities.Select(q => q.ExamType));
    }

    [Fact]
    public void Levels_are_stored_lowest_first_audited_and_keep_one_row_with_a_uid_from_the_exam_type()
    {
        using var db = TestDatabase.Create();
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 5.0, 1, 3 });
        DoseNotificationLevels.Set("fluoroscopy", new[] { 1.0, 3 });
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 1.0, 3 });   // unchanged: no audit row
        DoseNotificationLevels.Set(DoseReport.Fetal, new[] { 50.0, 100 });
        DoseNotificationLevels.Set(DoseReport.Fetal, Array.Empty<double>());   // removed

        var all = DoseNotificationLevels.GetAll();
        Assert.Equal(new[] { 1.0, 3 }, all[DoseReport.Fluoroscopy]);
        Assert.Empty(all[DoseReport.Fetal]);

        using var c = db.Open();
        Assert.Equal(SyncUid.Deterministic("DoseNotificationLevels", "fluoroscopy"),
            Db.Query(c, "SELECT Uid FROM DoseNotificationLevels WHERE ExamType = 'Fluoroscopy'", r => r.Str(0)).Single());
        Assert.Equal(SyncStore.NotificationLevelsUid(" Fluoroscopy "), SyncStore.NotificationLevelsUid("fluoroscopy"));

        var rows = AuditTrail.For(DoseNotificationLevels.AuditEntity, DoseReport.Fluoroscopy);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal("Levels", r.Field));
        Assert.Contains(rows, r => r.OldValue is null && r.NewValue == "1; 3; 5");
        Assert.Contains(rows, r => r.OldValue == "1; 3; 5" && r.NewValue == "1; 3");
        Assert.Contains(AuditTrail.For(DoseNotificationLevels.AuditEntity, DoseReport.Fetal), r => r.OldValue == "50; 100" && r.NewValue is null);
    }

    [Fact]
    public void Only_an_administrator_sets_levels_and_bad_levels_are_refused()
    {
        using var db = TestDatabase.Create();
        try
        {
            GlobalConfig.currentUser = new User { UserId = 41, Username = "phys", AccessLevel = AccessLevels.Physicist };
            Assert.Throws<UnauthorizedAccessException>(() => DoseNotificationLevels.Set(DoseReport.Ct, new[] { 1000.0 }));
            GlobalConfig.currentUser = new User { UserId = 42, Username = "boss", AccessLevel = AccessLevels.Administrator };
            Assert.Throws<ArgumentException>(() => DoseNotificationLevels.Set(DoseReport.Ct, new[] { 0.0 }));
            Assert.Throws<ArgumentException>(() => DoseNotificationLevels.Set("MRI", new[] { 1.0 }));
            Assert.Throws<ArgumentException>(() => DoseNotificationLevels.Set(DoseReport.Ct, new[] { 1.0, 2, 3, 4, 5, 6 }));
            DoseNotificationLevels.Set(DoseReport.Ct, new[] { 1000.0 });
            Assert.Equal(new[] { 1000.0 }, DoseNotificationLevels.GetAll()[DoseReport.Ct]);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void Typed_levels_are_read_with_any_separator_and_problems_are_named()
    {
        using var culture = new InvariantCultureScope();
        Assert.Equal(new[] { 1.0, 3, 5 }, DoseNotificationLevels.ParseTyped("5; 1 , 3", out var none));
        Assert.Null(none);
        Assert.Empty(DoseNotificationLevels.ParseTyped("  ", out _)!);
        Assert.Null(DoseNotificationLevels.ParseTyped("1; lots", out var notNumber));
        Assert.Equal("'lots' is not a number.", notNumber);
        Assert.Null(DoseNotificationLevels.ParseTyped("1; 1", out var twice));
        Assert.Equal("Enter each level once.", twice);
        Assert.Null(DoseNotificationLevels.ParseTyped("-2", out var negative));
        Assert.Equal("Each level is a number above 0.", negative);
        Assert.Equal("1; 3; 5", DoseNotificationLevels.Display(new[] { 1.0, 3, 5 }));
    }

    [Fact]
    public void A_report_is_checked_on_its_level_quantity_in_the_levels_unit()
    {
        using var culture = new InvariantCultureScope();
        var fluoro = Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 1800);   // 1.8 Gy
        var levels = new[] { 1.0, 3, 5 };

        var above = DoseNotificationLevels.Check(fluoro, levels);
        Assert.Equal(DoseLevelState.Above, above.State);
        Assert.Equal(1.8, above.Value!.Value, 6);
        Assert.Equal("Above 1 Gy", above.ChipText);
        Assert.Equal("Above the 1 Gy notification level.", above.Sentence);

        Assert.Equal("Above 3 Gy", DoseNotificationLevels.Check(Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 3200), levels).ChipText);
        Assert.Equal("Below 1 Gy", DoseNotificationLevels.Check(Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 600), levels).ChipText);
        // Shown as 1.00 Gy, so it is at the level, not below it.
        Assert.True(DoseNotificationLevels.Check(Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 999.9), levels).IsAbove);

        var none = DoseNotificationLevels.Check(Report(DoseReport.Ct, DoseWorksheet.Dlp, 812), Array.Empty<double>());
        Assert.Equal(DoseLevelState.NoLevelSet, none.State);
        Assert.Equal("No level set", none.ChipText);
        Assert.Equal(812, none.Value);

        var noValue = DoseNotificationLevels.Check(new DoseReport { ExamType = DoseReport.Fetal }, new[] { 50.0 });
        Assert.Equal(DoseLevelState.NoValue, noValue.State);

        // Radiography compares the total of all exposures when there is one.
        var radiograph = Report(DoseReport.Radiography, DoseWorksheet.EsdPerExposure, 2);
        radiograph.Results[DoseWorksheet.EsdTotal] = 6;
        Assert.Equal(6, DoseNotificationLevels.QuantityFor(DoseReport.Radiography).ValueOf(radiograph));
    }

    [Fact]
    public void An_older_database_gets_the_table_and_a_row_written_before_sync_gets_its_uid()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open())
        {
            Db.Execute(c, "DROP TABLE DoseNotificationLevels");
            Db.Execute(c, "CREATE TABLE DoseNotificationLevels (ExamType TEXT NOT NULL PRIMARY KEY COLLATE NOCASE, Levels TEXT NOT NULL)");
            Db.Execute(c, "INSERT INTO DoseNotificationLevels (ExamType, Levels) VALUES ('CT', '1000')");
        }

        DatabaseSchema.EnsureCreated();
        DatabaseSchema.EnsureCreated();   // idempotent

        Assert.Equal(new[] { 1000.0 }, DoseNotificationLevels.GetAll()[DoseReport.Ct]);
        using var check = db.Open();
        Assert.Equal(SyncUid.Deterministic("DoseNotificationLevels", "ct"),
            Db.Query(check, "SELECT Uid FROM DoseNotificationLevels WHERE ExamType = 'CT'", r => r.Str(0)).Single());
        Assert.Equal("ExamType", SyncSchema.Find("DoseNotificationLevels")!.NaturalKey!.Single());
    }

    /// <summary>Runs a test in the invariant culture, so numbers are written with a point.</summary>
    private sealed class InvariantCultureScope : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentCulture;

        public InvariantCultureScope() => System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _before;
    }
}
