using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Saves that fail part-way leave no lost or wrong data (REVIEW.md findings 3, 5, 6 and 11): the exit backup sees
/// write-ahead-log changes, staged verification photos survive a failed move, a unit photo never replaces another
/// unit's photo, and a calendar task can be saved again after a rolled-back insert.
/// </summary>
public class SaveFailureRecoveryTests
{
    // ------------------------------------------------------------------ 3: exit backup and the write-ahead log

    [Fact]
    public void Exit_backup_sees_changes_that_are_only_in_the_write_ahead_log()
    {
        using var db = TestDatabase.Create();
        SqliteConnection.ClearAllPools();
        Assert.StartsWith(TestEnvironment.Root, Path.GetFullPath(BackupService.Folder));   // never a real backup folder
        var automatic = BackupService.Settings.AutomaticBackups;
        var onExit = BackupService.Settings.BackupOnExit;
        try
        {
            if (Directory.Exists(BackupService.Folder))
                foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
            BackupService.Settings.AutomaticBackups = true;
            BackupService.Settings.BackupOnExit = true;
            var backupTime = DateTime.Now.AddMinutes(-5);
            BackupService.CreateBackup(BackupService.AutomaticPrefix, backupTime);

            // A pooled connection stays open, so the commit stays in the -wal file (no checkpoint).
            using var open = Db.Open();
            db.AddSiteAndUnit("Late Site", "SN-LATE");
            var wal = GlobalConfig.currentDBPath + "-wal";
            Assert.True(File.Exists(wal));
            File.SetLastWriteTime(GlobalConfig.currentDBPath, backupTime.AddMinutes(-1));   // the database file looks unchanged
            File.SetLastWriteTime(wal, DateTime.Now);

            var backup = BackupService.RunExitBackup(DateTime.Now);
            Assert.NotNull(backup);                                    // before the fix: skipped
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = backup!.Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            copy.Open();
            using var cmd = copy.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Units WHERE SerialNumber = 'SN-LATE'";
            Assert.Equal(1L, (long)cmd.ExecuteScalar()!);
    
        }
        finally
        {
            BackupService.Settings.AutomaticBackups = automatic;
            BackupService.Settings.BackupOnExit = onExit;
        }
    }

    // ------------------------------------------------------------------ 5: staged verification photos

    private static ShieldingVerification NewVerification(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var design = ShieldingManager.GetDesign(designId)!;
        return new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            ReadingUnit = ReadingUnits.MicroSievertPerHour, Background = 0.1,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
    }

    [Fact]
    public void A_staged_photo_that_could_not_be_moved_survives_closing_the_editor()
    {
        using var db = TestDatabase.Create();
        if (Directory.Exists(VerificationPhotoStore.Root)) Directory.Delete(VerificationPhotoStore.Root, recursive: true);
        var source = Path.Combine(TestEnvironment.Root, $"{Guid.NewGuid():N}-photo.png");
        File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });

        var v = NewVerification(db);
        var stagedPath = VerificationPhotoStore.Import(source, null, "editor-1");
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = stagedPath });
        var staged = GlobalConfig.ResolveAssetPath(stagedPath)!;

        int notPlaced;
        using (new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None))   // the move fails
            notPlaced = ShieldingVerificationManager.Save(v);
        Assert.Equal(1, notPlaced);
        Assert.Contains(Path.GetFullPath(staged), ShieldingVerificationManager.StagedPhotoFiles());

        // Closing the editor deletes its staging folder, except the file the stored photo refers to.
        VerificationPhotoStore.DeleteStaging("editor-1", ShieldingVerificationManager.StagedPhotoFiles());
        Assert.True(File.Exists(staged));                           // before the fix: deleted, the only copy
        VerificationPhotoStore.CleanStaleStaging(TimeSpan.Zero, ShieldingVerificationManager.StagedPhotoFiles());
        Assert.True(File.Exists(staged));

        // The next save moves it into the verification's folder.
        var stored = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Equal(0, ShieldingVerificationManager.Save(stored));
        var placed = GlobalConfig.ResolveAssetPath(ShieldingVerificationManager.Get(v.Id!.Value)!.Photos.Single().FilePath);
        Assert.NotNull(placed);
        Assert.StartsWith(Path.GetFullPath(VerificationPhotoStore.FolderFor(v.Id!.Value)), Path.GetFullPath(placed!));
        Assert.Empty(ShieldingVerificationManager.StagedPhotoFiles());
    }

    [Fact]
    public void A_staged_photo_is_put_back_when_its_new_path_cannot_be_stored()
    {
        using var db = TestDatabase.Create();
        if (Directory.Exists(VerificationPhotoStore.Root)) Directory.Delete(VerificationPhotoStore.Root, recursive: true);
        var source = Path.Combine(TestEnvironment.Root, $"{Guid.NewGuid():N}-photo.png");
        File.WriteAllBytes(source, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });

        var v = NewVerification(db);
        var stagedPath = VerificationPhotoStore.Import(source, null, "editor-2");
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = stagedPath });
        var staged = GlobalConfig.ResolveAssetPath(stagedPath)!;

        Db.Execute("CREATE TRIGGER ZzPhotoPathFails BEFORE UPDATE OF FilePath ON ShieldingVerificationPhotos BEGIN SELECT RAISE(ABORT, 'no'); END");
        try
        {
            Assert.ThrowsAny<SqliteException>(() => ShieldingVerificationManager.Save(v));
        }
        finally
        {
            Db.Execute("DROP TRIGGER ZzPhotoPathFails");
        }

        // The row still names the staged file, so the file must still be there (before the fix: moved away, photo unreachable).
        var stored = ShieldingVerificationManager.Get(v.Id!.Value)!.Photos.Single();
        Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(stored.FilePath)));
        Assert.True(File.Exists(staged));
    }

    // ------------------------------------------------------------------ 6: unit photos

    private static WriteableBitmap NewBitmap() =>
        new(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    [AvaloniaFact]
    public void A_unit_photo_never_replaces_another_units_photo()
    {
        using var db = TestDatabase.Create();
        var (site, unitA) = db.AddSiteAndUnit("Photo Site", "SN-A");
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = "SN-B"
        });
        var unitB = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-B");
        Directory.CreateDirectory(GlobalConfig.assetPath_Units);
        var photoB = Path.Combine(GlobalConfig.assetPath_Units, $"{site.SiteID}_SN-B.png");   // the old file name
        File.WriteAllBytes(photoB, new byte[] { 1, 2, 3 });
        unitB.PhotoPath = GlobalConfig.ToStoredAssetPath(photoB);
        EquipmentManager.EditUnit(unitB);

        // A failed save leaves no new file and keeps the stored path.
        DeleteChecks.Run(db, "CREATE TRIGGER block_unit_update BEFORE UPDATE ON Units BEGIN SELECT RAISE(ABORT, 'blocked'); END");
        var filesBefore = Directory.GetFiles(GlobalConfig.assetPath_Units).Length;
        var failing = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(unitA.id!.Value));
        failing.SetPhoto(NewBitmap());
        failing.SaveCommand.Execute(null);
        Assert.True(failing.HasValidationMessage);
        Assert.Equal(filesBefore, Directory.GetFiles(GlobalConfig.assetPath_Units).Length);
        Assert.Null(EquipmentManager.GetUnit(unitA.id!.Value)!.PhotoPath);
        DeleteChecks.Run(db, "DROP TRIGGER block_unit_update");

        // Older data: unit A shares unit B's serial number (an edit may no longer move a unit onto another's serial, so the
        // set-up writes it directly). A still saves with a new photo: B's photo stays as it was.
        DeleteChecks.Run(db, $"UPDATE Units SET SerialNumber = 'SN-B' WHERE ID = {unitA.id}");
        var editor = new UnitEditorViewModel(new DialogManager(), site, EquipmentManager.GetUnit(unitA.id!.Value)) { SerialNumber = "SN-B" };
        editor.SetPhoto(NewBitmap());
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(photoB));       // before the fix: overwritten
        var pathA = EquipmentManager.GetUnit(unitA.id!.Value)!.PhotoPath;
        Assert.NotEqual(unitB.PhotoPath, pathA);
        Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(pathA)));
    }

    [AvaloniaFact]
    public void A_refused_site_save_leaves_other_sites_photos_and_its_own_photo_path_alone()
    {
        using var db = TestDatabase.Create();
        var (siteA, _) = db.AddSiteAndUnit("Photo Site A", "SN-A");
        var (siteB, _) = db.AddSiteAndUnit("Photo Site B", "SN-B");   // the same state: the same file name once renamed
        Directory.CreateDirectory(GlobalConfig.assetPath_Sites);
        var photoA = Path.Combine(GlobalConfig.assetPath_Sites, $"Photo Site A_{siteA.State}.png");
        File.WriteAllBytes(photoA, new byte[] { 1, 2, 3 });
        var stored = EquipmentManager.GetSite(siteA.SiteID!.Value)!;
        stored.PhotoPath = GlobalConfig.ToStoredAssetPath(photoA);
        Assert.True(EquipmentManager.EditSite(stored));
        var filesBefore = Directory.GetFiles(GlobalConfig.assetPath_Sites).Length;

        var editor = new SiteEditorViewModel(new DialogManager(), EquipmentManager.GetSite(siteB.SiteID!.Value)) { Name = "Photo Site A" };
        editor.SetPhoto(NewBitmap());
        editor.SaveCommand.Execute(null);

        Assert.Contains("already exists", editor.ValidationMessage);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(photoA));   // before the fix: overwritten
        Assert.Equal(filesBefore, Directory.GetFiles(GlobalConfig.assetPath_Sites).Length);
        Assert.Null(EquipmentManager.GetSite(siteB.SiteID.Value)!.PhotoPath);
        Assert.Equal("Photo Site B", EquipmentManager.GetSite(siteB.SiteID.Value)!.Name);
    }

    // ------------------------------------------------------------------ 11: calendar task after a rollback

    [Fact]
    public void A_task_whose_insert_was_rolled_back_saves_once_on_retry()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var physicist = UserManager.GetUser(UserManager.AddUser(
            new User { Username = "cal.retry", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "retry-pass"))!;
        var day = DateTime.Today;
        var task = new CalendarTask
        {
            Name = "Retry task", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = physicist.UserId!.Value
        };
        var attachment = new TaskAttachment { FileName = "notes.txt", ContentType = "text/plain", Data = new byte[] { 1 } };

        DeleteChecks.Run(db, "CREATE TRIGGER block_attachment BEFORE INSERT ON CalendarTaskAttachments BEGIN SELECT RAISE(ABORT, 'blocked'); END");
        Assert.Throws<SqliteException>(() => CalendarTaskRepository.SaveTask(task, [attachment], [], physicist));
        Assert.Equal(0, task.Id);                                   // before the fix: the rolled-back row's id
        DeleteChecks.Run(db, "DROP TRIGGER block_attachment");

        var id = CalendarTaskRepository.SaveTask(task, [attachment], [], physicist);   // a physicist may still create it
        Assert.Equal(id, task.Id);
        Assert.Single(CalendarTaskRepository.GetTasksForDay(day, physicist));
    }

    [Fact]
    public void Updating_a_task_that_no_longer_exists_fails()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var day = DateTime.Today;
        var task = new CalendarTask
        {
            Id = 4242, Name = "Gone", StartAt = day.AddHours(9), EndAt = day.AddHours(10), AssignedUserId = admin.UserId!.Value
        };

        Assert.ThrowsAny<Exception>(() => CalendarTaskRepository.SaveTask(task, [], [], admin));
        Assert.Empty(CalendarTaskRepository.GetTasksForDay(day, admin));
    }
}
