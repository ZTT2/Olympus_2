using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Shielding page's site picker and site band: the sites list and its filter, opening a site, going back to the
/// picker, the site switcher and the open site's key facts.
/// </summary>
public partial class ShieldingViewModel
{
    /// <summary>
    /// The site picker (the sites list taking the page) is shown; false once a site is opened, when the page shows the
    /// site band, the units, the designs and the design summary. Going back to the picker keeps the selection.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSiteOpen))]
    private bool _isSitePickerOpen = true;

    /// <summary>A site is open: the site band, units, designs and design summary are shown instead of the picker.</summary>
    public bool IsSiteOpen => !IsSitePickerOpen;

    // The open site's key facts, for the site band.
    [ObservableProperty] private string? _parentFacility;
    [ObservableProperty] private string? _shortcode;
    [ObservableProperty] private string? _testStatus;
    [ObservableProperty] private string? _siteOwner;

    /// <summary>The site filter matches no site: show the empty state over the sites list.</summary>
    [ObservableProperty] private bool _noSitesMatch;

    /// <summary>There are no sites at all (and no filter is hiding any): show the "no sites yet" empty state.</summary>
    public bool HasNoSites => SiteList.Count == 0 && !NoSitesMatch;

    partial void OnNoSitesMatchChanged(bool value) => OnPropertyChanged(nameof(HasNoSites));

    /// <summary>Clears the site filter text.</summary>
    [RelayCommand]
    private void ClearSiteFilter() => SiteFilterString = string.Empty;

    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            IsFiltering = !string.IsNullOrWhiteSpace(value);

            RebuildSites();
            NoSitesMatch = IsFiltering && !SiteList.Any(x => SiteMatchesFilter(x, value!));
            OnPropertyChanged();
        }
    }

    private static bool SiteMatchesFilter(Sites x, string filter) =>
        Matches(x.Name, filter) || Matches(x.Shortcode, filter) || Matches(x.FacilityName, filter) || Matches(x.State, filter);

    /// <summary>Rebuilds the sites grid from <see cref="SiteList"/> and the site filter, keeping the selected site when it is still listed.</summary>
    private void RebuildSites()
    {
        if (Source is null) return;
        var keep = SelectedSite?.SiteID;
        var filter = _siteFilterString;
        var sites = string.IsNullOrWhiteSpace(filter) ? SiteList.ToList() : SiteList.Where(x => SiteMatchesFilter(x, filter)).ToList();
        _rebuildingSites = true;
        try
        {
            SiteGroups.ReplaceAll(GroupedRows.Build(sites, s => s.Name, s => s.State, s => s.FacilityName));
            Source.ExpandAll();
            if (keep is not null) GroupedRows.Select(Source, SiteGroups, s => s.SiteID == keep);
        }
        finally
        {
            _rebuildingSites = false;
        }

        if (keep is not null && SelectedSite?.SiteID != keep) UpdateSelectedSite();
        // The open site is no longer listed (filtered out or deleted): nothing to show in the site band.
        if (SelectedSite is null) IsSitePickerOpen = true;
    }

    /// <summary>True while the sites grid's rows are replaced, so the selection briefly clearing does not close the open site.</summary>
    private bool _rebuildingSites;

    /// <summary>Opens the selected site (leaves the picker for the site band, units, designs and design summary).</summary>
    [RelayCommand]
    private void OpenSelectedSite()
    {
        if (SelectedSite is null) return;
        IsSitePickerOpen = false;
    }

    /// <summary>Goes back to the site picker; the selected site, unit and design stay selected.</summary>
    [RelayCommand]
    private void ShowSitePicker() => IsSitePickerOpen = true;

    /// <summary>
    /// The site switcher of the site band: the selected site; choosing another site opens it (the site filter is
    /// cleared so it can be shown).
    /// </summary>
    public Sites? SwitcherSite
    {
        get => SelectedSite;
        set
        {
            if (value is null || value.SiteID == SelectedSite?.SiteID) return;
            if (!string.IsNullOrEmpty(_siteFilterString)) SiteFilterString = string.Empty;
            if (GroupedRows.Select(Source, SiteGroups, s => s.SiteID == value.SiteID)) IsSitePickerOpen = false;
        }
    }
}
