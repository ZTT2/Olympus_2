using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The dashed "Add Site" card at the end of the site picker's cards (shown only when an add command is set).</summary>
public sealed class SitePickerAddCard
{
    public SitePickerAddCard(string text) => Text = text;
    public string Text { get; }
}

/// <summary>
/// The site picker shared by the Equipment Manager, the Client Report Viewer and Shielding: a filter box, a states
/// drop-down and a summary on top, then a wrapping grid of <see cref="SiteCard"/>s. A click (or Enter or Space) on a
/// card runs <see cref="OpenCommand"/> with the card. The page filters the cards itself (text and state, with its own
/// access rules); this control only shows them and passes the filter text and state back.
/// </summary>
public partial class SitePicker : UserControl
{
    public const string AllStates = "All states";

    public static readonly StyledProperty<IEnumerable<SiteCard>?> CardsProperty =
        AvaloniaProperty.Register<SitePicker, IEnumerable<SiteCard>?>(nameof(Cards));

    /// <summary>Opens a site; the command parameter is the <see cref="SiteCard"/>.</summary>
    public static readonly StyledProperty<ICommand?> OpenCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(OpenCommand));

    /// <summary>
    ///     The site actions of a card's context menu (the parameter is the <see cref="SiteCard"/>): Edit Site, Add Unit and
    ///     Delete site. Null hides the item (only the Equipment Manager sets them).
    /// </summary>
    public static readonly StyledProperty<ICommand?> EditCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(EditCommand));

    public static readonly StyledProperty<ICommand?> AddUnitCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(AddUnitCommand));

    public static readonly StyledProperty<ICommand?> DeleteCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(DeleteCommand));

    /// <summary>Adds a site; null hides the Add Site card (read-only pages).</summary>
    public static readonly StyledProperty<ICommand?> AddCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(AddCommand));

    public static readonly StyledProperty<string> FilterTextProperty =
        AvaloniaProperty.Register<SitePicker, string>(nameof(FilterText), string.Empty, defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The states that have sites (the drop-down adds "All states" first).</summary>
    public static readonly StyledProperty<IEnumerable<string>?> StatesProperty =
        AvaloniaProperty.Register<SitePicker, IEnumerable<string>?>(nameof(States));

    /// <summary>The state shown; null for every state.</summary>
    public static readonly StyledProperty<string?> SelectedStateProperty =
        AvaloniaProperty.Register<SitePicker, string?>(nameof(SelectedState), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>What the cards show ("Alaska · Providence (AK) · 2 sites").</summary>
    public static readonly StyledProperty<string?> SummaryTextProperty =
        AvaloniaProperty.Register<SitePicker, string?>(nameof(SummaryText));

    /// <summary>Clears the filter text and the state (the filtered-empty state's Clear Filter button).</summary>
    public static readonly StyledProperty<ICommand?> ClearFilterCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(ClearFilterCommand));

    /// <summary>Reloads the sites (the icon button at the right of the top row, and F5); null hides it.</summary>
    public static readonly StyledProperty<ICommand?> ReloadCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(ReloadCommand));

    /// <summary>Import Sites and Units… (the icon button left of Reload; its parameter is the button); null hides it.</summary>
    public static readonly StyledProperty<ICommand?> ImportCommandProperty =
        AvaloniaProperty.Register<SitePicker, ICommand?>(nameof(ImportCommand));

    /// <summary>An optional line under the top row (the Client Report Viewer's "which sites you see").</summary>
    public static readonly StyledProperty<string?> NoteProperty =
        AvaloniaProperty.Register<SitePicker, string?>(nameof(Note));

    /// <summary>The hint of the "No sites yet" state.</summary>
    public static readonly StyledProperty<string?> EmptyHintProperty =
        AvaloniaProperty.Register<SitePicker, string?>(nameof(EmptyHint));

    /// <summary>The Add card's and the empty state's add label.</summary>
    public static readonly StyledProperty<string> AddTextProperty =
        AvaloniaProperty.Register<SitePicker, string>(nameof(AddText), "Add Site");

    /// <summary>False hides the empty states (while the page shows a load error instead).</summary>
    public static readonly StyledProperty<bool> ShowEmptyStatesProperty =
        AvaloniaProperty.Register<SitePicker, bool>(nameof(ShowEmptyStates), true);

    public static readonly DirectProperty<SitePicker, bool> HasItemsProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(HasItems), p => p.HasItems);

    public static readonly DirectProperty<SitePicker, bool> ShowsFacilityProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(ShowsFacility), p => p.ShowsFacility);

    public static readonly DirectProperty<SitePicker, bool> IsEmptyWithoutFilterProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(IsEmptyWithoutFilter), p => p.IsEmptyWithoutFilter);

    public static readonly DirectProperty<SitePicker, bool> IsFilteredEmptyProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(IsFilteredEmpty), p => p.IsFilteredEmpty);

    public static readonly DirectProperty<SitePicker, bool> ShowsNoSitesProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(ShowsNoSites), p => p.ShowsNoSites);

    public static readonly DirectProperty<SitePicker, bool> ShowsNoMatchProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(ShowsNoMatch), p => p.ShowsNoMatch);

    public static readonly DirectProperty<SitePicker, bool> ShowsEmptyReloadProperty =
        AvaloniaProperty.RegisterDirect<SitePicker, bool>(nameof(ShowsEmptyReload), p => p.ShowsEmptyReload);

    /// <summary>The site groups of the drop-down (staff pages); null hides it.</summary>
    public static readonly StyledProperty<ViewModels.SiteGroupChoice?> GroupsProperty =
        AvaloniaProperty.Register<SitePicker, ViewModels.SiteGroupChoice?>(nameof(Groups));

    public ViewModels.SiteGroupChoice? Groups { get => GetValue(GroupsProperty); set => SetValue(GroupsProperty, value); }

    /// <summary>Show site groups first (the Site Workspace): the group cards before the site cards. A page that sets them sets them before its <see cref="Cards"/> change.</summary>
    public static readonly StyledProperty<IReadOnlyList<SiteGroupCard>?> GroupCardsProperty =
        AvaloniaProperty.Register<SitePicker, IReadOnlyList<SiteGroupCard>?>(nameof(GroupCards));

    public static readonly StyledProperty<IReadOnlyList<SiteGroupCrumb>?> GroupPathProperty =
        AvaloniaProperty.Register<SitePicker, IReadOnlyList<SiteGroupCrumb>?>(nameof(GroupPath));

    /// <summary>Shows the option Show site groups first; false on a page that does not offer it.</summary>
    public static readonly StyledProperty<bool> HasSiteGroupsProperty = AvaloniaProperty.Register<SitePicker, bool>(nameof(HasSiteGroups));

    public static readonly StyledProperty<bool> ShowGroupsFirstProperty =
        AvaloniaProperty.Register<SitePicker, bool>(nameof(ShowGroupsFirst), defaultBindingMode: BindingMode.TwoWay);

    public IReadOnlyList<SiteGroupCard>? GroupCards { get => GetValue(GroupCardsProperty); set => SetValue(GroupCardsProperty, value); }
    public IReadOnlyList<SiteGroupCrumb>? GroupPath { get => GetValue(GroupPathProperty); set => SetValue(GroupPathProperty, value); }
    public bool HasSiteGroups { get => GetValue(HasSiteGroupsProperty); set => SetValue(HasSiteGroupsProperty, value); }
    public bool ShowGroupsFirst { get => GetValue(ShowGroupsFirstProperty); set => SetValue(ShowGroupsFirstProperty, value); }

    private bool _showsNoSites;
    private bool _showsNoMatch;
    private bool _showsEmptyReload;
    private bool _hasItems;
    private bool _showsFacility;
    private bool _isEmptyWithoutFilter = true;
    private bool _isFilteredEmpty;
    private bool _syncingStates;
    private INotifyCollectionChanged? _observedCards;
    private readonly List<object> _items = new();

    public SitePicker()
    {
        InitializeComponent();
        StateBox.SelectionChanged += (_, _) => OnStateBoxChanged();
        RebuildStates();
        Refresh();
    }

    public IEnumerable<SiteCard>? Cards { get => GetValue(CardsProperty); set => SetValue(CardsProperty, value); }
    public ICommand? OpenCommand { get => GetValue(OpenCommandProperty); set => SetValue(OpenCommandProperty, value); }
    public ICommand? AddCommand { get => GetValue(AddCommandProperty); set => SetValue(AddCommandProperty, value); }
    public ICommand? EditCommand { get => GetValue(EditCommandProperty); set => SetValue(EditCommandProperty, value); }
    public ICommand? AddUnitCommand { get => GetValue(AddUnitCommandProperty); set => SetValue(AddUnitCommandProperty, value); }
    public ICommand? DeleteCommand { get => GetValue(DeleteCommandProperty); set => SetValue(DeleteCommandProperty, value); }
    public string FilterText { get => GetValue(FilterTextProperty); set => SetValue(FilterTextProperty, value); }
    public IEnumerable<string>? States { get => GetValue(StatesProperty); set => SetValue(StatesProperty, value); }
    public string? SelectedState { get => GetValue(SelectedStateProperty); set => SetValue(SelectedStateProperty, value); }
    public string? SummaryText { get => GetValue(SummaryTextProperty); set => SetValue(SummaryTextProperty, value); }
    public ICommand? ClearFilterCommand { get => GetValue(ClearFilterCommandProperty); set => SetValue(ClearFilterCommandProperty, value); }
    public ICommand? ReloadCommand { get => GetValue(ReloadCommandProperty); set => SetValue(ReloadCommandProperty, value); }
    public ICommand? ImportCommand { get => GetValue(ImportCommandProperty); set => SetValue(ImportCommandProperty, value); }
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    public string? EmptyHint { get => GetValue(EmptyHintProperty); set => SetValue(EmptyHintProperty, value); }
    public string AddText { get => GetValue(AddTextProperty); set => SetValue(AddTextProperty, value); }
    public bool ShowEmptyStates { get => GetValue(ShowEmptyStatesProperty); set => SetValue(ShowEmptyStatesProperty, value); }

    /// <summary>At least one card is shown.</summary>
    public bool HasItems { get => _hasItems; private set => SetAndRaise(HasItemsProperty, ref _hasItems, value); }

    /// <summary>The cards span more than one facility: each card shows its facility on a muted line.</summary>
    public bool ShowsFacility { get => _showsFacility; private set => SetAndRaise(ShowsFacilityProperty, ref _showsFacility, value); }

    /// <summary>No cards and no filter: the "No sites yet" state.</summary>
    public bool IsEmptyWithoutFilter
    {
        get => _isEmptyWithoutFilter;
        private set => SetAndRaise(IsEmptyWithoutFilterProperty, ref _isEmptyWithoutFilter, value);
    }

    /// <summary>No cards while a filter text or a state is set: the "No sites match the filter" state.</summary>
    public bool IsFilteredEmpty { get => _isFilteredEmpty; private set => SetAndRaise(IsFilteredEmptyProperty, ref _isFilteredEmpty, value); }

    /// <summary>The "No sites yet" state is shown (no cards, no filter, no load error).</summary>
    public bool ShowsNoSites { get => _showsNoSites; private set => SetAndRaise(ShowsNoSitesProperty, ref _showsNoSites, value); }

    /// <summary>The "No sites match the filter" state is shown.</summary>
    public bool ShowsNoMatch { get => _showsNoMatch; private set => SetAndRaise(ShowsNoMatchProperty, ref _showsNoMatch, value); }

    /// <summary>The "No sites yet" state offers Reload (a page that cannot add sites).</summary>
    public bool ShowsEmptyReload
    {
        get => _showsEmptyReload;
        private set => SetAndRaise(ShowsEmptyReloadProperty, ref _showsEmptyReload, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CardsProperty)
        {
            if (_observedCards is not null) _observedCards.CollectionChanged -= OnCardsChanged;
            _observedCards = Cards as INotifyCollectionChanged;
            if (_observedCards is not null) _observedCards.CollectionChanged += OnCardsChanged;
            Refresh();
        }
        else if (change.Property == AddCommandProperty || change.Property == AddTextProperty ||
                 change.Property == FilterTextProperty || change.Property == ReloadCommandProperty ||
                 change.Property == ShowEmptyStatesProperty || change.Property == GroupCardsProperty)
        {
            Refresh();
        }
        else if (change.Property == GroupsProperty)
        {
            GroupBox.DataContext = Groups;
            GroupBox.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(ViewModels.SiteGroupChoice.HasOptions)) { FallbackValue = false });
            Refresh();
        }
        else if (change.Property == StatesProperty)
        {
            RebuildStates();
        }
        else if (change.Property == SelectedStateProperty)
        {
            SyncStateBox();
            Refresh();
        }
    }

    private void OnCardsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Refresh();

    /// <summary>Rebuilds the items (the cards, then the Add card) and the derived flags.</summary>
    private void Refresh()
    {
        var cards = Cards?.ToList() ?? new List<SiteCard>();
        _items.Clear();
        _items.AddRange(GroupCards ?? []);
        _items.AddRange(cards);
        if (_items.Count > 0 && AddCommand is not null) _items.Add(new SitePickerAddCard(AddText));
        CardsHost.ItemsSource = null;
        CardsHost.ItemsSource = _items.ToList();

        var filtered = !string.IsNullOrWhiteSpace(FilterText) || SelectedState is not null || Groups?.IsActive == true;
        var isEmpty = cards.Count == 0 && GroupCards is not { Count: > 0 };
        HasItems = !isEmpty;
        ShowsFacility = cards.Select(c => c.Facility).Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(System.StringComparer.CurrentCultureIgnoreCase).Skip(1).Any();
        IsEmptyWithoutFilter = isEmpty && !filtered;
        IsFilteredEmpty = isEmpty && filtered;
        ShowsNoSites = IsEmptyWithoutFilter && ShowEmptyStates;
        ShowsNoMatch = IsFilteredEmpty && ShowEmptyStates;
        ShowsEmptyReload = AddCommand is null && ReloadCommand is not null;
    }

    private void RebuildStates()
    {
        _syncingStates = true;
        try
        {
            var items = new List<string> { AllStates };
            if (States is { } states) items.AddRange(states.Where(s => !string.IsNullOrWhiteSpace(s)));
            StateBox.ItemsSource = items;
        }
        finally
        {
            _syncingStates = false;
        }

        SyncStateBox();
    }

    /// <summary>Shows <see cref="SelectedState"/> in the drop-down ("All states" for null or a state no longer listed).</summary>
    private void SyncStateBox()
    {
        _syncingStates = true;
        try
        {
            var items = (StateBox.ItemsSource as IList) ?? new List<string>();
            var index = SelectedState is null ? 0 : items.IndexOf(SelectedState);
            StateBox.SelectedIndex = index < 0 ? 0 : index;
        }
        finally
        {
            _syncingStates = false;
        }
    }

    private void OnStateBoxChanged()
    {
        if (_syncingStates) return;
        var chosen = StateBox.SelectedIndex <= 0 ? null : StateBox.SelectedItem as string;
        if (chosen != SelectedState) SelectedState = chosen;
    }
}
