using System.IO;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Nothing of one account survives sign-out for the next (REVIEW.md findings 1, 2 and 10): the search index and its
/// results, viewer windows and their writes, and the exit asset backup under a client account.
/// </summary>
public class AccountChangeTests
{
    public AccountChangeTests() => TestEnvironment.UseInvariantNumbers();

    private static User Physicist() =>
        new() { UserId = 9001, Username = "phys", FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };

    private static User Client(int? siteId = null)
    {
        GlobalConfig.currentUser = null;
        var id = UserManager.AddUser(new User { Username = "client.change", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var client = UserManager.GetUser(id)!;
        ClientAccess.SetSites(client.UserId, siteId is { } s ? new[] { s } : Array.Empty<int>());
        return client;
    }

    [AvaloniaFact]
    public void Next_account_never_searches_the_previous_accounts_index()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Searchable Site", "SN-1");
        var client = Client();                                      // assigned to no site
        try
        {
            GlobalConfig.currentUser = Physicist();
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.RefreshSearchIndex();
            home.SearchText = "Searchable";
            Assert.NotEmpty(home.SearchResults);

            // Sign-out and sign-in as the client (MainViewModel.GoToHome); the client's index read then fails.
            GlobalConfig.currentUser = client;
            home.ResetSearch();
            Assert.Empty(home.SearchResults);
            Assert.True(string.IsNullOrEmpty(home.SearchText));
            Assert.Null(home.SelectedHit);

            db.RenameTable("Sites", "Sites_x");
            home.SearchText = "Searchable";
            Assert.Empty(home.SearchResults);                       // before the fix: the physicist's hits
            db.RenameTable("Sites_x", "Sites");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Viewer_refuses_writes_after_the_account_that_opened_it_signs_out()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        GlobalConfig.currentUser = Physicist();
        try
        {
            using var vm = new DicomViewerViewModel(DicomViewerWindow.OptionsForCurrentUser());
            await vm.OpenSavedAsync(s);
            await vm.ActivePane.LoadTask;

            vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
            vm.ActivePane.EndShape(new PixelPoint(20, 2));
            vm.FlushAnnotations();
            var saved = ImageSeriesManager.Annotations(s.Id).Count;
            Assert.Equal(1, saved);

            GlobalConfig.currentUser = null;                        // signed out; the window stayed open
            vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 10));
            vm.ActivePane.EndShape(new PixelPoint(20, 10));
            vm.FlushAnnotations();
            vm.MarkAsKeyImageCommand.Execute(null);

            Assert.Equal(saved, ImageSeriesManager.Annotations(s.Id).Count);
            Assert.Equal(DicomViewerViewModel.SignedOutMessage, vm.StatusText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Sign_out_closes_every_viewer_window()
    {
        using var db = TestDatabase.Create();
        var owner = new Window();
        owner.Show();
        try
        {
            DicomViewerWindow.Show(owner, new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true)));
            DicomViewerWindow.Show(owner, new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false)));
            Assert.Equal(2, DicomViewerWindow.OpenCount);

            DicomViewerWindow.CloseAll();
            Assert.Equal(0, DicomViewerWindow.OpenCount);
        }
        finally
        {
            owner.Close();
        }
    }

    [Fact]
    public void Exit_asset_backup_runs_when_a_client_account_is_signed_in()
    {
        using var db = TestDatabase.Create();
        using var dest = new TempFolder();
        var sample = Path.Combine(GlobalConfig.assetPath_Units, "exit-test-" + Guid.NewGuid().ToString("N")[..8] + ".jpg");
        Directory.CreateDirectory(GlobalConfig.assetPath_Units);
        File.WriteAllText(sample, "photo");
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        BackupService.Settings.AutomaticBackups = true;
        BackupService.Settings.BackupOnExit = true;
        BackupService.Settings.AssetBackupFolder = dest.Path;
        BackupService.Settings.AssetBackupAfterAutomatic = true;
        GlobalConfig.currentUser = Client();
        try
        {
            var result = StartupTasks.RunOnExit(DateTime.Now);
            Assert.True(result?.Completed);                         // before the fix: refused for a client account
        }
        finally
        {
            GlobalConfig.currentUser = null;
            BackupService.Settings.AssetBackupFolder = null;
            BackupService.Settings.AssetBackupAfterAutomatic = false;
            File.Delete(sample);
        }
    }
}
