using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A site's QC as its site card shows it: its units, how many have a checklist, and its checks due, missed and out of limit today.</summary>
internal sealed record QcSiteTally(int Units, int WithChecklist, int Due, int Missed, int OutOfLimit);

// The QC page's site picker (the shared SitePicker's cards, as the Equipment Manager and Shielding show them) and the band
// of the open site. With more than one site the page opens on the cards; with one it opens that site straight away.
public partial class QualityControlViewModel
{
    /// <summary>The site cards take the page; false once a site is open (the band, the overview and the floor plan).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSiteOpen))]
    private bool _isSitePickerOpen = true;

    /// <summary>A site is open: the band, the overview, the floor plan and the details bar are shown instead of the cards.</summary>
    public bool IsSiteOpen => !IsSitePickerOpen;

    private SitePickerCards? _sitePicker;
    private SitePickerCards Picker => _sitePicker ??= new SitePickerCards(BuildSiteCard, OnSitePickerChanged);

    /// <summary>Each site's photo as its card was last built, by site id: the band shows it even when a filter hides the card.</summary>
    private readonly Dictionary<int, IImage?> _sitePhotos = new();

    /// <summary>Each site's QC for its card, by site id (read with the sites).</summary>
    private Dictionary<int, QcSiteTally> _siteTallies = new();

    public BulkObservableCollection<SiteCard> SiteCards => Picker.Cards;
    public IReadOnlyList<string> SiteStates => Picker.States;
    public string SiteSummaryText => Picker.SummaryText;

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedSiteState
    {
        get => Picker.SelectedState;
        set
        {
            if (Picker.SetState(value)) RebuildSiteCards();
        }
    }

    private string _siteFilterText = string.Empty;

    /// <summary>The picker's filter text (name, shortcode, facility or state).</summary>
    public string SiteFilterText
    {
        get => _siteFilterText;
        set
        {
            _siteFilterText = value ?? string.Empty;
            RebuildSiteCards();
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void ClearSiteFilter()
    {
        SelectedSiteState = null;
        SiteFilterText = string.Empty;
    }

    private void OnSitePickerChanged(string property)
    {
        switch (property)
        {
            case nameof(SitePickerCards.States):
                OnPropertyChanged(nameof(SiteStates));
                break;
            case nameof(SitePickerCards.SummaryText):
                OnPropertyChanged(nameof(SiteSummaryText));
                break;
            case nameof(SitePickerCards.SelectedState):
                OnPropertyChanged(nameof(SelectedSiteState));
                break;
        }
    }

    private void RebuildSiteCards()
    {
        Picker.Rebuild(Sites, s => string.IsNullOrWhiteSpace(_siteFilterText) || s.Name.ContainsText(_siteFilterText)
                                   || s.Shortcode.ContainsText(_siteFilterText) || s.FacilityName.ContainsText(_siteFilterText)
                                   || s.State.ContainsText(_siteFilterText));
        OnPropertyChanged(nameof(BandPhoto));
    }

    /// <summary>A site's card: its units and how many have a checklist, and a chip for what needs doing today.</summary>
    private SiteCard BuildSiteCard(Sites s, IImage? photo)
    {
        _sitePhotos[s.SiteID ?? 0] = photo;
        var tally = _siteTallies.GetValueOrDefault(s.SiteID ?? 0) ?? new QcSiteTally(0, 0, 0, 0, 0);
        var count = tally.Units == 0 ? "No units" : $"{tally.Units.Plural("unit")} · {tally.WithChecklist} with a checklist";
        var (chip, kind) = tally switch
        {
            { OutOfLimit: > 0 } => ($"{tally.OutOfLimit} out of limit", ChipKind.Error),
            { Missed: > 0 } => ($"{tally.Missed} missed", ChipKind.Warning),
            { Due: > 0 } => ($"{tally.Due} due", ChipKind.Warning),
            { WithChecklist: > 0 } => ("Up to date", ChipKind.Pass),
            _ => ((string?)null, ChipKind.None)
        };
        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, EquipmentManagerViewModel.FullAddress(s), s.State?.Trim(),
            s.FacilityName, s.Shortcode, photo, count, chip, kind);
    }

    /// <summary>Reads the sites (their QC comes with the list, <see cref="LoadLens"/>), shows the list, and opens the only site straight away.</summary>
    [RelayCommand]
    private void LoadSites()
    {
        if (_hostedSiteId is { } hosted)
        {
            LoadHostedSite(hosted);
            return;
        }

        LoadLens();
        _ = Loading.RunHeavy("the sites",
            () => EquipmentManager.GetSites().Where(s => VisibleSiteIds() is not { } visible || s.SiteID is { } id && visible.Contains(id))
                    .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            loaded =>
            {
                var keep = SelectedSite?.SiteID;   // read here, not captured: Retry runs this again later
                Sites.ReplaceAll(loaded);
                RebuildSiteCards();
                SelectedSite = Sites.FirstOrDefault(s => s.SiteID == keep) ?? Sites.FirstOrDefault();
                if (keep is null) IsSitePickerOpen = Sites.Count != 1;   // no sites: the cards' empty state says what to do
            });
    }

    /// <summary>The Site Workspace's QC tab: reads its one site and opens it (no list, no cards).</summary>
    private void LoadHostedSite(int siteId) =>
        _ = Loading.Run("the site", () => EquipmentManager.GetSites().Where(s => s.SiteID == siteId).ToList(), sites =>
        {
            Sites.ReplaceAll(sites);
            IsSitePickerOpen = false;
            if (SelectedSite?.SiteID == siteId) LoadUnits();
            else SelectedSite = sites.FirstOrDefault();
        });

    /// <summary>Opens the site of a card (the card's click, Enter or Space).</summary>
    [RelayCommand]
    private void OpenSite(SiteCard? card)
    {
        if (card is null || Sites.FirstOrDefault(s => s.SiteID == card.Id) is not { } site) return;
        SelectedSite = site;
        IsSitePickerOpen = false;
    }

    /// <summary>*All Sites*: back to the cards, read again so their chips are current. The open site stays selected.</summary>
    [RelayCommand]
    private void ShowSitePicker()
    {
        IsSitePickerOpen = true;
        LoadSites();
    }

    /// <summary>The band's site switcher: the open site; choosing another opens it.</summary>
    public Sites? SwitcherSite
    {
        get => SelectedSite;
        set
        {
            if (value is null || value.SiteID == SelectedSite?.SiteID) return;
            SelectedSite = value;
            IsSitePickerOpen = false;
        }
    }

    /// <summary>The open site's photo, from its card (null: the placeholder).</summary>
    public IImage? BandPhoto => SelectedSite?.SiteID is { } id ? _sitePhotos.GetValueOrDefault(id) : null;

    public string? BandAddress => SelectedSite is { } s ? EquipmentManagerViewModel.FullAddress(s) : null;
    public string? BandFacility => SelectedSite?.FacilityName;
    public string? BandShortcode => SelectedSite?.Shortcode;
}
