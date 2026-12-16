using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Incremental asset backup (plan B, Task B13; spec §6 and §8).</summary>
public class AssetBackupTests
{
    public AssetBackupTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A few files of this test's own under the asset folder, removed on dispose.</summary>
    private sealed class Sample : IDisposable
    {
        public string Folder { get; } = Path.Combine(GlobalConfig.assetPath_Units, "backup-test-" + Guid.NewGuid().ToString("N")[..8]);
        public string RelativeFolder => Path.GetRelativePath(GlobalConfig.assetsRoot, Folder);
        public List<string> Files { get; } = new();

        public Sample(int count = 3)
        {
            Directory.CreateDirectory(Folder);
            for (var i = 0; i < count; i++) Files.Add(Write($"photo{i}.jpg", $"photo {i} " + new string('x', 100 * (i + 1))));
        }

        public string Write(string name, string content)
        {
            var path = Path.Combine(Folder, name);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            try { Directory.Delete(Folder, true); } catch (IOException) { }
        }
    }

    /// <summary>The sealed copy of an asset file in the backup (D300).</summary>
    private static string Target(string destination, string source) =>
        Path.Combine(destination, AssetBackupService.DestinationFolderName, Path.GetRelativePath(GlobalConfig.assetsRoot, source)) + AssetEncryption.EncryptedSuffix;

    /// <summary>The plain bytes of a sealed copy, opened with this installation's asset keys.</summary>
    private static byte[] Opened(string sealedCopy)
    {
        var folder = Path.DirectorySeparatorChar + AssetBackupService.DestinationFolderName + Path.DirectorySeparatorChar;
        var relative = sealedCopy[(sealedCopy.IndexOf(folder, StringComparison.Ordinal) + folder.Length)..^AssetEncryption.EncryptedSuffix.Length];
        return AssetEncryption.Open(AssetEncryption.Stored()!, File.ReadAllBytes(sealedCopy), AssetEncryption.PathContext(relative));
    }

    private static int SourceFileCount() => Directory.Exists(GlobalConfig.assetsRoot)
        ? Directory.EnumerateFiles(GlobalConfig.assetsRoot, "*", SearchOption.AllDirectories)
            .Count(f => !Path.GetRelativePath(GlobalConfig.assetsRoot, f).Replace('\\', '/').StartsWith("Images/.staging/", StringComparison.Ordinal))
        : 0;

    private static Task<AssetBackupResult> Run(string destination) =>
        AssetBackupService.RunAsync(destination, null, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Two_practices_on_one_backup_drive_keep_their_own_folder()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        Assert.Equal(AssetBackupService.DestinationFolderName, AssetBackupService.FolderName);   // the first keeps the name it always had
        await Run(dest.Path);
        var first = Target(dest.Path, sample.Files[0]);
        var before = File.ReadAllBytes(first);

        var north = new PracticeEntry("0123456789abcdef", "North");
        using (Practices.UseForTests(null, new PracticeList([new PracticeEntry(PracticeStore.FirstId, "South"), north], north.Id)))
        {
            Assert.Null(AssetBackupService.RestoreFolder(dest.Path));   // the other practice's backup is not taken for this one
            File.WriteAllText(sample.Files[0], "another practice");
            Assert.True((await Run(dest.Path)).Completed);
            Assert.Equal(Path.Combine(dest.Path, "Olympus Assets 0123456789abcdef"), AssetBackupService.RestoreFolder(dest.Path));
        }

        Assert.Equal(before, File.ReadAllBytes(first));
        // A folder with another id (the practice's old computer) can be chosen itself.
        Assert.Equal(Path.Combine(dest.Path, "Olympus Assets 0123456789abcdef"), AssetBackupService.RestoreFolder(Path.Combine(dest.Path, "Olympus Assets 0123456789abcdef")));
    }

    [Fact]
    public async Task First_run_copies_everything()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        var before = DateTime.UtcNow.AddSeconds(-1);

        var result = await Run(dest.Path);

        Assert.True(result.Completed, string.Join("; ", result.Errors));
        Assert.Empty(result.Errors);
        Assert.Equal(SourceFileCount(), result.Copied + result.Skipped);
        Assert.Equal(SourceFileCount(), result.Copied);
        foreach (var f in sample.Files)
        {
            Assert.True(AssetEncryption.IsSealed(File.ReadAllBytes(Target(dest.Path, f))));
            Assert.Equal(File.ReadAllBytes(f), Opened(Target(dest.Path, f)));
            Assert.Equal(File.GetLastWriteTimeUtc(f), File.GetLastWriteTimeUtc(Target(dest.Path, f)));
        }
        Assert.True(BackupService.Settings.LastAssetBackup >= before);
        Assert.Empty(Directory.EnumerateFiles(dest.Path, "*" + AssetBackupService.PartialSuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Second_run_copies_only_changed_files()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        await Run(dest.Path);

        File.WriteAllText(sample.Files[1], "changed photo, a different size");
        var added = sample.Write("new.jpg", "new");
        var second = await Run(dest.Path);

        Assert.True(second.Completed);
        Assert.Equal(2, second.Copied);
        Assert.Equal(SourceFileCount() - 2, second.Skipped);
        Assert.Equal("changed photo, a different size", System.Text.Encoding.UTF8.GetString(Opened(Target(dest.Path, sample.Files[1]))));
        Assert.True(File.Exists(Target(dest.Path, added)));
        Assert.Equal(0, (await Run(dest.Path)).Copied);
    }

    [Fact]
    public async Task Nothing_is_deleted_at_the_destination()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        var own = Path.Combine(dest.Path, "someone else's file.txt");
        File.WriteAllText(own, "keep me");
        var stray = Path.Combine(dest.Path, AssetBackupService.DestinationFolderName, sample.RelativeFolder, "stray.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(stray)!);
        File.WriteAllText(stray, "only at the destination");
        await Run(dest.Path);

        File.Delete(sample.Files[0]);
        var result = await Run(dest.Path);

        Assert.True(result.Completed);
        Assert.True(File.Exists(own));
        Assert.True(File.Exists(stray + AssetEncryption.EncryptedSuffix), "A plain file left in the backup is kept, sealed.");
        Assert.False(File.Exists(stray));
        Assert.Equal("only at the destination"u8.ToArray(), Opened(stray + AssetEncryption.EncryptedSuffix));
        Assert.True(File.Exists(Target(dest.Path, sample.Files[0])), "A file deleted from the asset folder stays in the backup.");
    }

    [Fact]
    public async Task A_sealed_copy_from_before_path_binding_is_sealed_again()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample(1);
        using var dest = new TempFolder();
        await Run(dest.Path);
        var copy = Target(dest.Path, sample.Files[0]);
        var bytes = File.ReadAllBytes(copy);
        "OLYA1"u8.CopyTo(bytes);   // the first form's magic: the run can't open it now, so it must write it again
        File.WriteAllBytes(copy, bytes);
        File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(sample.Files[0]));

        var result = await Run(dest.Path);

        Assert.True(result.Completed, string.Join("; ", result.Errors));
        Assert.Equal(1, result.Copied);
        Assert.Equal(File.ReadAllBytes(sample.Files[0]), Opened(copy));
    }

    [Fact]
    public async Task A_plain_file_beside_sealed_copies_is_not_restored()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample(1);
        using var dest = new TempFolder();
        await Run(dest.Path);
        var planted = Path.Combine(dest.Path, AssetBackupService.DestinationFolderName, sample.RelativeFolder, "planted.jpg");
        File.WriteAllText(planted, "not from this backup");
        // Other tests share the asset folder, so the backup can hold more than this sample.
        var sealedCopies = Directory.EnumerateFiles(Path.Combine(dest.Path, AssetBackupService.DestinationFolderName), "*" + AssetEncryption.EncryptedSuffix, SearchOption.AllDirectories).Count();

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var result = await AssetBackupService.RestoreAsync(dest.Path, null, TestContext.Current.CancellationToken);

            Assert.False(result.Completed);
            Assert.Contains(result.Errors, e => e.Contains("planted.jpg") && e.Contains("not encrypted"));
            Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(sample.Files[0])!, "planted.jpg")));
            Assert.Equal(sealedCopies, result.Copied + result.Skipped);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public async Task A_destination_inside_the_asset_folder_is_refused_before_anything_is_created()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();

        var result = await Run(sample.Folder);

        Assert.False(result.Completed);
        Assert.Equal(0, result.Copied);
        Assert.Equal(AssetBackupService.InsideAssets(sample.Folder), Assert.Single(result.Errors));
        Assert.False(Directory.Exists(Path.Combine(sample.Folder, AssetBackupService.DestinationFolderName)));
    }

    [Theory]
    [InlineData(@"C:\Data\Assets\Olympus Assets", @"C:\Data\Assets", true)]       // backup inside the assets
    [InlineData(@"C:\Data\Olympus Assets", @"C:\Data\Olympus Assets\Assets", true)] // assets inside the backup
    [InlineData(@"C:\Data\Assets\", @"c:\data\assets", true)]                      // the same folder
    [InlineData(@"C:\Data\Assets2\Olympus Assets", @"C:\Data\Assets", false)]       // a name that only starts the same
    [InlineData(@"D:\Backup\Olympus Assets", @"C:\Data\Assets", false)]
    public void Overlapping_folders_are_found(string backupRoot, string assetsRoot, bool overlaps)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Drive-letter paths; the portable rows are in Overlapping_folders_are_found_on_any_platform.");
        Assert.Equal(overlaps, AssetBackupService.Overlaps(backupRoot, assetsRoot));
    }

    [Theory]
    [InlineData("Assets/Olympus Assets", "Assets", true)]        // backup inside the assets
    [InlineData("Olympus Assets", "Olympus Assets/Assets", true)] // assets inside the backup
    [InlineData("Assets/", "Assets", true)]                      // the same folder (trailing separator)
    [InlineData("Assets2/Olympus Assets", "Assets", false)]      // a name that only starts the same
    [InlineData("Backup/Olympus Assets", "Data/Assets", false)]
    public void Overlapping_folders_are_found_on_any_platform(string backupRoot, string assetsRoot, bool overlaps)
    {
        var root = Path.Combine(TestEnvironment.Root, "overlap");
        string Under(string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal(overlaps, AssetBackupService.Overlaps(Under(backupRoot), Under(assetsRoot)));
    }

    [Fact]
    public async Task Unavailable_destination_is_reported()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        var original = BackupService.Settings.LastAssetBackup;
        var last = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        BackupService.Settings.LastAssetBackup = last;
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), "OlympusTests", "no-such-drive-" + Guid.NewGuid().ToString("N"), "Backups");

            var result = await Run(missing);

            Assert.False(result.Completed);
            Assert.Equal(0, result.Copied);
            Assert.Equal($"The backup folder isn't available: {missing}", Assert.Single(result.Errors));
            Assert.Equal(last, BackupService.Settings.LastAssetBackup);
            Assert.False(Directory.Exists(missing));
            Assert.Contains(AuditTrail.For(AssetBackupService.Entity, "Run"), a => a.NewValue!.Contains("not complete"));
        }
        finally
        {
            BackupService.Settings.LastAssetBackup = original;
        }
    }

    [Fact]
    public async Task A_file_that_fails_leaves_the_run_incomplete()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        // A folder where a file must go: the copy of that one file fails, the rest are copied.
        Directory.CreateDirectory(Target(dest.Path, sample.Files[2]));
        var original = BackupService.Settings.LastAssetBackup;
        var last = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        BackupService.Settings.LastAssetBackup = last;
        try
        {
            var result = await Run(dest.Path);

            Assert.False(result.Completed);
            Assert.Contains(result.Errors, e => e.Contains("photo2.jpg"));
            Assert.True(File.Exists(Target(dest.Path, sample.Files[0])));
            Assert.Equal(last, BackupService.Settings.LastAssetBackup);
        }
        finally
        {
            BackupService.Settings.LastAssetBackup = original;
        }
    }

    [Fact]
    public async Task Staging_folder_is_skipped()
    {
        using var db = TestDatabase.Create();
        using var dest = new TempFolder();
        var staging = Path.Combine(GlobalConfig.assetPath_Images, ".staging", "backup-test-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(staging);
        File.WriteAllText(Path.Combine(staging, "0001.dcm"), "half-saved");
        try
        {
            await Run(dest.Path);
            Assert.False(Directory.Exists(Path.Combine(dest.Path, AssetBackupService.DestinationFolderName, "Images", ".staging")));
        }
        finally
        {
            Directory.Delete(staging, true);
        }
    }

    [Fact]
    public async Task In_flight_tmp_files_are_not_copied()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        var temp = sample.Write("scan.0123456789abcdef.tmp", "half-written");

        await Run(dest.Path);

        Assert.False(File.Exists(Target(dest.Path, temp)));
        Assert.True(File.Exists(Target(dest.Path, sample.Files[0])));
    }

    [Fact]
    public async Task Run_is_audited_and_clients_are_refused()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();

        var result = await Run(dest.Path);

        var entry = Assert.Single(AuditTrail.For(AssetBackupService.Entity, "Run"));
        Assert.Contains($"{result.Copied} copied", entry.NewValue);
        Assert.DoesNotContain(dest.Path, entry.NewValue);   // destination paths may name people; the log has them

        var client = UserManager.GetUser(UserManager.AddUser(new User { Username = "client.backup", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass"))!;
        GlobalConfig.currentUser = client;
        try
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Run(dest.Path));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public async Task Runs_after_automatic_backup_only_when_ticked()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        BackupService.Settings.AssetBackupFolder = dest.Path;
        BackupService.Settings.AssetBackupAfterAutomatic = false;
        try
        {
            Assert.Null(await AssetBackupService.RunAfterAutomaticBackupAsync(TestContext.Current.CancellationToken));

            BackupService.Settings.AssetBackupAfterAutomatic = true;
            var result = await AssetBackupService.RunAfterAutomaticBackupAsync(TestContext.Current.CancellationToken);
            Assert.True(result?.Completed);
        }
        finally
        {
            BackupService.Settings.AssetBackupFolder = null;
            BackupService.Settings.AssetBackupAfterAutomatic = false;
        }
    }

    [Fact]
    public async Task Start_up_asset_backup_runs_when_a_client_account_is_signed_in()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample();
        using var dest = new TempFolder();
        var client = UserManager.GetUser(UserManager.AddUser(new User { Username = "client.startup", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass"))!;
        var lastAssetBackup = BackupService.Settings.LastAssetBackup;
        BackupService.Settings.AssetBackupFolder = dest.Path;
        BackupService.Settings.AssetBackupAfterAutomatic = true;
        GlobalConfig.currentUser = client;
        try
        {
            var result = await AssetBackupService.RunAfterAutomaticBackupAsync(TestContext.Current.CancellationToken, systemTask: true);
            Assert.True(result?.Completed);

            // The same call as a signed-in client account's own request is still refused.
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                AssetBackupService.RunAsync(dest.Path, null, TestContext.Current.CancellationToken));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            BackupService.Settings.AssetBackupFolder = null;
            BackupService.Settings.AssetBackupAfterAutomatic = false;
            BackupService.Settings.LastAssetBackup = lastAssetBackup;
        }
    }

    [AvaloniaFact]
    public async Task Admin_backs_up_assets_now()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        using var sample = new Sample();
        using var dest = new TempFolder();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        BackupService.Settings.LastAssetBackup = null;
        BackupService.Settings.AssetBackupFolder = null;
        try
        {
            var admin = new AdminViewModel();
            Assert.False(admin.AssetBackup.BackUpAssetsNowCommand.CanExecute(null));
            Assert.Contains("No asset backup yet", admin.AssetBackup.AssetBackupSummary);
            admin.AssetBackup.AssetBackupFolder = dest.Path;
            Assert.Equal(dest.Path, BackupService.Settings.AssetBackupFolder);
            Assert.True(admin.AssetBackup.BackUpAssetsNowCommand.CanExecute(null));

            await admin.AssetBackup.BackUpAssetsNowCommand.ExecuteAsync(null);

            Assert.True(File.Exists(Target(dest.Path, sample.Files[0])));
            Assert.Contains("Last asset backup", admin.AssetBackup.AssetBackupSummary);
            await admin.AssetBackup.RefreshAssetStorageAsync();
            Assert.Contains("Image series", admin.AssetBackup.AssetStorageText);

            var window = new Avalonia.Controls.Window { Width = 1400, Height = 1000, Content = new Olympus_2.Views.AdminView { DataContext = admin } };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.Close();
        }
        finally
        {
            BackupService.Settings.AssetBackupFolder = null;
            BackupService.SaveSettings();
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public async Task A_plain_copy_from_before_encryption_is_replaced_by_a_sealed_one()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample(1);
        using var dest = new TempFolder();
        var plainCopy = Target(dest.Path, sample.Files[0])[..^AssetEncryption.EncryptedSuffix.Length];
        Directory.CreateDirectory(Path.GetDirectoryName(plainCopy)!);
        File.Copy(sample.Files[0], plainCopy);

        var result = await Run(dest.Path);

        Assert.True(result.Completed, string.Join("; ", result.Errors));
        Assert.False(File.Exists(plainCopy), "The readable copy left by an older version is removed once the sealed one is written.");
        Assert.Equal(File.ReadAllBytes(sample.Files[0]), Opened(Target(dest.Path, sample.Files[0])));
    }

    [Fact]
    public async Task Restore_brings_the_files_back_and_is_for_administrators_only()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample(2);
        using var dest = new TempFolder();
        var original = File.ReadAllBytes(sample.Files[0]);
        await Run(dest.Path);
        File.Delete(sample.Files[0]);
        File.WriteAllText(sample.Files[1], "changed after the backup");

        var client = UserManager.GetUser(UserManager.AddUser(new User { Username = "client.restore", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass"))!;
        GlobalConfig.currentUser = client;
        try
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                AssetBackupService.RestoreAsync(dest.Path, null, TestContext.Current.CancellationToken));

            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var result = await AssetBackupService.RestoreAsync(dest.Path, null, TestContext.Current.CancellationToken);

            Assert.True(result.Completed, string.Join("; ", result.Errors));
            Assert.Equal(original, File.ReadAllBytes(sample.Files[0]));
            Assert.StartsWith("photo 1 ", File.ReadAllText(sample.Files[1]));
            Assert.Empty(Directory.EnumerateFiles(sample.Folder, "*" + AssetBackupService.PartialSuffix));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public async Task A_sealed_copy_from_another_installation_is_not_restored()
    {
        using var db = TestDatabase.Create();
        using var sample = new Sample(1);
        using var dest = new TempFolder();
        await Run(dest.Path);
        var copy = Target(dest.Path, sample.Files[0]);
        var foreign = AssetEncryption.Keyring.Parse(Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)))!;
        File.WriteAllBytes(copy, AssetEncryption.Seal(foreign, "someone else's photo"u8, "photo0.jpg"));
        File.WriteAllText(sample.Files[0], "kept");

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var result = await AssetBackupService.RestoreAsync(dest.Path, null, TestContext.Current.CancellationToken);

            Assert.False(result.Completed);
            Assert.Contains(result.Errors, e => e.Contains("photo0.jpg"));
            Assert.Equal("kept", File.ReadAllText(sample.Files[0]));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Backups_page_warns_when_the_asset_drive_is_not_encrypted()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var admin = new AdminViewModel();
            var page = admin.AssetBackup;

            page.CheckDrive = _ => Task.FromResult(DriveEncryption.Off);
            page.Load();
            await page.DriveCheck;
            Assert.True(page.HasDriveEncryptionWarning);
            Assert.Equal(DriveEncryptionCheck.Warning, page.DriveEncryptionWarning);

            page.CheckDrive = _ => Task.FromResult(DriveEncryption.Unknown);
            page.Load();
            await page.DriveCheck;
            Assert.False(page.HasDriveEncryptionWarning);

            page.CheckDrive = _ => Task.FromResult(DriveEncryption.On);
            page.Load();
            await page.DriveCheck;
            Assert.False(page.HasDriveEncryptionWarning);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
