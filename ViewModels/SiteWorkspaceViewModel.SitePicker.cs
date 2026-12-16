using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;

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
        var hasText = !string.IsNullOrWhiteSpace(_siteFilterString);
        var state = SelectedSiteState;
        var listed = BuildGroupCards(tree, tree.Sites.Where(s => Picker.IsInState(s) && GroupChoice.Keep(s.SiteID)).Select(s => s.SiteID!.Value).ToList(), hasText);
        Picker.Rebuild(tree.Sites, s => !hasText
                                        || s.Name.ContainsText(_siteFilterString) || s.Shortcode.ContainsText(_siteFilterString)
                                        || s.FacilityName.ContainsText(_siteFilterString) || s.State.ContainsText(_siteFilterString), listed);
        if (SelectedSiteState != state) RebuildSitePicker();   // no site has the chosen state any more: the groups count without it
    }

    /// <summary>A site's card: its units (retired ones left out), and how many are overdue or have open follow-ups.</summary>
    private SiteCard BuildCard(Sites s, IImage? photo)
    {
        var (line, chip, kind) = CardState(UnitsInUse(s.SiteID!.Value).ToList());
        return new SiteCard(s.SiteID!.Value, s.Name ?? string.Empty, EquipmentManagerViewModel.FullAddress(s), s.State?.Trim(),
            s.FacilityName, s.Shortcode, photo, line, chip, kind)
        {
            GroupPath = GroupsFirst && !string.IsNullOrWhiteSpace(_siteFilterString) ? SiteGroupLevel.PathOf(_tree!.Groups, s.SiteID!.Value) : null
        };
    }
}
