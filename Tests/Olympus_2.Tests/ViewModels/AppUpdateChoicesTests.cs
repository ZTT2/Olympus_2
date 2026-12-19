using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Settings › About Olympus: the update channel (B3.12) and Roll Back (B3.13).</summary>
public sealed class AppUpdateChoicesTests
{
    private static readonly RollbackPoint Point =
        new("2.89.8", "2.89.9", Path.Combine(Path.GetTempPath(), "missing.nupkg"), null, new DateTime(2026, 12, 13, 17, 58, 0));

    private static SettingsViewModel New(AppUpdateSettings settings, List<AppUpdateChannel> saved, RollbackPoint? point = null) => new()
    {
        AppUpdater = new AppUpdater(new AppUpdaterTests.FakeBackend(), TimeProvider.System),
        AppUpdateSettingsSource = () => settings,
        SaveAppUpdateChannel = channel =>
        {
            saved.Add(channel);
            return true;
        },
        RollbackPointSource = () => point,
    };

    private static void SignIn(string username)
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == username);
    }

    [AvaloniaFact]
    public void The_channel_shows_the_saved_choice_and_a_change_is_saved()
    {
        using var db = TestDatabase.Create();
        SignIn("Admin");
        var saved = new List<AppUpdateChannel>();
        var settings = New(new AppUpdateSettings { Channel = AppUpdateChannel.Pilot }, saved);
        var window = new Window { Width = 1600, Height = 1000, Content = new SettingsView { DataContext = settings } };
        window.Show();

        settings.ShowSection(SettingsViewModel.AboutSection);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(SettingsViewModel.PilotChannelLabel, settings.SelectedAppUpdateChannel);
        Assert.Empty(saved);   // loading is not a change
        Assert.True(window.GetLogicalDescendantsOfType<ComboBox>("AppUpdateChannelBox").IsVisible);

        settings.SelectedAppUpdateChannel = SettingsViewModel.EveryoneChannelLabel;
        Assert.Equal([AppUpdateChannel.Everyone], saved);
        Assert.False(settings.CanRollBack);
        Assert.False(window.GetLogicalDescendantsOfType<StackPanel>("RollBackPanel").IsVisible);

        settings.Dispose();
        window.Close();
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public async Task An_administrator_rolls_back_after_confirming_and_Olympus_restarts()
    {
        using var db = TestDatabase.Create();
        SignIn("Admin");
        var restarts = 0;
        var restoreAsked = new List<bool>();
        var point = Point with
        {
            DatabaseFile = typeof(AppUpdateChoicesTests).Assembly.Location, DataFolder = GlobalConfig.appFolder,
            SnapshotAt = new DateTime(2026, 12, 13, 17, 57, 0),
        };
        var settings = New(new AppUpdateSettings(), [], point);
        settings.RunRollBack = restore =>
        {
            restoreAsked.Add(restore);
            return Task.FromResult<string?>(restoreAsked.Count == 1 ? "The roll back did not work: disk full" : null);
        };
        settings.RestartForRollBack = () => restarts++;

        settings.ShowSection(SettingsViewModel.AboutSection);

        Assert.True(settings.CanRollBack);
        Assert.StartsWith("2.89.8 · kept on this computer", settings.RollBackSummary);
        Assert.Contains("with a database snapshot", settings.RollBackSummary);
        Assert.False(settings.IsRollBackConfirmShown);
        settings.AskRollBackCommand.Execute(null);
        Assert.True(settings.IsRollBackConfirmShown);
        Assert.StartsWith("Roll back to Olympus 2.89.8?", settings.RollBackQuestion);
        Assert.True(settings.RollBackHasDatabase);
        Assert.False(settings.RollBackRestoresDatabase);   // off unless asked: it removes what was entered since
        var snapshotAt = new DateTime(2026, 12, 13, 17, 57, 0).ToString("g", System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal($"Also restore the database snapshot from {snapshotAt}. Everything entered since then is removed " +
                     "(today's database is kept as a safety backup).", settings.RollBackRestoreText);

        await settings.ConfirmRollBackCommand.ExecuteAsync(null);   // fails: says so, no restart
        Assert.Equal("The roll back did not work: disk full", settings.RollBackMessage);
        Assert.Equal(0, restarts);

        settings.RollBackRestoresDatabase = true;
        await settings.ConfirmRollBackCommand.ExecuteAsync(null);
        Assert.Equal([false, true], restoreAsked);
        Assert.Equal(1, restarts);
        Assert.False(settings.CanRollBack);
        settings.Dispose();
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void A_snapshot_of_another_practice_and_a_pending_roll_back_are_not_offered()
    {
        using var db = TestDatabase.Create();
        SignIn("Admin");
        var other = New(new AppUpdateSettings(), [], Point with
        {
            DatabaseFile = typeof(AppUpdateChoicesTests).Assembly.Location, DataFolder = Path.Combine(Path.GetTempPath(), "another practice"),
        });
        other.ShowSection(SettingsViewModel.AboutSection);
        Assert.True(other.CanRollBack);
        Assert.False(other.RollBackHasDatabase);
        Assert.DoesNotContain("snapshot", other.RollBackSummary);
        other.Dispose();

        var pending = New(new AppUpdateSettings(), [], Point with { Pending = true });
        pending.ShowSection(SettingsViewModel.AboutSection);
        Assert.False(pending.CanRollBack);
        pending.Dispose();
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void Roll_back_is_for_administrators_on_an_installed_copy()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { Username = "roll.physicist", AccessLevel = AccessLevels.Physicist };
        var settings = New(new AppUpdateSettings(), [], Point);
        settings.ShowSection(SettingsViewModel.AboutSection);
        Assert.False(settings.CanRollBack);
        settings.Dispose();

        SignIn("Admin");
        var notInstalled = New(new AppUpdateSettings(), [], Point);
        notInstalled.AppUpdater = new AppUpdater(new AppUpdaterTests.FakeBackend { IsInstalled = false }, TimeProvider.System);
        notInstalled.ShowSection(SettingsViewModel.AboutSection);
        Assert.False(notInstalled.CanRollBack);
        notInstalled.Dispose();
        GlobalConfig.currentUser = null;
    }
}
