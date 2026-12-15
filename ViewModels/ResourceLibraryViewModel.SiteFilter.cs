using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// One choice of the Library's Site drop-down: every reference model, those in use at any site the account sees, or those
/// in use at one site ("At Cedar Ridge Regional (4)").
/// </summary>
public sealed record LibrarySiteOption(int? SiteId, bool AnySite, string Label)
{
    public bool IsAll => SiteId is null && !AnySite;
    public override string ToString() => Label;
}

/// <summary>
/// The Library's Site filter: a reference model is in use at a site when a unit there that is not retired is linked to it,
/// or has its make and model without a link (as its Linked units list counts them, <see cref="ReferenceUsage"/>). Unlike
/// Manufacturer and Product Line it holds for every tab: a site's equipment spans the modalities.
/// </summary>
public sealed partial class ResourceLibraryViewModel
{
    public static readonly LibrarySiteOption AllSites = new(null, false, "All sites");

    [ObservableProperty] private IReadOnlyList<LibrarySiteOption> _siteOptions = new[] { AllSites };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasModelFilter), nameof(HasSiteFilter))]
    private LibrarySiteOption? _selectedSite = AllSites;

    /// <summary>"In use at my sites", one site or a site group is chosen.</summary>
    public bool HasSiteFilter => SelectedSite is { IsAll: false } || GroupChoice.IsActive;

    /// <summary>The site group beside the Site drop-down: only the models in use at its sites, and only its sites in that drop-down.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    private void OnGroupChanged()
    {
        if (_buildingFilters) return;
        OnPropertyChanged(nameof(HasSiteFilter));
        OnPropertyChanged(nameof(HasModelFilter));
        RebuildFilterOptions();
        RefreshAfterFilter();
    }

    // The sites each model is in use at, worked out once per load of the page's units (Usage is replaced on a reload).
    private ReferenceUsage? _sitesUsage;
    private readonly Dictionary<ReferenceModel, HashSet<int>> _sitesOf = new(ReferenceEqualityComparer.Instance);

    partial void OnSelectedSiteChanged(LibrarySiteOption? value)
    {
        if (_buildingFilters) return;
        RebuildFilterOptions();
        RefreshAfterFilter();
    }

    /// <summary>The sites with a unit that is not retired and uses the model.</summary>
    private HashSet<int> SitesOf(ReferenceModel model)
    {
        if (!ReferenceEquals(_sitesUsage, _page.Usage))
        {
            _sitesOf.Clear();
            _sitesUsage = _page.Usage;
        }
        if (!_sitesOf.TryGetValue(model, out var sites))
            _sitesOf[model] = sites = _page.Usage.UnitsOf(model).Where(u => !u.IsRetired).Select(u => u.SiteId).ToHashSet();
        return sites;
    }

    /// <summary>True when the model passes the Site filter and is in use in the chosen site group.</summary>
    private bool PassesSiteFilter(ReferenceModel model) => (!GroupChoice.IsActive || SitesOf(model).Any(s => GroupChoice.Keep(s))) && SelectedSite switch
    {
        { SiteId: { } site } => SitesOf(model).Contains(site),
        { AnySite: true } => SitesOf(model).Count > 0,
        _ => true
    };

    /// <summary>
    /// The Site drop-down's choices with the shown tab's counts: All, In use at my sites, then every site that has a unit
    /// using a reference model of any tab (so the list stays the same from tab to tab). A site that is gone goes back to All.
    /// </summary>
    private void RebuildSiteOptions()
    {
        var models = Tab is { IsGeneral: false } tab ? tab.Models.ToList() : new List<ReferenceModel>();
        var allModels = Categories.SelectMany(c => c.Tab.Models).ToList();
        var siteNames = allModels.SelectMany(m => _page.Usage.UnitsOf(m)).Where(u => !u.IsRetired)
            .GroupBy(u => u.SiteId).ToDictionary(g => g.Key, g => g.First().SiteName);

        var options = new List<LibrarySiteOption>
        {
            AllSites,
            new(null, true, $"In use at my sites ({models.Count(m => SitesOf(m).Any(s => GroupChoice.Keep(s)))})")
        };
        options.AddRange(siteNames.Where(s => GroupChoice.Keep(s.Key)).OrderBy(s => s.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new LibrarySiteOption(s.Key, false, $"At {s.Value} ({models.Count(m => SitesOf(m).Contains(s.Key))})")));

        var chosen = SelectedSite switch
        {
            { SiteId: { } site } => options.FirstOrDefault(o => o.SiteId == site) ?? AllSites,
            { AnySite: true } => options[1],
            _ => AllSites
        };

        _buildingFilters = true;
        try
        {
            SiteOptions = options;
            SelectedSite = chosen;
        }
        finally
        {
            _buildingFilters = false;
        }
    }
}
