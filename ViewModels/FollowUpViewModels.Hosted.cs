using System.Linq;
using ShadUI;

namespace Olympus_2.ViewModels;

// The Follow-ups sheet hosted by the Site Workspace (FUP-04, SWS-01): the hub keeps one FollowUpsViewModel and shows one follow-up
// in this page's own sheet (FollowUpSheetView: Save, Resolve… with Undo, Mark Site Told, history), so a follow-up has one editor
// wherever it is opened. In the hub the sheet's "Open in Site Workspace" is hidden (it is already there).
public partial class FollowUpsViewModel
{
    /// <summary>Shown in the Site Workspace's side sheet (no hand-off back to the hub).</summary>
    public bool IsHostedInHub { get; private init; }

    /// <summary>The follow-up the hub asked for; selected once the follow-ups have been read.</summary>
    private int? _hostedIssueId;

    /// <summary>The hub's follow-up has been put in the sheet since <see cref="ShowIssue"/> (so a closed sheet means the user closed it).</summary>
    public bool HasShownIssue { get; private set; }

    /// <summary>The view model the Site Workspace hosts: its toasts (Undo) go to the hub's toast host.</summary>
    public static FollowUpsViewModel ForHub(ToastManager toasts)
    {
        var vm = new FollowUpsViewModel { Toast = toasts, IsHostedInHub = true };
        vm.Loading.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoadState.LastLoaded)) vm.SelectHostedIssue();
        };
        return vm;
    }

    /// <summary>Shows the follow-up <paramref name="issueId"/> in the sheet, from a fresh read (the hub may hold a newer one).</summary>
    public void ShowIssue(int issueId)
    {
        _hostedIssueId = issueId;
        HasShownIssue = false;
        if (_all.Any(r => r.Issue.Id == issueId)) SelectHostedIssue();
        Refresh();
    }

    private void SelectHostedIssue()
    {
        if (_hostedIssueId is not { } id || _all.FirstOrDefault(r => r.Issue.Id == id) is not { } row) return;
        if (Selected?.Issue.Id != id) Selected = row;
        HasShownIssue = true;
        _hostedIssueId = null;
    }
}
