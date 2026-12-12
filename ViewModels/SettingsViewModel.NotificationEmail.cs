using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Notifications › Email (SET.03): the Email column can be used only while the sync service has a mail server
/// (D-NEW-W6MAIL). Without one, the column stays off and a line says why; the other channels work as before.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The sync service sends email, so a kind of notice can go to the account by email.</summary>
    [ObservableProperty] private bool _canEmailNotices;

    /// <summary>"Email needs a mail server on the sync service…" while the Email column is off; empty when it can be used.</summary>
    [ObservableProperty] private string _emailNoticesNote = string.Empty;

    private async Task LoadEmailChannelAsync()
    {
        var status = await EmailBridge.Current.StatusAsync();
        CanEmailNotices = status is { Sends: true };
        EmailNoticesNote = CanEmailNotices
            ? "Email goes to the address in your profile."
            : "Email needs a mail server on the sync service (Administration › Multi-user sync › Mail server).";
    }
}
