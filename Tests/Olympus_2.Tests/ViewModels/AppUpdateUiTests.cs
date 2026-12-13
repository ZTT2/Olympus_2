using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>In-app updates (D340) on screen: Restart Now in the shell and Settings › About Olympus › Updates.</summary>
public class AppUpdateUiTests
{
    private static MainViewModel NewMain()
    {
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            _ => new DashboardViewModel()
        });
        return new MainViewModel(factory);
    }

    [AvaloniaFact]
    public void Restart_Now_marks_the_restart_and_closes_Olympus_without_asking_Exit_Olympus()
    {
        using var db = TestDatabase.Create();
        var main = NewMain();
        var closed = 0;
        var restarts = 0;
        main.CloseApplication = () => closed++;
        main.RestartRequested = () => restarts++;

        main.RestartToUpdate();

        Assert.Equal(1, restarts);
        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public void The_main_window_takes_Restart_Now_from_anywhere_in_the_app()
    {
        using var db = TestDatabase.Create();
        var main = NewMain();
        var closed = 0;
        main.CloseApplication = () => closed++;
        main.RestartRequested = () => { };

        AppUpdates.RestartNow();

        Assert.Equal(1, closed);
    }

    [AvaloniaFact]
    public async Task About_shows_a_ready_update_with_Restart_Now_and_Check_for_Updates_finds_one()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        NewMain().LoginCommand.Execute(new[] { "Admin", "Admin" });
        var backend = new AppUpdaterTests.FakeBackend();
        var settings = new SettingsViewModel { AppUpdater = new AppUpdater(backend, TimeProvider.System) };
        var window = new Window { Width = 1600, Height = 1000, Content = new SettingsView { DataContext = settings } };
        window.Show();

        settings.ShowSection(SettingsViewModel.AboutSection);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Olympus checks for updates shortly after it starts and every 4 hours.", settings.AppUpdateStatus);
        Assert.False(settings.IsAppUpdateReady);
        Assert.True(settings.CheckForUpdatesCommand.CanExecute(null));
        var restart = window.GetLogicalDescendantsOfType<Button>("RestartToUpdateButton");
        Assert.False(restart.IsVisible);

        backend.FeedVersion = "2.89.0";
        settings.CheckForUpdatesCommand.Execute(null);
        await settings.AppUpdateCheckTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(settings.IsAppUpdateReady);
        Assert.True(restart.IsVisible);
        Assert.Equal("Olympus 2.89.0 is ready. Restart Olympus to use it, or it installs when you exit.", settings.AppUpdateStatus);
        Assert.Equal(settings.AppUpdateStatus, window.GetLogicalDescendantsOfType<TextBlock>("AppUpdateStatusText").Text);

        settings.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public void About_on_a_copy_that_was_not_installed_says_so_and_cannot_check()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        NewMain().LoginCommand.Execute(new[] { "Admin", "Admin" });
        var settings = new SettingsViewModel
        {
            AppUpdater = new AppUpdater(new AppUpdaterTests.FakeBackend { IsInstalled = false }, TimeProvider.System)
        };

        settings.ShowSection(SettingsViewModel.AboutSection);

        Assert.StartsWith("This copy of Olympus was not installed with the Olympus installer", settings.AppUpdateStatus);
        Assert.False(settings.CheckForUpdatesCommand.CanExecute(null));
        Assert.False(settings.IsAppUpdateReady);
        settings.Dispose();
    }

    [AvaloniaFact]
    public async Task The_launch_update_window_installs_with_no_clicks_and_does_not_start_the_old_version()
    {
        var backend = new AppUpdaterTests.FakeBackend();
        var started = 0;
        var window = new AppUpdateWindow(backend, new AppUpdateOffer("2.90.0", "2.90.0"), () => started++);
        window.Show();

        await window.RunAsync();

        Assert.Equal(["2.90.0"], backend.AppliedNow);
        Assert.Equal(0, started);
        Assert.StartsWith("Installing", window.StatusText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_failed_launch_update_starts_Olympus_as_it_is()
    {
        var backend = new AppUpdaterTests.FakeBackend { DownloadFails = new System.IO.IOException("offline") };
        var started = 0;
        var window = new AppUpdateWindow(backend, new AppUpdateOffer("2.90.0", "2.90.0"), () => started++);
        window.Show();

        await window.RunAsync();

        Assert.Equal(1, started);
        Assert.False(window.IsVisible);
        Assert.Empty(backend.AppliedNow);
    }

    [AvaloniaFact]
    public async Task Start_Without_Updating_or_closing_the_window_starts_Olympus_at_once_without_the_update()
    {
        var backend = new AppUpdaterTests.FakeBackend { HoldDownload = new TaskCompletionSource() };
        var started = 0;
        var window = new AppUpdateWindow(backend, new AppUpdateOffer("2.90.0", "2.90.0"), () => started++);
        window.Show();
        var run = window.RunAsync();

        window.Close();   // the window's close box: same as Start Without Updating
        await run;

        Assert.Equal(1, started);
        Assert.False(window.IsVisible);
        Assert.Empty(backend.AppliedNow);
    }
}

internal static class AppUpdateUiTestExtensions
{
    public static T GetLogicalDescendantsOfType<T>(this Control root, string name) where T : Control =>
        Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(root).OfType<T>().Single(c => c.Name == name);
}
