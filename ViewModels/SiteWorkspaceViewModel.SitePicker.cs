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

namespace Olympus_2.ViewModels;

/// <summary>
/// The Site Workspace's site picker: the facility cards of the Equipment Manager (Shared/SitePicker), shown in place of
/// the tree and record when the page opens with no record to go back to, or from All Sites. A card opens its site.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The site cards fill the page (the tree and record step aside).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkspaceOpen))]
    private bool _isSitePickerOpen = LastRecord is null;

    /// <summary>The tree and record show (the site cards do not).</summary>
    public bool IsWorkspaceOpen => !IsSitePickerOpen;

    private SitePickerCards? _sitePicker;
    private string _siteFilterString = string.Empty;

    private SitePickerCards Picker => _sitePicker ??= NewPicker();

    /// <summary>The cards: the sites shown after the picker's filter text and state, in name order.</summary>
    public BulkObservableCollection<SiteCard> SiteCards => Picker.Cards;

    /// <summary>The site group chosen above the tree or above the site cards: one choice for both.</summary>
    public SiteGroupChoice GroupChoice => Picker.Groups;

    private SitePickerCards NewPicker()
    {
        var picker = new SitePickerCards(BuildCard, OnSitePickerChanged);
        picker.Groups.Changed += OnSiteGroupChosen;
        return picker;
    }

    private void OnSiteGroupChosen()
    {
        RebuildSitePicker();
        RebuildTree();
    }

    /// <summary>The states that have sites (the picker's drop-down adds "All states").</summary>
    public IReadOnlyList<string> SiteStates => Picker.States;

    /// <summary>What the picker shows: "state · facility · N sites".</summary>
    public string SiteSummaryText => Picker.SummaryText;

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedSiteState
    {
        get => Picker.SelectedState;
        set
        {
            if (Picker.SetState(value)) RebuildSitePicker();
        }
    }

    /// <summary>The picker's filter text (site name, short code, facility or state).</summary>
    public string SiteFilterString
    {
        get => _siteFilterString;
        set
        {
            _siteFilterString = value ?? string.Empty;
            RebuildSitePicker();
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void ClearSiteFilter()
    {
        SelectedSiteState = null;
        GroupChoice.Clear();
        SiteFilterString = string.Empty;
    }

    /// <summary>Shows the site cards (All Sites).</summary>
    [RelayCommand]
    private void ShowSitePicker() => IsSitePickerOpen = true;

    /// <summary>Closes the site cards and goes back to the record that was open (shown while there is one).</summary>
    [RelayCommand]
    private void CloseSitePicker() => IsSitePickerOpen = false;

    /// <summary>Opens the site of a card (its click, Enter or Space).</summary>
    [RelayCommand]
    private void OpenSiteCard(SiteCard? card)
    {
        if (card is null) return;
        Show(card.Id);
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

    private void RebuildSitePicker()
    {
        if (_tree is not { } tree) return;
        Picker.Rebuild(tree.Sites, s => string.IsNullOrWhiteSpace(_siteFilterString)
                                        || s.Name.ContainsText(_siteFilterString) || s.Shortcode.ContainsText(_siteFilterString)
                                        || s.FacilityName.ContainsText(_siteFilterString) || s.State.ContainsText(_siteFilterString));
    }

    /// <summary>A site's card: its units (retired ones left out), and how many are overdue or have open follow-ups.</summary>
    private SiteCard BuildCard(Sites s, IImage? photo)
    {
        var units = _tree?.Due.Where(d => d.Unit.SiteID == s.SiteID && !UnitServiceStatus.IsRetired(d.Unit.ServiceStatus)).ToList()
                    ?? new List<DueItem>();
        var overdue = units.Count(d => d.Unit.IsInService && d.IsOverdue);
        var open = units.Sum(OpenFollowUps);
        var line = units.Count.Plural("unit") + (open > 0 ? $" · {open.Plural("open follow-up")}" : string.Empty);
        var (chip, kind) = units.Count == 0
            ? ((string?)null, ChipKind.None)
            : overdue > 0 ? ($"{overdue.ToString(CultureInfo.CurrentCulture)} overdue", ChipKind.Error) : ("All up to date", ChipKind.Pass);
        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, EquipmentManagerViewModel.FullAddress(s), s.State?.Trim(),
            s.FacilityName, s.Shortcode, photo, line, chip, kind);
    }
}
