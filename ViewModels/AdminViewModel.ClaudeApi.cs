using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Security › Claude API: the API key and model id of the Claude assistant (<see cref="ClaudeClient"/>), used by
/// Fill from Document (RES.06) and Ask Olympus in the search box (SHL.20). Kept in this computer's secret store (never in
/// AppSettings, never synced). The key is never shown again once saved.
/// </summary>
public partial class AdminViewModel
{
    [ObservableProperty] private string? _claudeApiKey;

    [ObservableProperty] private string? _claudeModel = ClaudeClient.Model;

    [ObservableProperty] private string _claudeApiStatus = ClaudeStatus();

    /// <summary>B3.29: Claude checks pictures for patient details before they are attached (off by default; saved with Save Key).</summary>
    [ObservableProperty] private bool _claudeChecksPictures = ClaudeClient.ChecksAttachedPictures;

    public bool CanStoreClaudeKey => ClaudeClient.CanStoreKey;

    private static string ClaudeStatus() => !ClaudeClient.CanStoreKey
        ? "This computer has no secret store open, so a key can't be kept here. Fill from Document and Ask Olympus use their rules alone."
        : ClaudeClient.HasKey
            ? "A key is set on this computer. Fill from Document sends only a spec sheet's text, Ask Olympus only the question typed. " +
              "Patient details, e-mail addresses and phone numbers are cut out first; answers are marked AI-made."
            : "No key is set. Fill from Document and Ask Olympus use their rules alone (no AI). With a key they also ask the Claude API.";

    [RelayCommand]
    private void SaveClaudeApi()
    {
        if (!Try("Claude API", () =>
                {
                    ClaudeClient.Save(ClaudeApiKey, ClaudeModel);
                    ClaudeClient.SetChecksAttachedPictures(ClaudeChecksPictures);
                }, "The Claude API settings are saved on this computer.",
                "Could not save the Claude API key.")) return;
        ClaudeApiKey = null;
        ClaudeModel = ClaudeClient.Model;
        ClaudeChecksPictures = ClaudeClient.ChecksAttachedPictures;
        ClaudeApiStatus = ClaudeStatus();
    }

    [RelayCommand]
    private void RemoveClaudeApi()
    {
        if (!Try("Claude API", ClaudeClient.RemoveKey, "The Claude API key is removed from this computer.", "Could not remove the key.")) return;
        ClaudeChecksPictures = ClaudeClient.ChecksAttachedPictures;
        ClaudeApiStatus = ClaudeStatus();
    }
}
