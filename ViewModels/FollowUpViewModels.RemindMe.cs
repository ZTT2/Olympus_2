using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

// Remind me (Q8) on the selected follow-up: the shared dialog, opened from the page's right-click menu.
public partial class FollowUpsViewModel
{
    /// <summary>Remind Me… needs a selected follow-up and a staff account.</summary>
    public bool CanRemindMe => Selected is not null && Olympus_2.Data.GlobalConfig.currentUser is { } user && !ClientAccess.IsClient(user);

    [RelayCommand(CanExecute = nameof(CanRemindMe))]
    private void RemindMe()
    {
        if (Selected is not { } row) return;
        var problem = RemindMeViewModel.Open(Dialog, ReminderKind.FollowUp, Reminders.UidOf("TestIssues", row.Issue.Id), row.Issue.TestName);
        if (problem is not null) NotifyUser("Remind me", problem, success: false);
    }
}
