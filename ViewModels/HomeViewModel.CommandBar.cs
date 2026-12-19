using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The command palette (Ctrl+Shift+P, or &gt; in Search) over the shell, and the steps of its commands that no other part of the shell has.</summary>
public partial class HomeViewModel
{
    private CommandBarViewModel? _commandBar;

    /// <summary>The command bar, drawn by <c>CommandBarView</c> over the whole shell.</summary>
    public CommandBarViewModel CommandBar => _commandBar ??= new CommandBarViewModel(
        () => AppCommands.For(this, GlobalConfig.currentUser, ShellView), () => GlobalConfig.currentUser?.UserId);

    /// <summary>What the shell's view can do for the command bar; set by <c>HomeView</c>.</summary>
    internal ShellViewActions? ShellView { get; set; }

    /// <summary>Opens the command bar from the sidebar Jump pill.</summary>
    [RelayCommand]
    private void OpenCommandBar() => CommandBar.Open();

    /// <summary>Opens Settings at a section; a section hidden from the account leaves Settings at its first one.</summary>
    internal void OpenSettingsSection(string key) =>
        Open<SettingsViewModel>(ApplicationPageNames.Settings, "Settings", settings =>
        {
            WireSettings(settings);
            settings.ShowSection(key);
        });

    /// <summary>Opens Settings › About Olympus, where the result shows, and checks for an app update.</summary>
    internal void CheckForUpdates() =>
        Open<SettingsViewModel>(ApplicationPageNames.Settings, "Settings", settings =>
        {
            WireSettings(settings);
            settings.ShowSection(SettingsViewModel.AboutSection);
            if (settings.CheckForUpdatesCommand.CanExecute(null)) settings.CheckForUpdatesCommand.Execute(null);
        });

    /// <summary>Changes the Mode (Dark, Light, System) and saves it, as Settings › Appearance does; an open Settings page does it itself.</summary>
    internal void ChooseMode(string mode)
    {
        if (CurrentView is SettingsViewModel settings)
        {
            settings.SetModeCommand.Execute(mode);
            return;
        }
        var chosen = UiScaleService.Settings;
        chosen.Theme = ThemeService.NormalizeMode(mode);
        ThemeService.Apply(chosen.Theme, chosen.Colours);
        UiScaleService.Save();
        // Follow My Account (SET.17): does nothing while it is off.
        Attempt(RoamingAppearance.Push, "Could not store your appearance for your account.");
    }
}
