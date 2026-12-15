using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Notifications › Email (SET.03): the Email column can be used only while the sync service has a mail server
/// (D330). Without one, the column stays off and a line says why; the other channels work as before. Notices go only to
/// the profile address after the account confirmed it with a code the service emails there (Send Code, then Confirm).
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>Settings › Notifications › Visit reminders (Q65).</summary>
    public VisitReminderSettingsViewModel VisitReminders { get; private set; } = new();

    /// <summary>Settings › Notifications › Scheduled exports (Q80).</summary>
    public ExportScheduleSettingsViewModel ExportSchedules => _exportSchedules ??= new(SimulationDialog);

    private ExportScheduleSettingsViewModel? _exportSchedules;

    /// <summary>The sync service sends email, so a kind of notice can go to the account by email.</summary>
    [ObservableProperty] private bool _canEmailNotices;

    /// <summary>"Email needs a mail server on the sync service…" while the Email column is off; else where email goes.</summary>
    [ObservableProperty] private string _emailNoticesNote = string.Empty;

    /// <summary>The profile address is not confirmed yet: Send Code, the code box and Confirm show.</summary>
    [ObservableProperty] private bool _needsAddressConfirm;

    /// <summary>The code the user types from the confirmation email.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ConfirmAddressCommand))] private string _addressCode = string.Empty;

    /// <summary>What the last Send Code or Confirm did; empty before.</summary>
    [ObservableProperty] private string _addressStatus = string.Empty;

    private async Task LoadEmailChannelAsync()
    {
        var status = await EmailBridge.Current.StatusAsync();
        CanEmailNotices = status is { Sends: true };
        NeedsAddressConfirm = false;
        if (!CanEmailNotices)
        {
            EmailNoticesNote = "Email needs a mail server on the sync service (Administration › Multi-user sync › Mail server).";
            return;
        }

        var (address, problem) = await EmailBridge.Current.NoticeAddressAsync();
        if (problem is not null)
        {
            EmailNoticesNote = problem;
            return;
        }
        if (address?.Address is not { } to)
        {
            EmailNoticesNote = "Add an email address to your profile to get notices by email.";
            return;
        }
        NeedsAddressConfirm = !address.Confirmed;
        EmailNoticesNote = address.Confirmed
            ? $"Email goes to {to}."
            : $"Confirm {to} before notices go there: send a code to it, then type the code here.";
    }

    /// <summary>Send Code: the service emails a six-digit code to the profile address.</summary>
    [RelayCommand]
    private async Task SendAddressCode() =>
        AddressStatus = await EmailBridge.Current.SendAddressCodeAsync() ?? "The code is sent. It works for 30 minutes.";

    private bool CanConfirmAddress() => AddressCode.Trim().Length == 6;

    /// <summary>Confirm: the typed code confirms the profile address; notices by email then go there.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirmAddress))]
    private async Task ConfirmAddress()
    {
        if (await EmailBridge.Current.ConfirmAddressAsync(AddressCode.Trim()) is { } problem)
        {
            AddressStatus = problem;
            return;
        }
        AddressCode = string.Empty;
        AddressStatus = string.Empty;
        await LoadEmailChannelAsync();
    }
}
