using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>My open drafts: the signed-in account's Draft test sessions, newest first, each with Resume.</summary>
public partial class DashboardViewModel
{
    /// <summary>The account's Draft test sessions (<see cref="OpenDrafts.For"/>), newest first.</summary>
    public BulkObservableCollection<OpenDraft> MyOpenDrafts { get; } = new();

    /// <summary>The card shows only when there is a draft to resume, and never for a client account.</summary>
    public bool HasMyOpenDrafts => MyOpenDrafts.Count > 0 && CurrentUser.AccessLevel != AccessLevels.Client;

    /// <summary>The card's header hint: "2 drafts".</summary>
    public string MyOpenDraftsText => MyOpenDrafts.Count.Plural("draft");

    private void LoadMyOpenDrafts()
    {
        var user = CurrentUser;
        _ = Loading.RunHeavy("your open drafts",
            () => user.AccessLevel == AccessLevels.Client ? new List<OpenDraft>() : OpenDrafts.For(user),
            drafts =>
            {
                _allDrafts = drafts;
                ShowMyOpenDrafts();
            });
    }

    private IReadOnlyList<OpenDraft> _allDrafts = [];

    /// <summary>The drafts of the chosen site group.</summary>
    private void ShowMyOpenDrafts()
    {
        MyOpenDrafts.ReplaceAll(_allDrafts.Where(d => GroupChoice.Keep(d.SiteId)).ToList());
        DraftRows = MyOpenDrafts.Select(d => new DraftRow(d, System.DateTime.Today)).ToList();
        OnPropertyChanged(nameof(HasMyOpenDrafts));
        OnPropertyChanged(nameof(MyOpenDraftsText));
        ShowNextActions();
    }

    /// <summary>Resume: the draft open in the testing dialog, over its unit's Test Results tab.</summary>
    [RelayCommand]
    private void ResumeDraft(OpenDraft? draft)
    {
        if (draft is null) return;
        OpenRequested?.Invoke(DashboardDestination.ExistingTest(draft.SiteId, draft.UnitId, draft.SessionId));
    }
}
