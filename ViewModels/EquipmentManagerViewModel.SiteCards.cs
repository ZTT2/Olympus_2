using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- the site picker's cards (SitePickerCards)

    private SitePickerCards? _sitePicker;

    /// <summary>The site picker's cards, states, chosen state, summary and card photos; this page builds the cards.</summary>
    private SitePickerCards Picker => _sitePicker ??= new SitePickerCards(BuildCard, OnSitePickerChanged);

    /// <summary>The site picker's cards: the sites shown after the filter text and the state, in name order.</summary>
    public BulkObservableCollection<SiteCard> SiteCards => Picker.Cards;

    /// <summary>The states that have sites this page may show (the picker's drop-down adds "All states").</summary>
    public IReadOnlyList<string> SiteStates => Picker.States;

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedSiteState
    {
        get => Picker.SelectedState;
        set
        {
            if (!Picker.SetState(value)) return;
            RebuildSiteGroups();
            OnPropertyChanged(nameof(NoSitesMatch));
        }
    }

    /// <summary>What the picker shows: "state · facility · N sites", the state and facility only when all cards share them.</summary>
    public string SiteSummaryText => Picker.SummaryText;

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
                OnPropertyChanged(nameof(SelectedSiteState));
                OnPropertyChanged(nameof(NoSitesMatch));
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
        if (!SelectSite(card.Id)) return;
        IsSitePickerOpen = false;
    }

    // A card's context menu: the open site's actions for the card's site. The site is selected first (the picker stays
    // open, except for Add Unit, which opens the site so the new unit is seen in its list).

    [RelayCommand]
    private void EditSiteCard(SiteCard? card)
    {
        if (card is not null && SelectSite(card.Id)) EditSelectedSite();
    }

    [RelayCommand]
    private void AddUnitToSiteCard(SiteCard? card)
    {
        if (card is null || !SelectSite(card.Id)) return;
        IsSitePickerOpen = false;
        AddNewUnit();
    }

    [RelayCommand]
    private void DeleteSiteCard(SiteCard? card)
    {
        if (card is not null && SelectSite(card.Id)) DeleteSelectedSite();
    }

    /// <summary>The site's street, city, state and ZIP on one line, as far as they are known.</summary>
    internal static string FullAddress(Sites s)
    {
        var stateZip = string.Join(" ", new[] { s.State, s.ZIP }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return string.Join(", ", new[] { s.AddressLine1, s.AddressLine2, s.City, stateZip }
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
    }

    /// <summary>The chip of a site whose state is missing or unknown: its units get no state limits.</summary>
    internal const string NoStateChip = "No state";

    /// <summary>A site's card: its units and, once the test intervals are read, how many are overdue.</summary>
    private SiteCard BuildCard(Sites s, IImage? photo)
    {
        var units = UnitList.Where(u => u.SiteID == s.SiteID).ToList();
        string? chip = null;
        var kind = ChipKind.None;
        if (_dueIntervals is { } intervals && units.Count > 0)
        {
            var overdue = units.Count(u => TestSchedule.Evaluate(u, intervals, DateTime.Today).IsOverdue);
            (chip, kind) = overdue > 0 ? ($"{overdue.ToString(CultureInfo.CurrentCulture)} overdue", ChipKind.Error) : ("All up to date", ChipKind.Pass);
        }
        // A site without a state gets no state limits: say so, after overdue tests.
        if (kind != ChipKind.Error && Models.Compliance.UnitJurisdiction.WithoutRegion([s]).Count > 0) (chip, kind) = (NoStateChip, ChipKind.Warning);

        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, FullAddress(s), s.State?.Trim(), s.FacilityName,
            s.Shortcode, photo, units.Count.Plural("unit"), chip, kind, _pendingSync.IsPending("Sites", s.SiteID));
    }

    // ------------------------------------------------------------- Not synced badges (site cards, unit rows)

    /// <summary>The sites' and units' changes not on the sync service yet; read with each load and after each sync run.</summary>
    private readonly PendingSyncWatcher _pendingSync;

    /// <summary>A sync run finished: the cards and the unit rows show their badges again.</summary>
    private void ShowPendingSync()
    {
        RebuildSiteGroups();
        ApplyUnitFilter();
    }

    // ------------------------------------------------------------- due state (cards' chips, units' Status column)

    /// <summary>The modalities' standard test intervals; null until read (the chips and the Status column wait for them).</summary>
    private IReadOnlyDictionary<string, int>? _dueIntervals;

    /// <summary>Reads the test intervals, then shows the cards' overdue chips and the units' status.</summary>
    private void LoadDueIntervals()
    {
        _ = Loading.Run("the test intervals", () => TestSchedule.GetIntervals(), intervals =>
        {
            _dueIntervals = intervals;
            RebuildSiteGroups();
            ApplyUnitFilter();
            UpdateSelectedUnitStatus(SelectedUnitItem);
            ShowRegister();
        });
    }

    /// <summary>The unit's status chip in the units list: up to date, N days overdue, due in N days.</summary>
    private Avalonia.Controls.Control UnitStatusCell(Units unit)
    {
        var pending = _pendingSync.IsPending("Units", unit.id);
        if (_dueIntervals is not { } intervals) return NotSyncedBadge.Cell(new Avalonia.Controls.TextBlock(), pending);
        var due = TestSchedule.Evaluate(unit, intervals, DateTime.Today);
        return NotSyncedBadge.Cell(StatusBadgeCell.Create(due.StateText, UnitStatusClass(due)), pending);
    }

    private string? UnitStatusText(Units unit) =>
        _dueIntervals is { } intervals ? TestSchedule.Evaluate(unit, intervals, DateTime.Today).StateText : null;

    /// <summary>The unit's due state; null until the test intervals are read.</summary>
    protected DueItem? DueOf(Units unit) =>
        _dueIntervals is { } intervals ? TestSchedule.Evaluate(unit, intervals, DateTime.Today) : null;

    private static string UnitStatusClass(DueItem due) => due.State switch
    {
        DueState.Overdue or DueState.NeverTested => StatusBadgeCell.Fail,
        DueState.DueSoon => StatusBadgeCell.Warning,
        DueState.UpToDate => StatusBadgeCell.Pass,
        _ => StatusBadgeCell.Neutral
    };

    /// <summary>The selected unit's status (the workspace header's chip); null when it cannot be worked out yet.</summary>
    [ObservableProperty] private string? _selectedUnitStatusText;

    [ObservableProperty] private string _selectedUnitStatusClass = StatusBadgeCell.Neutral;

    public bool IsSelectedUnitPass => SelectedUnitStatusClass == StatusBadgeCell.Pass && SelectedUnitStatusText is not null;
    public bool IsSelectedUnitWarning => SelectedUnitStatusClass == StatusBadgeCell.Warning && SelectedUnitStatusText is not null;
    public bool IsSelectedUnitFail => SelectedUnitStatusClass == StatusBadgeCell.Fail && SelectedUnitStatusText is not null;
    public bool IsSelectedUnitNeutral => SelectedUnitStatusClass == StatusBadgeCell.Neutral && SelectedUnitStatusText is not null;

    partial void OnSelectedUnitStatusTextChanged(string? value) => RaiseSelectedUnitStatus();
    partial void OnSelectedUnitStatusClassChanged(string value) => RaiseSelectedUnitStatus();

    private void RaiseSelectedUnitStatus()
    {
        OnPropertyChanged(nameof(IsSelectedUnitPass));
        OnPropertyChanged(nameof(IsSelectedUnitWarning));
        OnPropertyChanged(nameof(IsSelectedUnitFail));
        OnPropertyChanged(nameof(IsSelectedUnitNeutral));
    }

    private void UpdateSelectedUnitStatus(Units? unit)
    {
        if (unit is null || _dueIntervals is not { } intervals)
        {
            SelectedUnitStatusText = null;
            return;
        }

        var due = TestSchedule.Evaluate(unit, intervals, DateTime.Today);
        SelectedUnitStatusClass = UnitStatusClass(due);
        SelectedUnitStatusText = due.StateText;
    }

    /// <summary>The workspace header's second line: the unit's modality and site.</summary>
    public string? SelectedUnitContext => SelectedUnit is { } u
        ? string.Join(" · ", new[] { u.Modality, SelectedSite?.Name }.Where(p => !string.IsNullOrWhiteSpace(p)))
        : null;

    partial void OnSelectedUnitChanged(SelectedUnitDetails? value) => OnPropertyChanged(nameof(SelectedUnitContext));

    // ------------------------------------------------------------- the site band's address and contact

    /// <summary>The open site's address on one line (the band's Address).</summary>
    [ObservableProperty] private string? _bandAddress;

    /// <summary>The band's Contact: the primary contact's name (and how many others); "—" when none is recorded.</summary>
    [ObservableProperty] private string? _bandContact;

    /// <summary>The band's Contact tooltip: role and email of the primary contact.</summary>
    [ObservableProperty] private string? _bandContactTip;

    /// <summary>The band's Phone: the primary contact's phone.</summary>
    [ObservableProperty] private string? _bandPhone;

    private void UpdateBandContact()
    {
        var c = PrimaryContact;
        BandContact = c is null ? null : c.Name + (OtherContactsText is { } more ? $" ({more})" : string.Empty);
        BandContactTip = c is null
            ? null
            : string.Join(" · ", new[] { c.Name, c.Role, c.Email }.Where(p => !string.IsNullOrWhiteSpace(p)));
        BandPhone = c?.Phone;
    }
}
