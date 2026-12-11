using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.ViewModels.Messages;

namespace Olympus_2.ViewModels;

/// <summary>The Messages page (item 30, D???): staff and client accounts open it; trainees do not.</summary>
public partial class HomeViewModel
{
    /// <summary>Administrators, physicists and client accounts write messages (trainees have no sites).</summary>
    public static bool CanOpenMessages => GlobalConfig.currentUser is { } user && (user.CanUsePhysicistApplications || ClientAccess.IsClient(user));

    [RelayCommand]
    private void GoToMessages() => OpenMessages(null);

    /// <summary>Opens the Messages page, at one conversation, request or follow-up when <paramref name="key"/> is given.</summary>
    internal void OpenMessages(string? key)
    {
        if (!CanOpenMessages) return;
        Open<MessagesViewModel>(ApplicationPageNames.Messages, MessagesViewModel.Title, page =>
        {
            if (key is not null) page.OpenKey(key);
        });
    }
}
