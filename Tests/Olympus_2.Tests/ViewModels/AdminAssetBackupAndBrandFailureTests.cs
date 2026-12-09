using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Admin page's asset backup and practice brand report failures through the one error path.</summary>
public class AdminAssetBackupAndBrandFailureTests
{
    public AdminAssetBackupAndBrandFailureTests() => TestEnvironment.UseInvariantNumbers();

    private static User AddPhysicist() =>
        UserManager.GetUser(UserManager.AddUser(new User { Username = "phys.brand", FirstName = "Pat", AccessLevel = AccessLevels.Physicist }, "first-pass"))!;

    [AvaloniaFact]
    public void The_practice_brand_shows_an_error_when_it_cannot_be_read_and_loads_on_retry()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            PracticeBrandManager.Save("Provident Physics", new[] { "123 Main St" });

            db.RenameTable("PracticeBrand", "PracticeBrand_x");
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;   // read when the tab opens (ADM-09)

            Assert.True(page.Loading.HasError);
            Assert.Equal(string.Empty, page.PracticeBrand.BrandName);

            db.RenameTable("PracticeBrand_x", "PracticeBrand");
            page.PracticeBrand.SavePracticeBrandCommand.Execute(null);   // a blank form after a failed read must not overwrite the stored brand
            Assert.Equal("Provident Physics", PracticeBrandManager.Get().Name);
            page.Loading.RetryCommand.Execute(null);

            Assert.False(page.Loading.HasError);
            Assert.Equal("Provident Physics", page.PracticeBrand.BrandName);
            Assert.Equal("123 Main St", page.PracticeBrand.BrandLine1);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_asset_storage_text_keeps_what_was_shown_and_shows_an_error_when_the_read_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.BackupsTab;   // read when the tab opens (ADM-09)
            await page.AssetBackup.AssetStorageRefresh;   // the refresh the page started on its own finishes first
            await page.AssetBackup.RefreshAssetStorageAsync();
            Assert.False(page.Loading.HasError);
            Assert.Contains("Image series", page.AssetBackup.AssetStorageText);
            Assert.Contains("Simulation ", page.AssetBackup.AssetStorageText);   // shown separately, its cache marked not backed up (6.10b)
            Assert.Contains("not backed up", page.AssetBackup.AssetStorageText);
            var shown = page.AssetBackup.AssetStorageText;

            db.RenameTable("ImageSeries", "ImageSeries_x");
            await page.AssetBackup.RefreshAssetStorageAsync();

            Assert.True(page.Loading.HasError);
            Assert.Equal(shown, page.AssetBackup.AssetStorageText);

            db.RenameTable("ImageSeries_x", "ImageSeries");
            await page.Loading.RetryCommand.ExecuteAsync(null);

            Assert.False(page.Loading.HasError);
            Assert.Contains("Image series", page.AssetBackup.AssetStorageText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_refused_practice_brand_save_changes_nothing()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            PracticeBrandManager.Save("Provident Physics", Array.Empty<string>());
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;   // read when the tab opens (ADM-09)
            page.PracticeBrand.BrandName = "Changed by a physicist";

            GlobalConfig.currentUser = AddPhysicist();
            page.PracticeBrand.SavePracticeBrandCommand.Execute(null);

            Assert.Equal("Provident Physics", PracticeBrandManager.Get().Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_practice_brand_save_the_manager_rejects_changes_nothing()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            PracticeBrandManager.Save("Provident Physics", Array.Empty<string>());
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;   // read when the tab opens (ADM-09)
            page.PracticeBrand.BrandName = new string('x', PracticeBrandManager.MaxNameLength + 1);

            page.PracticeBrand.SavePracticeBrandCommand.Execute(null);

            Assert.Equal("Provident Physics", PracticeBrandManager.Get().Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task A_refused_asset_backup_shows_the_refusal_and_resets_the_progress()
    {
        using var db = TestDatabase.Create();
        using var dest = new TempFolder();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.BackupsTab;   // read when the tab opens (ADM-09)
            page.AssetBackup.AssetBackupFolder = dest.Path;
            var client = UserManager.GetUser(UserManager.AddUser(new User { Username = "client.assets", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass"))!;
            GlobalConfig.currentUser = client;
            var refusal = Assert.Throws<UnauthorizedAccessException>(ClientAccess.EnsureCanEdit).Message;

            await page.AssetBackup.BackUpAssetsNowCommand.ExecuteAsync(null);

            Assert.False(page.AssetBackup.IsAssetBackupRunning);
            Assert.Equal(string.Empty, page.AssetBackup.AssetBackupProgressText);
            Assert.Contains(refusal, page.AssetBackup.AssetBackupSummary);
        }
        finally
        {
            BackupService.Settings.AssetBackupFolder = null;
            BackupService.SaveSettings();
            GlobalConfig.currentUser = null;
        }
    }
}
