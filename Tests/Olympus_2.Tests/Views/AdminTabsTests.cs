using System;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Administration as six tabs grouped by job (ADM-01): Accounts, Practice, Backups and recovery, Security, Multi-user Sync
///     and Maintenance hold what the old tabs held, nothing was dropped, and Settings shows Mode as segments, Colours as swatch cards and one Text size slider.
/// </summary>
public class AdminTabsTests
{
    private static (Window Window, TabControl Tabs) Show(AdminViewModel admin)
    {
        var window = TestWindows.Show(new AdminView { DataContext = admin }, 2200, 1300);
        var tabs = window.GetVisualDescendants().OfType<TabControl>().First();
        return (window, tabs);
    }

    private static List<TabItem> TabItems(TabControl tabs) => tabs.Items.OfType<TabItem>().ToList();

    private static IEnumerable<string?> Labels(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);

    // A tab's name: the header text, or the first text of a header with a count (Accounts 14).
    private static string? HeaderText(TabItem tab) =>
        tab.Header as string ?? (tab.Header as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;

    [AvaloniaFact]
    public void Administration_has_the_seven_tabs_grouped_by_job()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var (window, tabs) = Show(new AdminViewModel());
            try
            {
                Assert.Equal(new[] { "Accounts", "Practice", "Backups and recovery", "Security", "Multi-user Sync", "Maintenance", "Permissions" },
                    TabItems(tabs).Select(HeaderText));
                Assert.True(tabs.IsEffectivelyVisible);
                Assert.Contains("Tabs", tabs.Classes);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Multi_user_sync_opens_on_the_connect_form_while_this_installation_is_not_connected()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var admin = new AdminViewModel();
            var (window, tabs) = Show(admin);
            try
            {
                tabs.SelectedIndex = AdminViewModel.SyncTab;
                Dispatcher.UIThread.RunJobs();
                var labels = Labels(window).ToList();
                Assert.Contains("Connect to a Sync Service", labels);
                Assert.Contains("Connect", labels);
                Assert.Contains("Set Up Server", labels);
                Assert.True(admin.MultiUserSync.IsNotConnected);
                Assert.False(admin.MultiUserSync.ConnectCommand.CanExecute(null));
            }
            finally
            {
                window.Close();
                admin.Dispose();
            }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Every_action_of_the_old_page_is_still_on_a_button_in_some_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var admin = new AdminViewModel();
            var (window, tabs) = Show(admin);
            try
            {
                // Only the selected tab's content is built, so visit each tab and collect its buttons (the header's Primary included).
                var perTab = new Dictionary<string, List<object?>>();
                var items = TabItems(tabs);
                for (var i = 0; i < items.Count; i++)
                {
                    tabs.SelectedIndex = i;
                    Dispatcher.UIThread.RunJobs();
                    perTab[HeaderText(items[i])!] = window.GetVisualDescendants().OfType<Button>().Select(b => (object?)b.Command).ToList();
                }

                bool In(string tab, object command) => perTab[tab].Any(b => ReferenceEquals(b, command));
                Assert.True(In("Accounts", admin.AddUserCommand));          // the page header's Primary on this tab
                Assert.True(In("Accounts", admin.EditUserCommand));         // each row's pencil
                Assert.True(In("Accounts", admin.ResetPasswordCommand));    // each row's key
                Assert.True(In("Practice", admin.PracticeBrand.ChooseLogoCommand));
                Assert.True(In("Practice", admin.PracticeBrand.RemoveLogoCommand));
                Assert.True(In("Backups and recovery", admin.BackupNowCommand));   // the page header's Primary on this tab
                Assert.True(In("Backups and recovery", admin.BackupDatabaseCommand));
                Assert.True(In("Backups and recovery", admin.SavePilotCopyCommand));
                Assert.True(In("Backups and recovery", admin.OpenBackupFolderCommand));
                Assert.True(In("Backups and recovery", admin.RestoreSelectedBackupCommand));
                Assert.True(In("Backups and recovery", admin.RestoreFromFileCommand));
                Assert.True(In("Backups and recovery", admin.AssetBackup.BackUpAssetsNowCommand));
                Assert.True(In("Backups and recovery", admin.AssetBackup.ChooseAssetBackupFolderCommand));
                Assert.True(In("Backups and recovery", admin.AssetBackup.RestoreAssetsCommand));
                Assert.True(In("Security", admin.ShowRecoveryKeyCommand));
                Assert.True(In("Maintenance", admin.OpenDataFolderCommand));
                Assert.True(In("Maintenance", admin.OpenLogFolderCommand));
                Assert.True(In("Maintenance", admin.AddDemoDataCommand));
                Assert.True(In("Maintenance", admin.RemoveDemoDataCommand));
                Assert.False(In("Practice", admin.AddUserCommand));          // one Primary, and it follows the tab

                // The test-interval and dose level tables are in the Practice tab, the audit trail in Security.
                tabs.SelectedIndex = AdminViewModel.PracticeTab;
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<ItemsControl>(), c => ReferenceEquals(c.ItemsSource, admin.Intervals));
                Assert.Contains(window.GetVisualDescendants().OfType<ItemsControl>(), c => ReferenceEquals(c.ItemsSource, admin.NotificationLevels));
                tabs.SelectedIndex = AdminViewModel.SecurityTab;
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<ItemsControl>(), c => ReferenceEquals(c.ItemsSource, admin.AuditTrail.Entries));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_backup_bands_say_what_they_do_and_every_restore_is_in_the_danger_zone()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var admin = new AdminViewModel();
            var (window, tabs) = Show(admin);
            try
            {
                tabs.SelectedIndex = AdminViewModel.BackupsTab;
                Dispatcher.UIThread.RunJobs();
                var labels = Labels(window).ToList();
                foreach (var label in new[] { "Back Up Now", "Export Database Copy…", "Restore From File…", "Restore Selected", "Recover a Record…", "Restore Assets…",
                             "Automatic backups", "Export a copy", "Backups in the Backups folder", "Asset Backup", "Danger Zone",
                             "Database backup", "Asset backup", "Recovery key", "Sync" })
                    Assert.Contains(label, labels);
                Assert.Equal(4, admin.ProtectionTiles.Count);

                // Every restore is Destructive; nothing else on the tab is.
                var destructive = window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("Destructive")).Select(b => b.Command).ToList();
                Assert.Equal(4, destructive.Count);
                Assert.Contains(admin.RestoreSelectedBackupCommand, destructive);
                Assert.Contains(admin.RestoreFromFileCommand, destructive);
                Assert.Contains(admin.RecoverRecordCommand, destructive);
                Assert.Contains(admin.AssetBackup.RestoreAssetsCommand, destructive);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Someone_without_administrator_access_sees_no_tabs()
    {
        GlobalConfig.currentUser = null;
        var (window, tabs) = Show(new AdminViewModel());
        try
        {
            Assert.False(tabs.IsEffectivelyVisible);
            Assert.Contains("Administration is only available to administrator accounts.", Labels(window));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Administration_has_a_page_header_whose_one_primary_follows_the_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var admin = new AdminViewModel();
            var (window, tabs) = Show(admin);
            try
            {
                var header = window.GetVisualDescendants().OfType<PageHeader>().Single();
                Assert.Equal("Administration", header.Title);
                Assert.Same(admin.AddUserCommand, header.PrimaryCommand);
                Assert.Equal("Add Account", header.PrimaryText);

                tabs.SelectedIndex = AdminViewModel.BackupsTab;
                Dispatcher.UIThread.RunJobs();
                Assert.Same(admin.BackupNowCommand, header.PrimaryCommand);

                tabs.SelectedIndex = AdminViewModel.SecurityTab;
                Dispatcher.UIThread.RunJobs();
                Assert.Null(header.PrimaryCommand);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("ScreenHeader"));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Settings_shows_Mode_segments_Colour_swatches_and_one_Text_size_slider()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            using var settings = new SettingsViewModel(); // disposed: a left page stops following the compute state
            var window = TestWindows.Show(new SettingsView { DataContext = settings }, 2200, 1300);
            try
            {
                var labels = Labels(window).ToList();
                Assert.Single(labels, l => l == "Settings");   // the page header's title (SET-01), once
                foreach (var label in new[] { "Mode", "Colours", "Text size", "Appearance", "Profile and signature", "Password", "About Olympus" })
                    Assert.Contains(label, labels);
                var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
                foreach (var segment in new[] { "Dark", "Light", "System" })
                    Assert.Contains(buttons, b => b.Classes.Contains("Segment") && Equals(b.Content, segment));
                Assert.Equal(settings.Swatches.Count, buttons.Count(b => b.CommandParameter is string name && ThemeService.ColourOptions.Contains(name)));
                Assert.Single(window.GetVisualDescendants().OfType<Slider>());

                var commands = buttons.Select(b => (object?)b.Command).ToList();
                // One footer Save (SET) applies the display, saves the profile or changes the password, by the section shown.
                Assert.Contains(settings.SaveSectionCommand, commands);
                Assert.Contains(settings.ResetDisplayCommand, commands);

                // The scale mode is in the Text size and window section (SET: no Advanced expander any more).
                settings.ShowSection(SettingsViewModel.DisplaySection);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<ComboBox>(),
                    c => ReferenceEquals(c.ItemsSource, settings.ScaleModes) && c.IsEffectivelyVisible);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Choosing_a_segment_sets_the_mode_and_choosing_a_swatch_sets_the_colours()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        var saved = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            using var settings = new SettingsViewModel(); // disposed: a left page stops following the compute state
            var window = TestWindows.Show(new SettingsView { DataContext = settings }, 2200, 1300);
            try
            {
                Button Find(Func<Button, bool> match) => window.GetVisualDescendants().OfType<Button>().First(match);

                var light = Find(b => b.Classes.Contains("Segment") && Equals(b.Content, "Light"));
                light.Command!.Execute(light.CommandParameter);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(ThemeService.Light, settings.Mode);
                Assert.Equal(ThemeService.Light, UiScaleService.Settings.Theme);
                Assert.Contains(Find(b => b.Classes.Contains("Segment") && Equals(b.Content, "Light")).Classes, c => c == "Active");

                var nord = Find(b => Equals(b.CommandParameter, "Nord"));
                nord.Command!.Execute(nord.CommandParameter);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal("Nord", settings.Colours);
                Assert.Equal("Nord", UiScaleService.Settings.Colours);
                Assert.True(settings.Swatches.Single(x => x.Name == "Nord").IsSelected);
                Assert.False(settings.Swatches.Single(x => x.Name == "Olympus").IsSelected);
            }
            finally { window.Close(); }
        }
        finally
        {
            UiScaleService.Settings.Theme = saved.Theme;
            UiScaleService.Settings.Colours = saved.Colours;
            UiScaleService.Save();
            ThemeService.Apply(saved.Theme, saved.Colours);
            GlobalConfig.currentUser = null;
        }
    }
}
