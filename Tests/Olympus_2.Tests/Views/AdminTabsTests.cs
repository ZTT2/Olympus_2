using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Administration as four tabs (UI redesign step 4.6): Accounts, Backups, Practice and Data hold what the six stacked
///     panels held, nothing was dropped, and Settings shows Mode, Colours and Text size as three labelled groups.
/// </summary>
public class AdminTabsTests
{
    private static (Window Window, TabControl Tabs) Show(AdminViewModel admin)
    {
        var window = new Window { Width = 2200, Height = 1300, Content = new AdminView { DataContext = admin } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var tabs = window.GetVisualDescendants().OfType<TabControl>().First();
        return (window, tabs);
    }

    private static List<TabItem> TabItems(TabControl tabs) => tabs.Items.OfType<TabItem>().ToList();

    private static IEnumerable<string?> Labels(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);

    [AvaloniaFact]
    public void Administration_has_exactly_the_four_tabs_Accounts_Backups_Practice_and_Data()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
        try
        {
            var (window, tabs) = Show(new AdminViewModel());
            try
            {
                Assert.Equal(new[] { "Accounts", "Backups", "Practice", "Data" },
                    TabItems(tabs).Select(t => t.Header as string));
                Assert.True(tabs.IsEffectivelyVisible);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Every_command_the_old_page_bound_is_still_bound_to_a_button_in_some_tab()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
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
                    ("BackUpAssetsNowCommand", admin.BackUpAssetsNowCommand),
                    ("BackupDatabaseCommand", admin.BackupDatabaseCommand),
                    ("BackupNowCommand", admin.BackupNowCommand),
                    ("ChooseAssetBackupFolderCommand", admin.ChooseAssetBackupFolderCommand),
                    ("ChooseLogoCommand", admin.ChooseLogoCommand),
                    ("DeleteUserCommand", admin.DeleteUserCommand),
                    ("EditUserCommand", admin.EditUserCommand),
                    ("OpenBackupFolderCommand", admin.OpenBackupFolderCommand),
                    ("OpenDataFolderCommand", admin.OpenDataFolderCommand),
                    ("OpenLogFolderCommand", admin.OpenLogFolderCommand),
                    ("RefreshCommand", admin.RefreshCommand),
                    ("RemoveDemoDataCommand", admin.RemoveDemoDataCommand),
                    ("RemoveLogoCommand", admin.RemoveLogoCommand),
                    ("ResetPasswordCommand", admin.ResetPasswordCommand),
                    ("RestoreFromFileCommand", admin.RestoreFromFileCommand),
                    ("RestoreSelectedBackupCommand", admin.RestoreSelectedBackupCommand),
                    ("SavePracticeBrandCommand", admin.SavePracticeBrandCommand),
                    ("ShowAuditTrailCommand", admin.ShowAuditTrailCommand),
                };
                foreach (var (name, command) in old)
                    Assert.True(bound.Any(b => ReferenceEquals(b, command)), $"{name} is no longer bound to a button");

                // Where they went.
                bool In(string tab, object command) => perTab[tab].Any(b => ReferenceEquals(b, command));
                Assert.True(In("Accounts", admin.AddUserCommand));
                Assert.True(In("Accounts", admin.DeleteUserCommand));
                Assert.True(In("Backups", admin.BackupNowCommand));
                Assert.True(In("Backups", admin.BackupDatabaseCommand)); // labelled "Save a Copy…"
                Assert.True(In("Backups", admin.RestoreFromFileCommand));
                Assert.True(In("Backups", admin.BackUpAssetsNowCommand));
                Assert.True(In("Practice", admin.SavePracticeBrandCommand));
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
    public void The_two_database_backup_buttons_say_what_they_do()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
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
                Assert.Contains("Save a Copy…", labels);
                Assert.DoesNotContain("Back Up Database", labels);
                Assert.Contains("AUTOMATIC BACKUPS", labels);
                Assert.Contains("BACKUPS IN THE BACKUPS FOLDER", labels);
                Assert.Contains("COPY TO A FILE", labels);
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
    public void Settings_shows_Mode_Colours_and_Text_size_as_three_labelled_groups()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        Assert.True(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
        try
        {
            var settings = new SettingsViewModel();
            var window = new Window { Width = 2200, Height = 1300, Content = new SettingsView { DataContext = settings } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var labels = Labels(window).ToList();
                Assert.Contains("MODE", labels);
                Assert.Contains("COLOURS", labels);
                Assert.Contains("TEXT SIZE", labels);
                var combos = window.GetVisualDescendants().OfType<ComboBox>().ToList();
                Assert.Contains(combos, c => ReferenceEquals(c.ItemsSource, settings.ModeOptions));
                Assert.Contains(combos, c => ReferenceEquals(c.ItemsSource, settings.ColourOptions));
                Assert.Contains(combos, c => ReferenceEquals(c.ItemsSource, settings.ScaleModes));
                var buttons = window.GetVisualDescendants().OfType<Button>().Select(b => (object?)b.Command).ToList();
                Assert.Contains(settings.ApplyDisplayCommand, buttons);
                Assert.Contains(settings.ResetDisplayCommand, buttons);
                Assert.Contains(settings.SaveProfileCommand, buttons);
                Assert.Contains(settings.ChangePasswordCommand, buttons);
            }
            finally { window.Close(); }
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
