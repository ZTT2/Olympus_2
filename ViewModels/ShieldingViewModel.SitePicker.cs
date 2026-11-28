using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Shielding page's site picker and site band: the sites list and its filter, opening a site, going back to the
/// picker, the site switcher and the open site's key facts.
/// </summary>
public partial class ShieldingViewModel : IPageLeaveGuard
{
    /// <summary>
    /// The shell asks before showing another page: with unsaved changes in the open design editor the editor asks
    /// (Save, Discard or Cancel) and runs <paramref name="leave"/> itself once it has closed.
    /// </summary>
    public bool TryLeave(Action leave)
    {
        if (DesignEditor is not { HasUnsavedChanges: true } editor) return true;
        editor.RequestClose(leave);
        return false;
    }

    /// <summary>
    /// The site picker (the sites list taking the page) is shown; false once a site is opened, when the page shows the
    /// site band, the units, the designs and the design summary. Going back to the picker keeps the selection.
    /// </summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsSiteOpen))]
    private bool _isSitePickerOpen = true;

    /// <summary>A site is open: the site band, units, designs and design summary are shown instead of the picker.</summary>
    public bool IsSiteOpen => !IsSitePickerOpen;

    // The open site's key facts. The band shows the facility (and address, contact, phone); shortcode, test status and
    // primary physicist are in the site switcher's tooltip (the Equipment Manager's band shows them too).
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteFactsTip))]
    private string? _parentFacility;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteFactsTip))]
    private string? _shortcode;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteFactsTip))]
    private string? _testStatus;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(SiteFactsTip))]
    private string? _siteOwner;

    /// <summary>The site switcher's tooltip: what it does, then the open site's other key facts.</summary>
    public string SiteFactsTip =>
        $"Change site\nShortcode: {Shortcode ?? "—"}\nSite test status: {TestStatus ?? "—"}\nPrimary physicist: {SiteOwner ?? "—"}";

    /// <summary>The open site's point of contact (the primary contact, else the first), as the Equipment Manager's band shows it.</summary>
    [ObservableProperty] private string? _contactText;

    /// <summary>The point of contact's phone number.</summary>
    [ObservableProperty] private string? _contactPhone;

    /// <summary>The site the contact was last loaded for.</summary>
    private int? _contactSiteId;

    /// <summary>Loads the site's point of contact with the Equipment Manager's call (<see cref="SiteContacts.ForSite"/>).</summary>
    private void LoadContact(Sites? site)
    {
        var siteId = site?.SiteID;
        if (_contactSiteId != siteId)
        {
            _contactSiteId = siteId;   // another site's contact must never stay on screen
            ShowContact(null);
        }

        if (siteId is not { } id)
        {
            Loading.Forget("the site's contacts");
            return;
        }

        _ = Loading.Run("the site's contacts", () => SiteContacts.ForSite(id),
            contacts => ShowContact(contacts.FirstOrDefault(c => c.IsPrimary) ?? contacts.FirstOrDefault()));
    }

    private void ShowContact(SiteContact? contact)
    {
        ContactText = contact is null ? null
            : string.IsNullOrWhiteSpace(contact.Role) ? contact.Name : $"{contact.Name}, {contact.Role}";
        ContactPhone = contact is null || string.IsNullOrWhiteSpace(contact.Phone) ? null : contact.Phone;
    }

    /// <summary>The site filter matches no site: show the empty state over the sites list.</summary>
    [ObservableProperty] private bool _noSitesMatch;

    /// <summary>There are no sites at all (and no filter is hiding any): show the "no sites yet" empty state.</summary>
    public bool HasNoSites => SiteList.Count == 0 && !NoSitesMatch;

    partial void OnNoSitesMatchChanged(bool value) => OnPropertyChanged(nameof(HasNoSites));

    /// <summary>Clears the site filter: the text and the state.</summary>
    [RelayCommand]
    private void ClearSiteFilter()
    {
        SelectedSiteState = null;
        SiteFilterString = string.Empty;
    }

    // ------------------------------------------------------------- the site picker's cards (Shared/SitePicker)

    private SitePickerCards? _sitePicker;

    /// <summary>The site picker's cards, states, chosen state, summary and card photos; this page builds the cards.</summary>
    private SitePickerCards Picker => _sitePicker ??= new SitePickerCards(BuildCard, OnSitePickerChanged);

    /// <summary>The site picker's cards: the sites shown after the filter text and the state, in name order.</summary>
    public BulkObservableCollection<SiteCard> SiteCards => Picker.Cards;

    /// <summary>The states that have sites (the picker's drop-down adds "All states").</summary>
    public IReadOnlyList<string> SiteStates => Picker.States;

    /// <summary>What the picker shows: "state · facility · N sites", the state and facility only when all cards share them.</summary>
    public string SiteSummaryText => Picker.SummaryText;

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedSiteState
    {
        get => Picker.SelectedState;
        set
        {
            if (!Picker.SetState(value)) return;
            SiteFilterString = _siteFilterString;   // re-runs the filter with the new state
        }
    }

    /// <summary>Raises this page's name for a site picker property that changed (a state dropped on reload included).</summary>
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
                IsFiltering = HasSiteFilter;
                NoSitesMatch = IsFiltering && !SiteList.Any(SiteIsShown);
                OnPropertyChanged(nameof(SelectedSiteState));
                break;
        }
    }

    private bool HasSiteFilter => !string.IsNullOrWhiteSpace(_siteFilterString) || Picker.SelectedState is not null;

    /// <summary>True when the site passes the filter text.</summary>
    private bool SiteMatchesText(Sites s) =>
        string.IsNullOrWhiteSpace(_siteFilterString) || SiteMatchesFilter(s, _siteFilterString);

    /// <summary>True when the site passes the filter text and the state.</summary>
    private bool SiteIsShown(Sites s) => SiteMatchesText(s) && Picker.IsInState(s);

    /// <summary>Opens the site of a card (the card's click, Enter or Space).</summary>
    [RelayCommand]
    private void OpenSite(SiteCard? card)
    {
        if (card is null) return;
        if (GroupedRows.Select(Source, SiteGroups, s => s.SiteID == card.Id)) IsSitePickerOpen = false;
    }

    /// <summary>A site's card: its shielded units and shielding designs (no chip: a design has no due date).</summary>
    private SiteCard BuildCard(Sites s, IImage? photo)
    {
        var units = UnitList.Where(u => u.SiteID == s.SiteID).ToList();
        var shielded = units.Count(u => ShieldingOptions.IsShielded(u.Modality));
        var designs = units.Sum(u => u.id is { } id && _designCounts.TryGetValue(id, out var c) ? c : 0);
        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, EquipmentManagerViewModel.FullAddress(s), s.State?.Trim(),
            s.FacilityName, s.Shortcode, photo,
            $"{shielded.Plural("shielded unit", "shielded units")} · {designs.Plural("design", "designs")}", null, ChipKind.None);
    }

    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            IsFiltering = HasSiteFilter;

            RebuildSites();
            NoSitesMatch = IsFiltering && !SiteList.Any(SiteIsShown);
            OnPropertyChanged();
        }
    }

    private static bool SiteMatchesFilter(Sites x, string filter) =>
        x.Name.ContainsText(filter) || x.Shortcode.ContainsText(filter) || x.FacilityName.ContainsText(filter) || x.State.ContainsText(filter);

    /// <summary>Rebuilds the sites grid from <see cref="SiteList"/> and the site filter, keeping the selected site when it is still listed.</summary>
    private void RebuildSites()
    {
        if (Source is null) return;
        var keep = SelectedSite?.SiteID;
        var sites = Picker.Rebuild(SiteList, SiteMatchesText);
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
            if (HasSiteFilter) ClearSiteFilter();
            if (GroupedRows.Select(Source, SiteGroups, s => s.SiteID == value.SiteID)) IsSitePickerOpen = false;
        }
    }
}
