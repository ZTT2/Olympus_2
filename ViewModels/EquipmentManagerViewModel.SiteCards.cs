using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class EquipmentManagerViewModel
{
    // ------------------------------------------------------------- the site picker's cards

    /// <summary>The site picker's cards: the sites shown after the filter text and the state, in name order.</summary>
    public BulkObservableCollection<SiteCard> SiteCards { get; } = new();

    /// <summary>The states that have sites this page may show (the picker's drop-down adds "All states").</summary>
    [ObservableProperty] private IReadOnlyList<string> _siteStates = Array.Empty<string>();

    private string? _selectedSiteState;

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedSiteState
    {
        get => _selectedSiteState;
        set
        {
            var state = string.IsNullOrWhiteSpace(value) ? null : value;
            if (state == _selectedSiteState) return;
            _selectedSiteState = state;
            IsFiltering = HasSiteFilter;
            RebuildSiteGroups();
            OnPropertyChanged(nameof(NoSitesMatch));
            OnPropertyChanged();
        }
    }

    /// <summary>What the picker shows: "state · facility · N sites", the state and facility only when all cards share them.</summary>
    [ObservableProperty] private string _siteSummaryText = string.Empty;

    private bool HasSiteFilter => !string.IsNullOrWhiteSpace(_siteFilterString) || _selectedSiteState is not null;

    /// <summary>True when the site passes the filter text and the state.</summary>
    private bool SiteIsShown(Sites s) =>
        (string.IsNullOrWhiteSpace(_siteFilterString) || SiteMatchesFilter(s, _siteFilterString)) &&
        (_selectedSiteState is null || string.Equals(s.State?.Trim(), _selectedSiteState, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>Opens the site of a card (the card's click, Enter or Space).</summary>
    [RelayCommand]
    private void OpenSite(SiteCard? card)
    {
        if (card is null) return;
        if (!SelectSite(card.Id)) return;
        IsSitePickerOpen = false;
    }

    /// <summary>The site's street, city, state and ZIP on one line, as far as they are known.</summary>
    internal static string FullAddress(Sites s)
    {
        var stateZip = string.Join(" ", new[] { s.State, s.ZIP }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        return string.Join(", ", new[] { s.AddressLine1, s.AddressLine2, s.City, stateZip }
            .Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
    }

    private static string Plural(int n, string word) =>
        n == 1 ? $"1 {word}" : $"{n.ToString(CultureInfo.CurrentCulture)} {word}s";

    /// <summary>Rebuilds the cards, the states and the summary from the sites shown.</summary>
    private void RebuildSiteCards(IReadOnlyList<Sites> shown)
    {
        var states = SiteList.Select(s => s.State?.Trim()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        // Only a real change replaces the list: the drop-down is rebuilt from it, and not while the user is choosing.
        if (!states.SequenceEqual(SiteStates)) SiteStates = states;

        var cards = shown.Where(s => s.SiteID is not null)
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(BuildCard).ToList();
        SiteCards.ReplaceAll(cards);

        string? Shared(Func<Sites, string?> field)
        {
            var values = shown.Select(s => field(s)?.Trim()).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            return values.Count == 1 && !string.IsNullOrWhiteSpace(values[0]) ? values[0] : null;
        }

        SiteSummaryText = shown.Count == 0
            ? string.Empty
            : string.Join(" · ", new[] { Shared(s => s.State), Shared(s => s.FacilityName), Plural(shown.Count, "site") }
                .Where(p => p is not null));
        LoadCardPhotos(cards);
    }

    private SiteCard BuildCard(Sites s)
    {
        var units = UnitList.Where(u => u.SiteID == s.SiteID).ToList();
        string? chip = null;
        var kind = ChipKind.None;
        if (_dueIntervals is { } intervals && units.Count > 0)
        {
            var overdue = units.Count(u => TestSchedule.Evaluate(u, intervals, DateTime.Today).IsOverdue);
            (chip, kind) = overdue > 0 ? ($"{overdue.ToString(CultureInfo.CurrentCulture)} overdue", ChipKind.Error) : ("All up to date", ChipKind.Pass);
        }

        var photo = s.PhotoPath is { Length: > 0 } path && _cardPhotos.TryGetValue(path, out var cached) ? cached : null;
        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, FullAddress(s), s.State?.Trim(), s.FacilityName,
            s.Shortcode, photo, Plural(units.Count, "unit"), chip, kind);
    }

    // ------------------------------------------------------------- card photos

    /// <summary>Width the card photos are decoded to (the photo strip is about 400 px wide).</summary>
    private const int CardPhotoWidth = 640;

    /// <summary>Decoded card photos by stored path; null when the photo is missing or does not decode.</summary>
    private readonly Dictionary<string, Bitmap?> _cardPhotos = new(StringComparer.OrdinalIgnoreCase);

    private void LoadCardPhotos(IEnumerable<SiteCard> cards)
    {
        foreach (var card in cards)
        {
            var site = SiteList.FirstOrDefault(s => s.SiteID == card.Id);
            if (site?.PhotoPath is not { Length: > 0 } path || _cardPhotos.ContainsKey(path)) continue;
            _ = LoadCardPhotoAsync(card.Id, path);
        }
    }

    private async Task LoadCardPhotoAsync(int siteId, string path)
    {
        _cardPhotos[path] = null;   // loading: not started twice
        var photo = await PhotoLoader.LoadAsync(path, CardPhotoWidth);
        _cardPhotos[path] = photo;
        if (photo is null) return;
        for (var i = 0; i < SiteCards.Count; i++)
            if (SiteCards[i].Id == siteId)
                SiteCards[i] = SiteCards[i] with { Photo = photo };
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
        });
    }

    /// <summary>The unit's status chip in the units list: up to date, N days overdue, due in N days.</summary>
    private Avalonia.Controls.Control UnitStatusCell(Units unit)
    {
        if (_dueIntervals is not { } intervals) return new Avalonia.Controls.TextBlock();
        var due = TestSchedule.Evaluate(unit, intervals, DateTime.Today);
        return StatusBadgeCell.Create(due.StateText, UnitStatusClass(due));
    }

    private string? UnitStatusText(Units unit) =>
        _dueIntervals is { } intervals ? TestSchedule.Evaluate(unit, intervals, DateTime.Today).StateText : null;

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
