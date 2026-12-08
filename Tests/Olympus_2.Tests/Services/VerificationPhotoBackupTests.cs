using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>Shielding verification photos travel with automatic and manual backups (an assets ZIP beside each copy).</summary>
public class VerificationPhotoBackupTests
{
    private static void Reset()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        if (Directory.Exists(VerificationPhotoStore.Root)) Directory.Delete(VerificationPhotoStore.Root, recursive: true);
        BackupService.Settings.AutomaticBackups = true;
        BackupService.Settings.KeepCount = 10;
    }

    private static string AddPhoto(int verificationId, string name)
    {
        var folder = VerificationPhotoStore.FolderFor(verificationId);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4 });
        return path;
    }

    [Fact]
    public void Backups_write_the_verification_photos_beside_the_database_but_not_staged_ones()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            AddPhoto(5, "a.jpg");
            AddPhoto(6, "b.png");
            var staging = VerificationPhotoStore.StagingFolder("open-editor");
            Directory.CreateDirectory(staging);
            File.WriteAllBytes(Path.Combine(staging, "c.jpg"), new byte[] { 9 });

            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, new DateTime(2026, 11, 7, 10, 0, 0));
            Assert.True(backup.HasAssets);
            Assert.EndsWith(" assets.zip", backup.AssetsPath);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(backup.AssetsPath))
            {
                Assert.Equal(new[] { "Shielding/Verifications/5/a.jpg", "Shielding/Verifications/6/b.png", "olympus-assets.encrypted", "olympus-assets.manifest" },
                    zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));
                // Each photo is sealed with the installation's asset key (D300), not stored readable in the ZIP.
                using var entry = zip.GetEntry("Shielding/Verifications/5/a.jpg")!.Open();
                using var bytes = new MemoryStream();
                entry.CopyTo(bytes);
                Assert.True(AssetEncryption.IsSealed(bytes.ToArray()));
            }
            Assert.Single(BackupService.GetBackups());                                    // the ZIP isn't listed as a backup
        }
        finally
        {
            Reset();
        }
    }

    [Fact]
    public void Pruning_seals_a_plain_assets_zip_from_before_encryption_in_place()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            AddPhoto(5, "a.jpg");
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, new DateTime(2026, 11, 7, 10, 0, 0));
            // The ZIP as 2.53.0 wrote it: the photo readable, no encrypted marker.
            File.Delete(backup.AssetsPath);
            using (var plain = System.IO.Compression.ZipFile.Open(backup.AssetsPath, System.IO.Compression.ZipArchiveMode.Create))
            using (var stream = plain.CreateEntry("Shielding/Verifications/5/a.jpg").Open())
                stream.Write(new byte[] { 1, 2, 3, 4 });

            BackupService.Prune();

            using var zip = System.IO.Compression.ZipFile.OpenRead(backup.AssetsPath);
            Assert.NotNull(zip.GetEntry(BackupService.EncryptedEntry));
            using var entry = zip.GetEntry("Shielding/Verifications/5/a.jpg")!.Open();
            using var bytes = new MemoryStream();
            entry.CopyTo(bytes);
            Assert.True(AssetEncryption.IsSealed(bytes.ToArray()));
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, AssetEncryption.Open(AssetEncryption.Stored()!, bytes.ToArray(), "Shielding/Verifications/5/a.jpg"));
            Assert.Empty(Directory.GetFiles(BackupService.Folder, "*.partial"));
        }
        finally
        {
            Reset();
        }
    }

    [Fact]
    public void A_backup_without_photos_has_no_assets_file_and_pruning_removes_the_assets_with_their_backup()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            BackupService.Settings.KeepCount = 1;
            var bare = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 1));
            Assert.False(bare.HasAssets);

            AddPhoto(1, "a.jpg");
            var old = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 2));
            AddPhoto(2, "b.jpg");                                                        // changed photos: the newest gets a ZIP of its own
            var newest = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 3));
            Assert.True(old.HasAssets);
            BackupService.Prune();
            Assert.False(File.Exists(old.AssetsPath));
            Assert.True(newest.HasAssets);
        }
        finally
        {
            Reset();
        }
    }

    [AvaloniaFact]
    public void Backups_with_unchanged_photos_share_one_zip_that_outlives_the_backup_that_wrote_it()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            BackupService.Settings.KeepCount = 1;
            var photo = AddPhoto(1, "a.jpg");
            var first = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 2));
            var second = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 3));

            Assert.Equal(first.AssetsPath, second.AssetsPath);                             // one ZIP, referenced
            Assert.True(File.Exists(BackupService.AssetsReferencePathFor(second.Path)));
            Assert.False(File.Exists(BackupService.AssetsPathFor(second.Path)));

            BackupService.Prune();                                                        // the first backup goes, its ZIP stays
            Assert.False(File.Exists(first.Path));
            Assert.True(second.HasAssets);

            File.Delete(photo);
            BackupService.Restore(second.Path, DateTime.Now);
            Assert.True(File.Exists(photo));

            // The restore's safety copy still references the shared ZIP; once it is gone too, so is the ZIP.
            foreach (var safety in BackupService.GetBackups().Where(x => x.IsBeforeRestore)) File.Delete(safety.Path);
            File.WriteAllBytes(photo, new byte[] { 7 });                                  // changed: a new ZIP of its own
            var third = BackupService.CreateBackup(BackupService.AutomaticPrefix, new DateTime(2026, 11, 4));
            BackupService.Prune();
            Assert.Equal(BackupService.AssetsPathFor(third.Path), third.AssetsPath);
            Assert.Equal(new[] { Path.GetFileName(third.AssetsPath) },
                Directory.GetFiles(BackupService.Folder, "*" + BackupService.AssetsSuffix).Select(Path.GetFileName));
            Assert.Empty(Directory.GetFiles(BackupService.Folder, "*" + BackupService.AssetsReferenceSuffix));
        }
        finally
        {
            Reset();
        }
    }

    [AvaloniaFact]
    public void Restoring_a_backup_brings_back_its_photos()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            var photo = AddPhoto(3, "seam.jpg");
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            File.Delete(photo);

            BackupService.Restore(backup.Path, DateTime.Now);
            Assert.True(File.Exists(photo));
        }
        finally
        {
            Reset();
        }
    }

    [AvaloniaFact]
    public void Restoring_with_a_corrupt_assets_zip_still_restores_the_database()
    {
        using var db = TestDatabase.Create();
        Reset();
        try
        {
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            File.WriteAllText(backup.AssetsPath, "this is not a zip file");
            Assert.Throws<System.IO.InvalidDataException>(() => BackupService.RestoreAssets(backup.AssetsPath));

            var safety = BackupService.Restore(backup.Path, DateTime.Now);        // the bad ZIP is logged, not thrown

            Assert.True(File.Exists(safety.Path));
            Assert.Null(StartupTasks.IntegrityProblem);
        }
        finally
        {
            Reset();
        }
    }

    [Fact]
    public void Restoring_assets_ignores_entries_outside_the_included_folders()
    {
        Reset();
        var zipPath = Path.Combine(TestEnvironment.Root, $"assets_{Guid.NewGuid():N}.zip");
        try
        {
            using (var zip = System.IO.Compression.ZipFile.Open(zipPath, System.IO.Compression.ZipArchiveMode.Create))
            {
                zip.CreateEntry("Shielding/Verifications/9/ok.jpg");
                zip.CreateEntry("Sites/logo.png");
                zip.CreateEntry("Shielding/Verifications/../../../escape.txt");
            }

            Assert.Equal(1, BackupService.RestoreAssets(zipPath));
            Assert.True(File.Exists(Path.Combine(VerificationPhotoStore.FolderFor(9), "ok.jpg")));
            Assert.False(File.Exists(Path.Combine(GlobalConfig.assetsRoot, "Sites", "logo.png")));
        }
        finally
        {
            File.Delete(zipPath);
            Reset();
        }
    }
}
