using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Security › Trusted Timestamp (B4.14): the address of the RFC 3161 time-stamp authority that stamps the certificate
/// signature of signed reports made on this computer. Off until set; the field shows a free public authority as a suggestion only.
/// </summary>
public partial class AdminViewModel
{
    public string TimestampSuggestion => $"e.g. {TimestampSettings.SuggestedUrl}";

    [ObservableProperty] private string? _timestampUrl = TimestampSettings.Url?.ToString();

    [ObservableProperty] private string _timestampStatus = TimestampStatusText();

    [ObservableProperty] private bool _hasPendingStamps = TimestampQueue.Read().Count > 0;

    private static string TimestampStatusText()
    {
        if (TimestampSettings.Url is not { } url)
            return "Off. A signed report's certificate signature carries this computer's clock. Set a time-stamp authority to have a trusted time added (RFC 3161), so the signature stays checkable after the certificate expires.";
        var waiting = TimestampQueue.Read().Count;
        var last = ReportSigning.LastTimestamp.State == TimestampState.Off ? "No report signed yet in this session." : ReportSigning.LastTimestamp.Text;
        return $"On: {url.Host}. {last}" + (waiting > 0 ? $" {waiting} saved report{(waiting == 1 ? " is" : "s are")} waiting for a timestamp." : string.Empty);
    }

    [RelayCommand]
    private void SaveTimestamp()
    {
        if (!Try("Trusted timestamp", () => TimestampSettings.Save(TimestampUrl),
                string.IsNullOrWhiteSpace(TimestampUrl) ? "Trusted timestamps are off." : "Signed reports made on this computer are sent for a trusted timestamp.",
                "Could not save the time-stamp authority.")) return;
        TimestampStatus = TimestampStatusText();
    }

    [RelayCommand]
    private async Task StampPending()
    {
        var (stamped, waiting) = await TimestampQueue.StampPendingAsync();   // an authority that can't be reached leaves the file waiting
        HasPendingStamps = waiting > 0;
        TimestampStatus = TimestampStatusText();
        NotifyUser("Trusted timestamp", waiting == 0 ? $"{stamped} saved report{(stamped == 1 ? "" : "s")} stamped."
            : $"{stamped} stamped, {waiting} still waiting for the authority.", success: waiting == 0);
    }
}
