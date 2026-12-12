using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Security › Claude API (RES.06): the API key and model id Fill from Document uses, kept in this computer's
/// secret store (never in AppSettings, never synced). The key is never shown again once saved.
/// </summary>
public partial class AdminViewModel
{
    [ObservableProperty] private string? _claudeApiKey;

    [ObservableProperty] private string? _claudeModel = ClaudeSpecReader.Model;

    [ObservableProperty] private string _claudeApiStatus = ClaudeStatus();

    public bool CanStoreClaudeKey => ClaudeSpecReader.CanStoreKey;

    private static string ClaudeStatus() => !ClaudeSpecReader.CanStoreKey
        ? "This computer has no secret store open, so a key can't be kept here. Fill from Document uses its rules alone."
        : ClaudeSpecReader.HasKey
            ? "A key is set on this computer. Fill from Document sends only a spec sheet's text to the Claude API."
            : "No key is set. Fill from Document uses its rules alone. With a key it also asks the Claude API (spec sheet text only).";

    [RelayCommand]
    private void SaveClaudeApi()
    {
        if (!Try("Claude API", () => ClaudeSpecReader.Save(ClaudeApiKey, ClaudeModel), "The Claude API settings are saved on this computer.",
                "Could not save the Claude API key.")) return;
        ClaudeApiKey = null;
        ClaudeModel = ClaudeSpecReader.Model;
        ClaudeApiStatus = ClaudeStatus();
    }

    [RelayCommand]
    private void RemoveClaudeApi()
    {
        if (!Try("Claude API", ClaudeSpecReader.RemoveKey, "The Claude API key is removed from this computer.", "Could not remove the key.")) return;
        ClaudeApiStatus = ClaudeStatus();
    }
}
