using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The signed-in account's shell options (Settings › Start page, kept in <see cref="StartPageStore"/>): the sidebar's counts (SHL.07)
/// and Resume where you left off (SHL.15). Read once per account, at its first page, and again when Settings changes one. Also the
/// header tools that belong to one sign-in: the Undo list (SHL.12) and the header timer (SHL.13).
/// </summary>
public partial class HomeViewModel
{
    /// <summary>
    /// The signed-in account's per-computer preferences, applied when the shell opens: Settings › Appearance › Colour coding
    /// and the account's own keys for the shell's shortcuts (Settings › Keyboard shortcuts, SET.14).
    /// </summary>
    private static void ApplyAccountPreferences()
    {
        ColourCodingService.ApplyFor(GlobalConfig.currentUser?.UserId);
        ShortcutBindings.ApplyFor(GlobalConfig.currentUser?.UserId);
        // Follow my account (SET.17): the appearance and text size the account takes to every computer.
        try
        {
            RoamingAppearance.ApplyForSignedIn();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the account's roaming appearance", e);
        }
    }

    /// <summary>Where the shell options are kept (tests use their own).</summary>
    internal StartPageStore ShellOptionsStore { get; set; } = StartPageStore.Default;

    private int? _shellOptionsFor;
    private ShellVisit? _savedVisit;

    private UndoListViewModel? _undoList;
    private HeaderTimerViewModel? _timer;
    private Avalonia.Threading.DispatcherTimer? _timerTicker;

    /// <summary>The Undo list in the header (SHL.12).</summary>
    public UndoListViewModel UndoList => _undoList ??= new UndoListViewModel(UndoJournal.Shared);

    /// <summary>The header timer (SHL.13), on the Site Workspace's site.</summary>
    public HeaderTimerViewModel Timer => _timer ??= NewTimer();

    /// <summary>App-wide wait timers shown as compact pills in the shell header (still visible after closing the testing dialog).</summary>
    public WaitTimers WaitTimers => WaitTimers.Current;

    /// <summary>Quick wait-timer preset lengths offered from the shell Tools menu.</summary>
    public IReadOnlyList<string> WaitTimerPresets { get; } = ["1 min", "2 min", "5 min", "10 min"];

    [RelayCommand]
    private void RemoveWaitTimer(WaitTimer? timer)
    {
        if (timer is not null) WaitTimers.Remove(timer);
    }

    [RelayCommand]
    private void StartWaitTimerPreset(string? length)
    {
        if (WaitDuration.TryParse(length) is { } duration) WaitTimers.Start("Wait timer", duration);
    }

    private OfflineReadinessViewModel? _offlineReadiness;

    /// <summary>The offline readiness indicator beside the sync pill (SHL.16): the next working day's sites and their offline packs.</summary>
    public OfflineReadinessViewModel OfflineReadiness => _offlineReadiness ??= new OfflineReadinessViewModel(() => GlobalConfig.currentUser);

    private HeaderTimerViewModel NewTimer()
    {
        var timer = new HeaderTimerViewModel(() => CurrentView is SiteWorkspaceViewModel { ShownRecord: { } r } ? r.SiteId : null,
            () => GlobalConfig.currentUser);
        timer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(HeaderTimerViewModel.IsRunning)) return;
            if (timer.IsRunning)
            {
                _timerTicker ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(1), Avalonia.Threading.DispatcherPriority.Background,
                    (_, _) => timer.Tick());
                _timerTicker.Start();
            }
            else _timerTicker?.Stop();
        };
        return timer;
    }

    /// <summary>Settings opened from the shell: its tour button and its shell options call back here.</summary>
    private void WireSettings(SettingsViewModel settings)
    {
        settings.StartTour = StartTour;
        settings.ShellOptionsChanged = ApplyShellOptions;
    }

    /// <summary>Reads the shell options for a newly signed-in account (once per account, at its first page).</summary>
    private void FollowShellOptions()
    {
        var userId = GlobalConfig.currentUser?.UserId;
        if (userId == _shellOptionsFor) return;
        _shellOptionsFor = userId;
        _savedVisit = null;
        ForgetHistory();
        UndoList.Forget();   // the last account's changes can't be undone by this one
        if (!CanOpenPhysicistApplications)
        {
            IsPracticeExpanded = false;
            IsPhysicsToolsExpanded = true;
            IsEducationExpanded = true;
        }
        else
        {
            IsPracticeExpanded = false;
            IsPhysicsToolsExpanded = false;
            IsEducationExpanded = false;
        }
        ApplyShellOptions();
        if (userId is not { } id)
        {
            OfflineReadiness.Apply(DateTime.Today, []);
            return;
        }
        OfferWhatsNew(id);
        OfferResume(id);
        _ = OfflineReadiness.RefreshAsync();   // the next working day's sites (SHL.16)
    }

    /// <summary>Applies the signed-in account's shell options now.</summary>
    internal void ApplyShellOptions()
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        var state = ShellOptionsStore.Load(id);
        NotificationCentre.ShowsSidebarCounts = state.SidebarCounts;
        OfflineReadiness.IsTurnedOn = state.OfflineReadiness;
        RecordTabs.OpensByItself = state.RecordsInTabs;
    }

    /// <summary>The place Resume offers at this sign-in (SHL.15), or null.</summary>
    public ShellVisit? ResumeTarget { get; private set; }

    /// <summary>
    /// Resume where you left off (SHL.15): at sign-in, when the account's last place on this computer is not the start page, a toast
    /// offers to open it again (Open). The page opens through its sidebar command (access checked again) with the account's last
    /// filters; a site or unit that is gone, or not visible any more, simply isn't opened.
    /// </summary>
    private void OfferResume(int userId)
    {
        ResumeTarget = null;
        var state = ShellOptionsStore.Load(userId);
        if (!state.OfferResume || state.LastPage is null || !Enum.TryParse<ApplicationPageNames>(state.LastPage, out var page)) return;
        var last = new ShellVisit(page, state.LastTitle ?? page.ToString(), state.LastSiteId, state.LastUnitId);
        if (last.SiteId is null && last.Page.ToString() == StartPageOf(state)) return;   // the start page opens anyway
        ResumeTarget = last;
        UserNotices.Info("Resume where you left off", $"You last had {last.Title} open on this computer.", () =>
        {
            if (GlobalConfig.currentUser?.UserId == userId) OpenVisit(last);
        });
    }

    private static string StartPageOf(StartPageState state) => StartPageState.Normalize(state.StartOn) switch
    {
        StartPageState.Boards => nameof(ApplicationPageNames.Boards),
        StartPageState.SiteWorkspace => nameof(ApplicationPageNames.SiteWorkspace),
        _ => nameof(ApplicationPageNames.Dashboard)
    };

    /// <summary>Keeps the place on screen as the account's last place on this computer (SHL.15), when it changed.</summary>
    private void SaveLastVisit(ShellVisit visit)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id || _shellOptionsFor != id) return;
        if (_savedVisit is { } saved && ShellHistory.SamePlace(saved, visit) && saved.Title == visit.Title) return;
        if (visit.Page is ApplicationPageNames.Login or ApplicationPageNames.Home) return;
        _savedVisit = visit;
        var state = ShellOptionsStore.Load(id);
        state.LastPage = visit.Page.ToString();
        state.LastTitle = visit.Title;
        state.LastSiteId = visit.SiteId;
        state.LastUnitId = visit.UnitId;
        ShellOptionsStore.Save(id, state);
    }

    /// <summary>
    /// Before the account signs out (or Olympus closes): the header timer stops and saves its time while the account is still
    /// signed in, and the record tabs, the quick capture text, the command bar and every dialog of the shell leave the window.
    /// </summary>
    public void BeforeSignOut()
    {
        if (_timer is { IsRunning: true } timer) timer.StopAndSave();
        RecordTabs.Forget();   // the next account never sees these names (Q32)
        _quickCapture?.Clear();
        _commandBar?.Forget();
        CloseDialogs();
    }
}
