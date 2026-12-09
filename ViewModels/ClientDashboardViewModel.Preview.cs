using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>A choice of the staff's Preview as chip (CDB-10): a client account, or none (every site).</summary>
public sealed record ClientPreviewChoice(User? User, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Preview as (CDB-10): an administrator or physicist picks a client account and the page shows exactly that account's sites
/// (<see cref="ClientAccess.VisibleSiteIds"/> of that account), its Waiting on you list and its buttons, disabled ("Preview
/// only"). Nothing about access changes: the preview reads what the staff account may already read.
/// </summary>
public sealed partial class ClientDashboardViewModel
{
    public const string EverySite = "Every site (staff view)";

    public IReadOnlyList<ClientPreviewChoice> PreviewChoices { get; private set; } = Array.Empty<ClientPreviewChoice>();

    [ObservableProperty] private ClientPreviewChoice? _previewAs;

    /// <summary>True while a load puts the chip back on its account: that is no pick.</summary>
    private bool _settingPreview;

    partial void OnPreviewAsChanged(ClientPreviewChoice? oldValue, ClientPreviewChoice? newValue)
    {
        if (_settingPreview || newValue is null || oldValue?.User?.UserId == newValue.User?.UserId) return;
        _showing = true;
        try
        {
            SelectedSite = null;   // the new account's sites
        }
        finally
        {
            _showing = false;
        }

        Refresh();
    }

    /// <summary>Every client account, by name, after "Every site" (read off the UI thread).</summary>
    private static IReadOnlyList<ClientPreviewChoice> ReadPreviewChoices() =>
        UserManager.GetUsers().Where(ClientAccess.IsClient)
            .OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(u => new ClientPreviewChoice(u, u.DisplayName))
            .Prepend(new ClientPreviewChoice(null, EverySite))
            .ToList();

    private void SetPreviewChoices(IReadOnlyList<ClientPreviewChoice> choices)
    {
        if (!PreviewChoices.Select(c => c.User?.UserId).SequenceEqual(choices.Select(c => c.User?.UserId)))
        {
            PreviewChoices = choices;
            OnPropertyChanged(nameof(PreviewChoices));
        }
        _settingPreview = true;
        try
        {
            PreviewAs = PreviewChoices.FirstOrDefault(c => c.User?.UserId == PreviewAs?.User?.UserId) ?? PreviewChoices[0];
        }
        finally
        {
            _settingPreview = false;
        }
    }
}
