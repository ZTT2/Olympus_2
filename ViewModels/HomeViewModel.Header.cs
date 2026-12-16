using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A part of the header's breadcrumb (SHL-05): a link to a place above, or the place on screen (no command).</summary>
public sealed record ShellCrumb(string Text, IRelayCommand? Open, bool ShowsSeparator)
{
    public bool IsLink => Open is not null;

    public bool IsCurrent => Open is null;
}

/// <summary>
/// The shell's header and sidebar wiring (SHL-01, SHL-05, SHL-06): the breadcrumb (where you are, each part clickable), the site
/// switcher and Recent places (<see cref="Places"/>), and the sync status flyout's conflict actions (its question, All conflicts).
/// </summary>
public partial class HomeViewModel
{
    /// <summary>The site switcher in the sidebar and the search box's Recent group.</summary>
    public ShellPlacesViewModel Places { get; } = new();

    /// <summary>The header's breadcrumb: "Site Workspace / Cedar Ridge Imaging / CT 2", or the page's name alone.</summary>
    public BulkObservableCollection<ShellCrumb> Crumbs { get; } = new();

    private SiteWorkspaceViewModel? _watchedWorkspace;
    private (int SiteId, int? UnitId)? _rememberedRecord;
    private bool _workspaceFollowQueued;

    private void WireShellHeader()
    {
        Places.OpenRequested += OpenPlace;
        Places.AllSitesRequested += () => OpenSiteWorkspacePage(static page =>
        {
            page.SetReturn(null, null);
            page.ShowAllSites();
        });
        SyncStatus.Confirm = ConfirmInShell;
        SyncStatus.OpenAllConflicts = () => GoToPage(CanOpenAdmin ? ApplicationPageNames.Admin : ApplicationPageNames.Settings);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CurrentView) or nameof(ViewTitleName)) FollowPage();
        };
    }

    /// <summary>A page opened: the account's places are read (a new sign-in), the Site Workspace is watched, the breadcrumb rebuilt.</summary>
    private void FollowPage()
    {
        Places.Follow();
        FollowShellOptions();
        if (!ReferenceEquals(_watchedWorkspace, CurrentView))
        {
            if (_watchedWorkspace is { } old) old.PropertyChanged -= OnWorkspaceChanged;
            _watchedWorkspace = CurrentView as SiteWorkspaceViewModel;
            _rememberedRecord = null;
            if (_watchedWorkspace is { } shown) shown.PropertyChanged += OnWorkspaceChanged;
        }
        FollowWorkspace();
    }

    /// <summary>The Site Workspace's record changes in several steps: the breadcrumb and recent places follow once it has settled.</summary>
    private void OnWorkspaceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SiteWorkspaceViewModel.RecordTitle) or nameof(SiteWorkspaceViewModel.HasRecord)
            or nameof(SiteWorkspaceViewModel.IsSitePickerOpen) or nameof(SiteWorkspaceViewModel.CrumbSiteName) or nameof(SiteWorkspaceViewModel.HostedEditor))) return;
        if (_workspaceFollowQueued) return;
        _workspaceFollowQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _workspaceFollowQueued = false;
            FollowWorkspace();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void FollowWorkspace()
    {
        RememberWorkspaceRecord();
        RebuildCrumbs();
        RecordVisit();   // Back and Forward (SHL.05)
        FollowRecordTabs();   // the strip's active tab (Q32)
    }

    /// <summary>The Site Workspace's record goes first in the recent places: its site, and its unit.</summary>
    private void RememberWorkspaceRecord()
    {
        if (_watchedWorkspace is not { ShownRecord: { } record } workspace || record == _rememberedRecord) return;
        _rememberedRecord = record;
        Places.Remember(new ShellPlace { Kind = SearchHit.Site, Id = record.SiteId, SiteId = record.SiteId, Title = workspace.CrumbSiteName });
        if (record.UnitId is { } unitId)
            Places.Remember(new ShellPlace
            {
                Kind = SearchHit.Unit, Id = unitId, SiteId = record.SiteId, UnitId = unitId, Title = workspace.RecordTitle,
                Subtitle = workspace.CrumbSiteName
            });
    }

    /// <summary>
    /// The breadcrumb: in the Site Workspace "Site Workspace / site / unit" (Site Workspace opens the site cards, the site opens the
    /// site); on any other page its name alone.
    /// </summary>
    private void RebuildCrumbs()
    {
        var parts = new List<(string Text, Action? Open)>();
        if (CurrentView is SiteWorkspaceViewModel { ShownRecord: { } record } workspace)
        {
            parts.Add((ViewTitleName, () => OpenSiteWorkspacePage(static page => page.ShowAllSites())));
            if (record.UnitId is null) parts.Add((workspace.CrumbSiteName, null));
            else
            {
                parts.Add((workspace.CrumbSiteName, () => OpenSiteWorkspace(record.SiteId, null)));
                parts.Add((workspace.RecordTitle, null));
            }
        }
        else parts.Add((ViewTitleName, null));

        var crumbs = new List<ShellCrumb>();
        for (var i = 0; i < parts.Count; i++)
            crumbs.Add(new ShellCrumb(parts[i].Text, parts[i].Open is { } open ? new RelayCommand(open) : null, i > 0));
        Crumbs.ReplaceAll(crumbs);
    }

    /// <summary>A search result opened: a site, unit or test goes first in the recent places.</summary>
    private void RememberPlace(SearchHit hit)
    {
        if (ShellPlace.From(hit, DateTime.Now) is { } place) Places.Remember(place);
    }

    /// <summary>
    /// A recent or pinned place: in the Site Workspace (a test on its unit's Tests tab). Accounts without the Site Workspace open
    /// it as the search result it came from.
    /// </summary>
    internal void OpenPlace(ShellPlace place)
    {
        if (!CanOpenPhysicistApplications)
        {
            OpenSearchHit(place.ToHit());
            return;
        }
        var request = place.Kind switch
        {
            SearchHit.Test when place.UnitId is { } unitId => SiteWorkspaceRequest.Test(place.SiteId, unitId, place.Id),
            SearchHit.Unit => new SiteWorkspaceRequest(place.SiteId, place.UnitId ?? place.Id),
            _ => new SiteWorkspaceRequest(place.SiteId, null)
        };
        OpenSiteWorkspace(request);
    }

    /// <summary>A question in the shell's dialog (the sync status flyout's Use This Version): the action, or Cancel.</summary>
    private void ConfirmInShell(string title, string message, string action, Action yes) =>
        Dialog.CreateDialog(title, message)
            .WithPrimaryButton(action, () =>
                {
                    Dialog.Close(true);
                    yes();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
}
