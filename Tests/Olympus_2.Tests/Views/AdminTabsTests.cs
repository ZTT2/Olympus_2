using System;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
///     Administration as four tabs (UI redesign step 4.6): Accounts, Backups, Practice and Data hold what the six stacked
///     panels held, nothing was dropped, and Settings shows Mode as segments, Colours as swatch cards and one Text size slider.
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

    [AvaloniaFact]
    public void Administration_has_exactly_the_five_tabs_Accounts_Backups_Practice_Multi_user_Sync_and_Data()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(TestUsers.TryLogin("Admin", "Admin"));
        try
        {
            var (window, tabs) = Show(new AdminViewModel());
            try
            {
                Assert.Equal(new[] { "Accounts", "Backups", "Practice", "Multi-user Sync", "Data" },
                    TabItems(tabs).Select(t => t.Header as string));
                Assert.True(tabs.IsEffectivelyVisible);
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
                tabs.SelectedIndex = 3;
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
    public void Every_command_the_old_page_bound_is_still_bound_to_a_button_in_some_tab()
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
                // Only the selected tab's content is built, so visit each tab and collect its buttons.
                var bound = new List<object?>();
                var perTab = new Dictionary<string, List<object?>>();
                var items = TabItems(tabs);
                for (var i = 0; i < items.Count; i++)
                {
                    tabs.SelectedIndex = i;
                    Dispatcher.UIThread.RunJobs();
                    var commands = window.GetVisualDescendants().OfType<Button>().Select(b => (object?)b.Command).ToList();
                    perTab[(string)items[i].Header!] = commands;
                    bound.AddRange(commands);
                }

                // The commands the old single-column page bound (grep of Command="{Binding in the old AdminView.axaml),
                // minus ApplyCustomCommand, which belongs to each row of the Test Intervals list (checked below).
                var old = new (string Name, object Command)[]
                {
                    ("AddDemoDataCommand", admin.AddDemoDataCommand),
                    ("AddUserCommand", admin.AddUserCommand),
                    ("BackUpAssetsNowCommand", admin.AssetBackup.BackUpAssetsNowCommand),
                    ("BackupDatabaseCommand", admin.BackupDatabaseCommand),
                    ("BackupNowCommand", admin.BackupNowCommand),
                    ("ChooseAssetBackupFolderCommand", admin.AssetBackup.ChooseAssetBackupFolderCommand),
                    ("ChooseLogoCommand", admin.PracticeBrand.ChooseLogoCommand),
                    ("DeleteUserCommand", admin.DeleteUserCommand),
                    ("EditUserCommand", admin.EditUserCommand),
                    ("OpenBackupFolderCommand", admin.OpenBackupFolderCommand),
                    ("OpenDataFolderCommand", admin.OpenDataFolderCommand),
                    ("OpenLogFolderCommand", admin.OpenLogFolderCommand),
                    ("RefreshCommand", admin.RefreshCommand),
                    ("RemoveDemoDataCommand", admin.RemoveDemoDataCommand),
                    ("RemoveLogoCommand", admin.PracticeBrand.RemoveLogoCommand),
                    ("ResetPasswordCommand", admin.ResetPasswordCommand),
                    ("RestoreFromFileCommand", admin.RestoreFromFileCommand),
                    ("RestoreSelectedBackupCommand", admin.RestoreSelectedBackupCommand),
                    ("SavePracticeBrandCommand", admin.PracticeBrand.SavePracticeBrandCommand),
                    ("ShowAuditTrailCommand", admin.ShowAuditTrailCommand),
                };
                foreach (var (name, command) in old)
                    Assert.True(bound.Any(b => ReferenceEquals(b, command)), $"{name} is no longer bound to a button");

                // Where they went.
                bool In(string tab, object command) => perTab[tab].Any(b => ReferenceEquals(b, command));
                Assert.True(In("Accounts", admin.AddUserCommand));
                Assert.True(In("Accounts", admin.DeleteUserCommand));
                Assert.True(In("Backups", admin.BackupNowCommand));
                Assert.True(In("Backups", admin.BackupDatabaseCommand)); // labelled "Export Database Copy…"
                Assert.True(In("Backups", admin.RestoreFromFileCommand));
                Assert.True(In("Backups", admin.AssetBackup.BackUpAssetsNowCommand));
                Assert.True(In("Practice", admin.PracticeBrand.SavePracticeBrandCommand));
                Assert.True(In("Data", admin.ShowAuditTrailCommand));
                Assert.True(In("Data", admin.AddDemoDataCommand));

                // The test-interval rows (and their Apply buttons) are in the Practice tab.
                tabs.SelectedIndex = 2;
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<ItemsControl>(),
                    c => ReferenceEquals(c.ItemsSource, admin.Intervals));
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_backup_bands_say_what_they_do()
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
                tabs.SelectedIndex = 1;
                Dispatcher.UIThread.RunJobs();
                var labels = Labels(window).ToList();
                Assert.Contains("Back Up Now", labels);
                Assert.Contains("Export Database Copy…", labels);
                Assert.Contains("Restore From File…", labels);
                Assert.Contains("Restore Selected", labels);
                Assert.DoesNotContain("Save a Copy…", labels);
                Assert.DoesNotContain("Back Up Database", labels);
                Assert.Contains("Automatic backups", labels);
                Assert.Contains("Export a copy", labels);
                Assert.Contains("Restore", labels);
                Assert.Contains("Backups in the Backups folder", labels);
                Assert.Contains("Asset Backup", labels);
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
    public void Administration_has_no_title_block_and_the_accounts_toolbar_is_labelled()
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
                var labels = Labels(window).ToList();
                Assert.DoesNotContain("Administration", labels);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("ScreenHeader"));
                foreach (var label in new[] { "Add Account", "Edit", "Reset Password", "Delete" })
                    Assert.Contains(label, labels);
                Assert.Contains(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("HelpTip"));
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
                Assert.DoesNotContain("Settings", labels);
                foreach (var label in new[] { "Mode", "Colours", "Text size", "Appearance", "Your profile", "Password", "About Olympus" })
                    Assert.Contains(label, labels);
                var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
                foreach (var segment in new[] { "Dark", "Light", "System" })
                    Assert.Contains(buttons, b => b.Classes.Contains("Segment") && Equals(b.Content, segment));
                Assert.Equal(settings.Swatches.Count, buttons.Count(b => b.CommandParameter is string name && ThemeService.ColourOptions.Contains(name)));
                Assert.Single(window.GetVisualDescendants().OfType<Slider>());

                var commands = buttons.Select(b => (object?)b.Command).ToList();
                Assert.Contains(settings.ApplyDisplayCommand, commands);
                Assert.Contains(settings.ResetDisplayCommand, commands);
                Assert.Contains(settings.SaveProfileCommand, commands);
                Assert.Contains(settings.ChangePasswordCommand, commands);

                // Advanced holds the scale mode and Full screen.
                var advanced = window.GetVisualDescendants().OfType<Expander>().Single(e => e.Header as string == "Advanced");
                Assert.False(advanced.IsExpanded);
                advanced.IsExpanded = true;
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<ComboBox>(), c => ReferenceEquals(c.ItemsSource, settings.ScaleModes));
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
