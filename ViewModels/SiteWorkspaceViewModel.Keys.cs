using System;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The site's keys and badges (B3.01): an Overview card for staff and the Keys and Badges… dialog.</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The card lists the items that need attention first and at most this many lines; the dialog has all of them.</summary>
    public const int KeyCardLines = 6;

    private OverviewCard? KeysCard(WorkspaceRecordData r)
    {
        if (r.Unit is not null || !ClientAccess.CanEdit(GlobalConfig.currentUser) || r.Site.SiteID is null) return null;
        var keys = r.Keys;
        var today = r.Today;
        var meta = keys.Count == 0 ? "none recorded"
            : keys.Count(k => k.StateOn(today) is KeyState.Overdue or KeyState.Lost) is > 0 and var attention ? $"{attention} need attention"
            : keys.Count.Plural("item");
        return new OverviewCard("Keys and badges", meta, Array.Empty<OverviewItem>(),
            keys.Take(KeyCardLines).Select(k => new WorkspaceFact(k.Label, k.StateText(today), k.StateOn(today) is KeyState.Overdue or KeyState.Lost)).ToList(),
            Array.Empty<ActivityEvent>(), "No keys, badges or fobs recorded: add the ones we hold for this site.",
            new RelayCommand(() => OpenKeys(r)), ViewAllText: keys.Count == 0 ? "Add" : "Manage");
    }

    private void OpenKeys(WorkspaceRecordData r)
    {
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new SiteKeysViewModel(Dialog, r.Site))
            .Dismissible()
            .WithSuccessCallback(_ => ReloadRecord())   // the dialog saves as it goes: the card is read again when it closes
            .WithCancelCallback(ReloadRecord)
            .Show();
    }

    private void OpenLoneWorker(WorkspaceRecordData r)
    {
        RegisterIdeaDialogs();
        Dialog.CreateDialog(new LoneWorkerViewModel(Dialog, GlobalConfig.currentUser!, r.Site))
            .Dismissible()
            .Show();
    }
}
