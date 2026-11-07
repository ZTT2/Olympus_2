using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Client Report Viewer: the Equipment Manager's layout, read-only. Clients see only the sites
/// assigned to them on the Admin page, and only those sites' units, shielding designs and reports.
/// Administrators and physicists see every site (for checking what clients see).
/// </summary>
public sealed partial class ClientReportViewerViewModel : EquipmentManagerViewModel
{
    public override bool IsReadOnly => true;

    protected override IReadOnlySet<int>? VisibleSiteIds() => ClientAccess.VisibleSiteIds(GlobalConfig.currentUser);

    /// <summary>True for client accounts (whose sites are limited); false for physicists and administrators.</summary>
    public bool IsClient => GlobalConfig.currentUser is { CanUsePhysicistApplications: false };

    public bool HasSites => SiteList.Count > 0;
    public bool HasNoSites => SiteList.Count == 0;

    /// <summary>What this page shows, at the top of the sites list.</summary>
    public string ScopeText => (IsClient, SiteList.Count) switch
    {
        (true, 0) => "No sites have been assigned to your account yet. Please contact your medical physicist.",
        (true, 1) => "Showing the site assigned to your account.",
        (true, var n) => $"Showing the {n} sites assigned to your account.",
        _ => "You're seeing every site. Client accounts see only the sites assigned to them on the Admin page."
    };

    /// <summary>Reloads (the toolbar's refresh button) and updates the scope text.</summary>
    [RelayCommand]
    private void Reload()
    {
        LoadSource();
        OnPropertyChanged(nameof(HasSites));
        OnPropertyChanged(nameof(HasNoSites));
        OnPropertyChanged(nameof(ScopeText));
    }
}
