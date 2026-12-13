using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>
/// Back and Forward through the pages and Site Workspace records of this sign-in (SHL.05): the header's arrows and Alt+Left /
/// Alt+Right. Each page opens through its own sidebar command (access is checked again) with the account's last filters, as when it is
/// chosen in the sidebar; a kept page comes back as it was left.
/// </summary>
public partial class HomeViewModel
{
    /// <summary>The visits of this sign-in.</summary>
    public ShellHistory History { get; } = new();

    /// <summary>The clock the history stamps visits with (tests set their own).</summary>
    internal Func<DateTime> HistoryClock { get; set; } = () => DateTime.Now;

    /// <summary>The place Back or Forward is opening: visits on the way to it are not recorded.</summary>
    private ShellVisit? _historyTarget;

    [ObservableProperty] private string _backTip = "Back (Alt+Left)";
    [ObservableProperty] private string _forwardTip = "Forward (Alt+Right)";

    /// <summary>The place on screen now, as the history keeps it.</summary>
    private ShellVisit? CurrentVisit()
    {
        if (CurrentPageName is not { } page) return null;
        if (CurrentView is SiteWorkspaceViewModel { ShownRecord: { } record } workspace)
            return new ShellVisit(page, record.UnitId is null ? workspace.CrumbSiteName : workspace.RecordTitle, record.SiteId, record.UnitId);
        return new ShellVisit(page, ViewTitleName);
    }

    /// <summary>A page or record was shown (the breadcrumb follows it too): it goes in the history unless Back or Forward opened it.</summary>
    private void RecordVisit()
    {
        FollowCopyLink();
        if (CurrentVisit() is not { } visit) return;
        SaveLastVisit(visit);   // Resume where you left off (SHL.15)
        Timer.Follow();         // the header timer's Start follows the site on screen (SHL.13)
        if (_historyTarget is { } target)
        {
            if (ShellHistory.SamePlace(target, visit))
            {
                _historyTarget = null;
                return;
            }
            // On the way to the target (its page before its record): not a visit of its own.
            if (target.Page == visit.Page && visit.SiteId is null) return;
            _historyTarget = null;
        }
        History.Visit(visit, HistoryClock());
        UpdateHistoryTips();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void GoBack()
    {
        if (History.Back() is { } target) OpenVisit(target);
    }

    private bool CanGoBack() => History.CanGoBack;

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void GoForward()
    {
        if (History.Forward() is { } target) OpenVisit(target);
    }

    private bool CanGoForward() => History.CanGoForward;

    /// <summary>Opens a visit through the sidebar's and search's own commands (each checks access).</summary>
    private void OpenVisit(ShellVisit visit)
    {
        _historyTarget = visit;
        if (visit is { Page: ApplicationPageNames.SiteWorkspace, SiteId: { } siteId }) OpenSiteWorkspace(siteId, visit.UnitId);
        else if (visit.Page == ApplicationPageNames.SiteWorkspace) OpenSiteWorkspacePage(static page => page.ShowAllSites());
        else GoToPage(visit.Page);
        if (_historyTarget is { } target && CurrentVisit() is { } shown && ShellHistory.SamePlace(target, shown)) _historyTarget = null;
        UpdateHistoryTips();
    }

    private void UpdateHistoryTips()
    {
        BackTip = History.BackTarget is { } back ? $"Back to {back.Title} (Alt+Left)" : "Back (Alt+Left)";
        ForwardTip = History.ForwardTarget is { } forward ? $"Forward to {forward.Title} (Alt+Right)" : "Forward (Alt+Right)";
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }

    /// <summary>A new sign-in starts with no history.</summary>
    private void ForgetHistory()
    {
        _historyTarget = null;
        History.Clear();
        UpdateHistoryTips();
    }
}
