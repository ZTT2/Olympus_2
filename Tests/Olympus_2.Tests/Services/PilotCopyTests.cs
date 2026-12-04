using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The pilot copy (D236): a copy of the database without dose reports, their audit entries or any trace of them in free pages;
/// the live database keeps everything; refused once the database syncs.
/// </summary>
public class PilotCopyTests
{
    private static int AddDoseReport(TestDatabase db, string mrn)
    {
        var (site, unit) = db.AddSiteAndUnit("North " + mrn, "SN-" + mrn);
        return DoseReports.Save(new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = mrn, PatientName = "Jane Patient", ExamDate = new DateTime(2026, 3, 2),
            Physicist = "Pat", Method = "Tables", Notes = "Notes", UnitIds = { unit.id!.Value }
        });
    }

    private static long Count(string path, string sql)
    {
        using var connection = new SqliteConnection(TestEnvironment.ConnectionStringFor(path));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    private static string Target() => Path.Combine(TestEnvironment.Root, $"pilot {Guid.NewGuid():N}.db");

    [Fact]
    public void The_copy_has_no_dose_reports_and_the_live_database_keeps_them()
    {
        using var db = TestDatabase.Create();
        AddDoseReport(db, "MRN-7001");
        AddDoseReport(db, "MRN-7002");
        var target = Target();

        Assert.Equal(2, PilotCopy.Write(target).DoseReports);

        Assert.Equal(0, Count(target, "SELECT COUNT(*) FROM DoseReports"));
        Assert.Equal(0, Count(target, "SELECT COUNT(*) FROM DoseReportUnits"));
        Assert.Equal(0, Count(target, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'DoseReport'"));
        Assert.Equal(2, Count(target, "SELECT COUNT(*) FROM Sites"));   // the rest is all there
        Assert.Equal(2, Count(GlobalConfig.currentDBPath, "SELECT COUNT(*) FROM DoseReports"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void The_copy_is_rebuilt_so_no_free_page_still_holds_a_dose_report()
    {
        using var db = TestDatabase.Create();
        AddDoseReport(db, "MRN-7003");
        var target = Target();
        PilotCopy.Write(target);

        Assert.Equal(0, Count(target, "PRAGMA freelist_count"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void A_database_that_syncs_makes_no_pilot_copy()
    {
        using var db = TestDatabase.Create();
        SyncSettings.Save(GlobalConfig.ConnectionString, new Uri("https://sync.example.org/"), "Laptop");
        var target = Target();

        var error = Assert.Throws<InvalidOperationException>(() => PilotCopy.Write(target));
        Assert.Equal(PilotCopy.ConnectedMessage, error.Message);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void The_suggested_file_name_has_the_date()
    {
        Assert.Equal("Olympus pilot copy 2026-12-11.db", AdminViewModel.PilotCopyName(new DateTime(2026, 12, 11, 9, 0, 0)));
    }

    [AvaloniaFact]
    public async Task The_copy_has_no_artifact_series_and_keeps_the_test_series()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var test = await UnitImagesTests.SaveCt(unit.id!.Value, "ACR – Head");
        var artifact = await UnitImagesTests.SaveCt(unit.id.Value, "Ring check", kind: SeriesKinds.Artifact, description: "Ring artifact");
        var target = Target();

        Assert.Equal(1, PilotCopy.Write(target).ArtifactSeries);

        Assert.Equal(0, Count(target, $"SELECT COUNT(*) FROM ImageSeries WHERE ID = {artifact.Id}"));
        Assert.Equal(0, Count(target, $"SELECT COUNT(*) FROM ImageSeriesFiles WHERE ImageSeriesID = {artifact.Id}"));
        Assert.Equal(0, Count(target, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ImageSeries' AND EntityID = '{artifact.Id}'"));
        Assert.Equal(1, Count(target, $"SELECT COUNT(*) FROM ImageSeries WHERE ID = {test.Id}"));
        Assert.Equal(2, Count(GlobalConfig.currentDBPath, "SELECT COUNT(*) FROM ImageSeries"));
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void Only_the_finished_copy_reaches_the_chosen_place_and_nothing_is_left_behind()
    {
        using var db = TestDatabase.Create();
        AddDoseReport(db, "MRN-7004");
        var target = Target();
        PilotCopy.Write(target);

        // The copy is built in the data folder and only the finished file is moved: nothing is left there or beside it.
        Assert.Empty(Directory.GetFiles(GlobalConfig.appFolder, "pilot copy *"));
        Assert.False(File.Exists(target + "-wal"));
        Assert.Equal(0, Count(target, "SELECT COUNT(*) FROM DoseReports"));
        SqliteConnection.ClearAllPools();
    }
}
