using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One site of a <see cref="SiteTickList"/>.</summary>
public sealed partial class SiteTick(Sites site, string? now, Action changed) : ObservableObject
{
    public int SiteId { get; } = site.SiteID!.Value;
    public string Name { get; } = site.Name ?? "Site";

    /// <summary>The site is in no group.</summary>
    public bool IsLoose { get; } = now is null;

    /// <summary>"Archived · Albany, NY · Now in Lakeside Health › North".</summary>
    public string Detail { get; } = string.Join(" · ", new[]
    {
        site.IsArchived ? "Archived" : null, string.Join(", ", new[] { site.City, site.State }.Where(p => !string.IsNullOrWhiteSpace(p))) is { Length: > 0 } place ? place : null,
        now is null ? "In no group" : "Now in " + now
    }.OfType<string>());

    private readonly string _search = string.Join("\n", site.Name, site.Shortcode, site.FacilityName, site.City, site.State, now);

    [ObservableProperty] private bool _isTicked;

    partial void OnIsTickedChanged(bool value) => changed();

    /// <summary>Every word is in the site's name, short code, facility, city, state or group.</summary>
    internal bool Matches(string[] words) => words.All(w => _search.ContainsText(w));
}

/// <summary>
/// A searchable tick list of sites that shows the group each site is in now (the view is <c>Views/Shared/SiteTickListView</c>): type a
/// few letters, tick the sites or all that are shown, type the next. A tick stays when the search hides its site.
/// </summary>
public sealed partial class SiteTickList : ObservableObject
{
    /// <param name="ticked">The sites ticked at the start; they come first.</param>
    /// <param name="onlyLoose">Start with the sites that are in no group, when there are any.</param>
    public SiteTickList(HealthSystemTree tree, IReadOnlyCollection<int> ticked, bool onlyLoose = false)
    {
        // Archived sites are in the list too: a site of the group that is not shown would silently leave it on Save.
        All = EquipmentManager.GetAllSites().Where(s => s.SiteID is not null)
            .OrderBy(s => ticked.Contains(s.SiteID!.Value) ? 0 : 1).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new SiteTick(s, tree.GroupOf(s.SiteID)?.Path, CountAgain)).ToList();
        _quiet = true;
        foreach (var site in All) site.IsTicked = ticked.Contains(site.SiteId);
        _quiet = false;
        HasGroups = All.Any(s => !s.IsLoose) && All.Any(s => s.IsLoose);
        _onlyLoose = onlyLoose && HasGroups;
        Show();
    }

    private bool _quiet;

    public IReadOnlyList<SiteTick> All { get; }

    /// <summary>The sites the search and "Only sites in no group" show.</summary>
    public BulkObservableCollection<SiteTick> Shown { get; } = new();

    /// <summary>Some sites are in a group and some are not: the "Only sites in no group" tick helps.</summary>
    public bool HasGroups { get; }

    [ObservableProperty] private string? _search;
    [ObservableProperty] private bool _onlyLoose;

    partial void OnSearchChanged(string? value) => Show();
    partial void OnOnlyLooseChanged(bool value) => Show();

    public IReadOnlyCollection<int> Ticked => All.Where(s => s.IsTicked).Select(s => s.SiteId).ToHashSet();

    public int Count => All.Count(s => s.IsTicked);
    public string CountText => Count.Plural("site") + " ticked";
    public bool HasNoMatch => Shown.Count == 0;
    public string TickShownText => Shown.Count > 0 && Shown.All(s => s.IsTicked) ? $"Untick all {Shown.Count} shown" : $"Tick all {Shown.Count} shown";

    /// <summary>Ticks every site in the list as it is searched now; when all are ticked already, it unticks them.</summary>
    [RelayCommand]
    private void TickShown()
    {
        var tick = Shown.Any(s => !s.IsTicked);
        _quiet = true;
        foreach (var site in Shown) site.IsTicked = tick;
        _quiet = false;
        CountAgain();
    }

    private void Show()
    {
        var words = (Search ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Shown.ReplaceAll(All.Where(s => (!OnlyLoose || s.IsLoose || s.IsTicked) && s.Matches(words)).ToList());
        OnPropertyChanged(nameof(HasNoMatch));
        OnPropertyChanged(nameof(TickShownText));
    }

    private void CountAgain()
    {
        if (_quiet) return;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(TickShownText));
    }
}
