using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests;

/// <summary>
/// Local-only rows make no pending change (rev. 2 P4, design §4.2, D-7, D90): artifact image series with their files and
/// annotations, simulation studies and reconstructions, the audit entries about them, and the settings keys that don't sync.
/// </summary>
public sealed class LocalOnlyTrackingTests
{
    private static Dictionary<string, object?> With(string column, object? value) => new() { [column] = value };

    [Fact]
    public void An_artifact_series_its_files_and_annotations_make_no_pending_change_and_no_file_entry()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        SyncRows.Clear(c);
        var series = SyncRows.Insert(c, SyncSchema.Find("ImageSeries")!, With("Kind", "Artifact"));
        SyncRows.Insert(c, SyncSchema.Find("ImageSeriesFiles")!, new Dictionary<string, object?> { ["ImageSeriesID"] = series, ["RelativePath"] = "Images/1/a.dcm" });
        SyncRows.Insert(c, SyncSchema.Find("ImageAnnotations")!, With("ImageSeriesID", series));
        Db.Execute(c, "UPDATE ImageSeries SET Description = 'changed' WHERE rowid = $r", ("$r", series));

        Assert.Equal(0, SyncRows.Outbox(c));
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncAttachments"));
    }

    [Fact]
    public void A_series_that_is_not_an_artifact_is_tracked_with_its_files()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        SyncRows.Clear(c);
        var series = SyncRows.Insert(c, SyncSchema.Find("ImageSeries")!, With("Kind", "Phantom"));
        SyncRows.Insert(c, SyncSchema.Find("ImageSeriesFiles")!, new Dictionary<string, object?> { ["ImageSeriesID"] = series, ["RelativePath"] = "Images/1/b.dcm" });

        Assert.Equal(1, SyncRows.Outbox(c, "ImageSeries"));
        Assert.Equal(1, Db.ScalarLong(c, "SELECT COUNT(*) FROM SyncAttachments WHERE OwnerTable = 'ImageSeriesFiles' AND LocalPath = 'Images/1/b.dcm'"));
    }

    [Fact]
    public void Audit_entries_about_local_only_rows_stay_local()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        var artifact = SyncRows.Uid(c, "ImageSeries", SyncRows.Insert(c, SyncSchema.Find("ImageSeries")!, With("Kind", "Artifact")));
        var phantom = SyncRows.Uid(c, "ImageSeries", SyncRows.Insert(c, SyncSchema.Find("ImageSeries")!, With("Kind", "Phantom")));
        var audit = SyncSchema.Find("AuditLog")!;
        SyncRows.Clear(c);

        SyncRows.Insert(c, audit, new Dictionary<string, object?> { ["Entity"] = "ImageSeries", ["EntityUid"] = artifact });
        SyncRows.Insert(c, audit, new Dictionary<string, object?> { ["Entity"] = "SimulatedStudy", ["EntityUid"] = SyncUid.New() });
        Assert.Equal(0, SyncRows.Outbox(c));

        SyncRows.Insert(c, audit, new Dictionary<string, object?> { ["Entity"] = "ImageSeries", ["EntityUid"] = phantom });
        SyncRows.Insert(c, audit, new Dictionary<string, object?> { ["Entity"] = "Site", ["EntityUid"] = SyncUid.New() });
        Assert.Equal(2, SyncRows.Outbox(c, "AuditLog"));
    }

    [Fact]
    public void Simulated_studies_make_no_pending_change()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        SyncRows.Clear(c);
        var nulls = new Dictionary<string, object?> { ["PhantomID"] = null, ["SimulatedUnitID"] = null };   // built-in phantom and unit
        var study = SyncRows.Insert(c, SyncSchema.Find("SimulatedStudies")!, nulls);
        SyncRows.Insert(c, SyncSchema.Find("SimulationReconstructions")!,
            With("StudyID", Db.ScalarLong(c, "SELECT ID FROM SimulatedStudies WHERE rowid = $r", ("$r", study))));
        Assert.Equal(0, SyncRows.Outbox(c));
    }

    [Fact]
    public void Only_the_settings_keys_that_sync_are_tracked()
    {
        using var db = TestDatabase.Create(includeSuites: true);   // AppSettings comes with the suite tables
        using var c = db.Open();
        var settings = SyncSchema.Find("AppSettings")!;
        SyncRows.Clear(c);
        SyncRows.Insert(c, settings, With("Key", "SuiteSeedSomething"));
        Assert.Equal(0, SyncRows.Outbox(c));
        SyncRows.Insert(c, settings);   // DefaultReleaseID
        Assert.Equal(1, SyncRows.Outbox(c, "AppSettings"));
    }
}
