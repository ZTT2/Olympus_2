using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Appearance › Follow my account (SET.17): a staff account chooses whether its appearance and text size follow it to
/// every computer through sync (<see cref="RoamingAppearance"/>) or stay on this computer. While on, each change here is stored for
/// the account too.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>Follow my account shows for a signed-in staff account (a client account's preferences stay per computer).</summary>
    public bool CanFollowAccount => GlobalConfig.currentUser is { UserId: not null } user && !ClientAccess.IsClient(user);

    /// <summary>The appearance and text size follow the account to every computer.</summary>
    [ObservableProperty] private bool _followMyAccount;

    private bool _readingFollow;

    public string FollowMyAccountHint => FollowMyAccount
        ? "Your mode, colours, style, density, colour coding and text size follow your account to every computer you sign in on."
        : "Kept on this computer only. Turn on to take these choices and your text size to every computer you sign in on.";

    /// <summary>Reads the choice when Appearance is first shown.</summary>
    private void LoadFollowMyAccount()
    {
        if (!CanFollowAccount) return;
        _readingFollow = true;
        try
        {
            Attempt(() => FollowMyAccount = RoamingAppearance.IsOn, "Could not read whether your appearance follows your account.");
        }
        finally
        {
            _readingFollow = false;
        }
    }

    partial void OnFollowMyAccountChanged(bool value)
    {
        OnPropertyChanged(nameof(FollowMyAccountHint));
        if (_readingFollow || !CanFollowAccount) return;
        if (!Try("Settings", () => RoamingAppearance.Turn(value),
                value ? "Your appearance now follows your account" : "Your appearance is now kept on this computer only",
                "Could not change where your appearance is kept.")) return;
        RecordChange(AppearanceSection, "Follow my account", value ? "Off" : "On", value ? "On" : "Off");
    }

    /// <summary>While Follow my account is on, stores the appearance and text size this computer shows now.</summary>
    private void PushRoamingAppearance()
    {
        if (!FollowMyAccount || !CanFollowAccount) return;
        Attempt(RoamingAppearance.Push, "Could not store your appearance for your account.");
    }
}
