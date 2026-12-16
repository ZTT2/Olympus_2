using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Start page (SET-08, physicists and administrators): where Olympus opens after signing in, the Dashboard, Boards or
/// the Site Workspace. Kept for the account on this computer (<see cref="StartPageStore"/>); applied at once with Undo.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The section shows for the accounts that start on the Dashboard today (trainees and clients have one start page).</summary>
    public bool CanChooseStartPage => GlobalConfig.currentUser is { CanUsePhysicistApplications: true, UserId: not null };

    /// <summary>Where the start page choice is kept (tests use their own).</summary>
    internal StartPageStore StartStore { get; set; } = StartPageStore.Default;

    public IReadOnlyList<string> StartPageChoices { get; } =
        [StartPageState.Dashboard, StartPageState.Boards, StartPageState.SiteWorkspace];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStartDashboard), nameof(IsStartBoards), nameof(IsStartSiteWorkspace))]
    private string _startOn = StartPageState.Dashboard;

    public bool IsStartDashboard => StartOn == StartPageState.Dashboard;
    public bool IsStartBoards => StartOn == StartPageState.Boards;
    public bool IsStartSiteWorkspace => StartOn == StartPageState.SiteWorkspace;

    private void LoadStartPage()
    {
        if (GlobalConfig.currentUser is { UserId: { } id }) StartOn = StartStore.StartOn(id);
        LoadShellOptions();
        LoadPins();
    }

    /// <summary>The Start on segments: saved at once, with Undo.</summary>
    [RelayCommand]
    private void SetStartPage(string? choice)
    {
        if (GlobalConfig.currentUser is not { UserId: { } id }) return;
        var before = StartOn;
        var after = StartPageState.Normalize(choice);
        if (after == before) return;
        RecordChange(StartSection, "Start page", before, after, "Start page", before);
        DoWithUndo("Settings", $"Olympus starts on {after}", () => SaveStartPage(id, after), () => SaveStartPage(id, before),
            static () => { }, "The start page could not be saved.");
    }

    private void SaveStartPage(int userId, string value)
    {
        var state = StartStore.Load(userId);
        state.StartOn = value;
        if (!StartStore.Save(userId, state))
            throw new System.IO.IOException("The start page could not be saved.");
        StartOn = value;
    }

    // ---- Show counts in the sidebar (SHL.07) and Offer to resume (SHL.15): this account, this computer ----

    /// <summary>The shell reads the account's sidebar options again (set by the shell when it opens Settings).</summary>
    public System.Action? ShellOptionsChanged { get; set; }

    private bool _loadingShellOptions;

    /// <summary>Counts beside Messages, Follow-ups and Boards in the sidebar.</summary>
    [ObservableProperty] private bool _showSidebarCounts = true;

    /// <summary>At sign-in, offer to open the pages of the last session again.</summary>
    [ObservableProperty] private bool _offerResume = true;

    /// <summary>The offline readiness indicator beside the sync pill (SHL.16).</summary>
    [ObservableProperty] private bool _showOfflineReadiness = true;

    /// <summary>Each site, unit and test opens in a record tab of its own (Q32).</summary>
    [ObservableProperty] private bool _openRecordsInTabs;

    /// <summary>The taskbar list and the key for every program (Q85) exist here (Windows).</summary>
    public bool HasDesktopShortcuts => DesktopShortcuts.Current.IsSupported;

    /// <summary>The units opened last on the taskbar button's menu.</summary>
    [ObservableProperty] private bool _showUnitsOnTaskbar;

    public System.Collections.Generic.IReadOnlyList<string> CaptureKeys { get; } = [.. System.Linq.Enumerable.Select(GlobalKeyChoice.All, k => k.Text), GlobalKeyChoice.Off];

    /// <summary>The key for Quick capture in every program, or Off.</summary>
    [ObservableProperty] private string _captureKey = GlobalKeyChoice.All[0].Text;

    private void LoadShellOptions()
    {
        if (GlobalConfig.currentUser is not { UserId: { } id }) return;
        var state = StartStore.Load(id);
        _loadingShellOptions = true;
        try
        {
            ShowSidebarCounts = state.SidebarCounts;
            OfferResume = state.OfferResume;
            ShowOfflineReadiness = state.OfflineReadiness;
            OpenRecordsInTabs = state.RecordsInTabs;
            ShowUnitsOnTaskbar = state.UnitsOnTaskbar;
            CaptureKey = GlobalKeyChoice.Named(state.CaptureKey)?.Text ?? GlobalKeyChoice.Off;
        }
        finally
        {
            _loadingShellOptions = false;
        }
    }

    partial void OnShowSidebarCountsChanged(bool value) => SaveShellOption(s => s.SidebarCounts = value);

    partial void OnOfferResumeChanged(bool value) => SaveShellOption(s => s.OfferResume = value);

    partial void OnShowOfflineReadinessChanged(bool value) => SaveShellOption(s => s.OfflineReadiness = value);

    partial void OnOpenRecordsInTabsChanged(bool value) => SaveShellOption(s => s.RecordsInTabs = value);

    partial void OnShowUnitsOnTaskbarChanged(bool value)
    {
        SaveShellOption(s => s.UnitsOnTaskbar = value);
        if (!_loadingShellOptions) DesktopShortcuts.Current.Apply();
    }

    partial void OnCaptureKeyChanged(string value)
    {
        if (_loadingShellOptions || value is null) return;
        SaveShellOption(s => (s.CaptureKey, s.CaptureKeyTaken) = (value, null));   // a key chosen again is told again
        DesktopShortcuts.Current.Apply();
    }

    private void SaveShellOption(System.Action<StartPageState> change)
    {
        if (_loadingShellOptions || GlobalConfig.currentUser is not { UserId: { } id }) return;
        var state = StartStore.Load(id);
        change(state);
        if (!StartStore.Save(id, state)) NotifyUser("Settings", "The setting could not be saved.", success: false);
        ShellOptionsChanged?.Invoke();
    }
}
