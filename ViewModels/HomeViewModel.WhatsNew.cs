using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Help;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using ShadUI;

namespace Olympus_2.ViewModels;

// What's New (Q24): shown once per account after an update, and from the account menu at any time. Never for a client.
public partial class HomeViewModel
{
    /// <summary>Test seam: this build's version.</summary>
    internal Version BuildVersion { get; set; } = Version.Parse(AppSyncSetup.AppVersion);

    /// <summary>Test seam: the card opened last.</summary>
    internal WhatsNewViewModel? WhatsNewCard { get; private set; }

    /// <summary>The account menu's entry; a client has none.</summary>
    public bool CanOpenWhatsNew => GlobalConfig.currentUser is { } user && WhatsNew.IsFor(user);

    /// <summary>The account menu's What's New: every version with a change the account can open.</summary>
    [RelayCommand]
    private void OpenWhatsNew() => ShowWhatsNew(WhatsNew.For(GlobalConfig.currentUser, null, BuildVersion), afterUpdate: false);

    /// <summary>
    /// At sign-in: when this account last used an older version on this computer, the card shows what changed since. The version
    /// counts as seen as soon as the card opens, so it never comes twice. An account that is new here gets the tour, not this.
    /// </summary>
    private void OfferWhatsNew(int userId)
    {
        if (GlobalConfig.currentUser is not { } user || !WhatsNew.IsFor(user)) return;
        var state = ShellOptionsStore.Load(userId);
        var seen = Version.TryParse(state.SeenVersion, out var version) ? version : null;
        if (seen is not null && seen >= BuildVersion) return;
        var isNew = seen is null && state.LastPage is null;   // before 2.95 no version was kept: an account that worked here has a last page
        state.SeenVersion = BuildVersion.ToString(3);
        ShellOptionsStore.Save(userId, state);
        if (!isNew) ShowWhatsNew(WhatsNew.For(user, seen, BuildVersion), afterUpdate: true);
    }

    private void ShowWhatsNew(List<WhatsNewVersion> versions, bool afterUpdate)
    {
        if (versions.Count == 0) return;
        UnitTabDialogs.Ensure<Views.WhatsNewView, WhatsNewViewModel>(Dialog);
        WhatsNewCard = new WhatsNewViewModel(Dialog, versions, BuildVersion, afterUpdate, GoToPage);
        Dialog.CreateDialog(WhatsNewCard).Dismissible().Show();
    }
}
