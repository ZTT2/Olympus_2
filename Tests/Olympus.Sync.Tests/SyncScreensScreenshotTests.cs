using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus.Sync.Tests;

/// <summary>
/// UI check (AGENTS §5) of the 3b sync screens on a real installation synced with the in-process service: the sidebar's sync
/// status indicator, its flyout, Administration › Multi-user Sync with devices and two real conflicts (lost, duplicate), a
/// physicist's Settings section and the site editor's "Changed on another computer" banner, in both themes. Set
/// OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class SyncScreensScreenshotTests
{
    private static readonly User Admin = new()
    {
        UserId = 1, Username = SyncHarness.AdminUsername, FirstName = "Ada", LastName = "Admin", AccessLevel = AccessLevels.Administrator
    };

    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Save(Control content, ThemeVariant theme, string file, double width = 1456, double height = 819,
        Action<Window>? before = null)
    {
        var window = new Window { Width = width, Height = height, Content = content, RequestedThemeVariant = theme };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        before?.Invoke(window);
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Folder()!, file), new PngBitmapEncoderOptions());
        window.Close();
    }

    private static int AddSite(SyncHarness h, Installation at, string name) => h.As(at, () =>
    {
        var site = new Sites
        {
            Name = name, FacilityName = "Test Health", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501",
            Shortcode = name[..3].ToUpperInvariant()
        };
        Assert.True(EquipmentManager.AddSite(site));
        return site.SiteID!.Value;
    });

    private static void EditUnitNotes(SyncHarness h, Installation at, string notes) => h.As(at, () =>
    {
        var unit = EquipmentManager.GetUnit(EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-1").id!.Value)!;
        unit.Notes = notes;
        Assert.True(EquipmentManager.EditUnit(unit));
    });

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task Screenshots_of_the_sync_screens(string themeName)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var cancel = TestContext.Current.CancellationToken;

        // A and B share a site and unit; then A loses an edit of SN-1 to B and its new site "South Clinic" is a duplicate.
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var north = AddSite(h, a, "North Clinic");
        h.As(a, () => Assert.True(EquipmentManager.AddUnit(new Units
        {
            SiteID = north, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", SerialNumber = "SN-1", Room = "3",
            Department = "Radiology"
        })));
        await h.SyncAllAsync();
        EditUnitNotes(h, a, "Tube replaced 2 Dec");
        await Task.Delay(20, cancel);
        EditUnitNotes(h, b, "Tube replaced 2 Dec; HVL rechecked");
        AddSite(h, b, "South Clinic");
        AddSite(h, a, "South Clinic");
        await h.SyncAsync(b);
        await h.SyncAsync(a);

        var secrets = new InMemorySecrets();
        AppSyncSetup.HttpForTests.Value = _ => a.Context.Http;
        AppSyncSetup.DeviceForTests.Value = () => ("test-installation", secrets);
        try
        {
            using var folder = GlobalConfig.UseDataFolder(a.Folder);
            GlobalConfig.currentUser = Admin;

            // The harness syncs through the engine; the app also needs the founded/joined mark (§14.3) to call it set up.
            using (var connection = Db.Open(a.Context.ConnectionString))
            using (var transaction = Db.BeginWrite(connection))
            {
                SyncStore.SetState(transaction, "Joined", "1");
                transaction.Commit();
            }

            // Administration › Multi-user Sync: connected as Admin, devices and the Sync Conflicts card.
            var page = new MultiUserSyncViewModel((_, _, _) => { }, () => Admin, () => a.Context.ConnectionString, () => a.Context.AssetsRoot);
            page.Load();
            page.ServerAddress = "http://localhost";
            page.DeviceName = "Physics laptop";
            page.Password = SyncHarness.ServicePassword;
            await page.ConnectCommand.ExecuteAsync(null);
            page.Load();
            await page.DevicesRefresh;
            Assert.True(page.IsSyncing, $"connected {page.IsConnected}, joined {page.IsJoined}, problem '{page.FormProblem}'");
            Assert.Equal(2, page.Conflicts.Rows.Count);
            Save(new ScrollViewer { Content = new MultiUserSyncView { DataContext = page } }, theme, $"admin-multi-user-sync-{themeName}.png",
                height: 1500);

            // The sidebar indicator (Synced · 2 conflicts) in the shell, then its flyout.
            var home = new HomeViewModel(new PageFactory(_ => new DashboardViewModel()));
            home.SyncStatus.Refresh();
            Assert.True(home.SyncStatus.IsVisible);
            Save(new HomeView { DataContext = home }, theme, $"sidebar-indicator-{themeName}.png");
            home.SyncStatus.ShowDetailsCommand.Execute(null);
            var flyout = new Border { Classes = { "DropdownSurface" }, Child = new SyncStatusFlyoutView { DataContext = home.SyncStatus } };
            Save(new Panel { Children = { flyout }, Margin = new Avalonia.Thickness(16) }, theme, $"sidebar-flyout-{themeName}.png",
                width: 560, height: 720);
            home.SyncStatus.Dispose();
            page.Dispose();

            // A physicist's Settings: the same cards, the saved address locked, no Set Up Server or first sync.
            GlobalConfig.currentUser = new User
            {
                UserId = 2, Username = "dana", FirstName = "Dana", LastName = "Smith", AccessLevel = AccessLevels.Physicist
            };
            using (var settings = new SettingsViewModel())
            {
                Assert.True(settings.CanUseMultiUserSync);
                settings.ShowSection(SettingsViewModel.SyncSection);
                var view = new SettingsView { DataContext = settings };
                Save(view, theme, $"settings-physicist-{themeName}.png", height: 1000,
                    before: _ => view.FindControl<Control>("MultiUserSyncSection")!.BringIntoView());
            }

            // The site editor with the banner: B changes North Clinic, A pulls it while the editor is open.
            GlobalConfig.currentUser = Admin;
            var editor = new SiteEditorViewModel(new DialogManager(), EquipmentManager.GetSite(north));
            h.As(b, () =>
            {
                var site = EquipmentManager.GetSites().Single(s => s.Name == "North Clinic");
                site.City = "Fairbanks";
                Assert.True(EquipmentManager.EditSite(site));
            });
            await h.SyncAsync(b);
            await h.SyncAsync(a);
            AppSyncNotifier.Instance.RecordsChanged(["Sites"], [SyncRecordInfo.UidOf(a.Context.ConnectionString, "Sites", north)!]);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.ChangedBanner.IsVisible);
            Save(new SiteEditorView { DataContext = editor }, theme, $"site-editor-banner-{themeName}.png");
            editor.ChangedBanner.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            AppSyncSetup.HttpForTests.Value = null;
            AppSyncSetup.DeviceForTests.Value = null;
        }
    }
}
