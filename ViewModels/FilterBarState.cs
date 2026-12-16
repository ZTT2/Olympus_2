using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The state behind a page's filter bar (standards S2 and S3, glossary: Filter bar; the view is <c>Controls/FilterBar</c>). In the
/// standard order: the search box (Ctrl+F; what is typed applies after <see cref="SearchDelay"/> of quiet), the filter
/// <see cref="Chips"/> (on/off chips first, then choice chips) with Clear all, then the result count, the view switch
/// (<see cref="ViewModes"/>) and sort (<see cref="SortOptions"/>) on the right. While more than one row is selected
/// (<see cref="SelectedCount"/>) the bar becomes the bulk-action bar.
/// <para>A page holds one as a property (<c>public FilterBarState Filters { get; } = new();</c>), adds its chips, and re-filters on
/// <see cref="Changed"/> (raised on the UI thread for the applied search, a chip, Clear all, sort and a saved view put back), best with
/// <see cref="FilterAsync{T}"/>, which filters off the UI thread and drops a result that a newer filter overtook. Remembered filters
/// and saved views (<see cref="IListViewPage"/>) go through <see cref="CaptureInto"/> and <see cref="ApplyFrom"/>.</para>
/// </summary>
public sealed partial class FilterBarState : ObservableObject, IDisposable
{
    /// <summary>How long typing must pause before the search applies (P6).</summary>
    public static TimeSpan SearchDelay { get; } = TimeSpan.FromMilliseconds(200);

    /// <summary>The timer the running app gives each bar (App.axaml.cs); null in tests, where the search applies at once.</summary>
    public static Func<IDraftTimer?>? TimerFactory { get; set; }

    private readonly IDraftTimer? _timer;
    private int _quiet;
    private int _generation;

    /// <param name="timer">The debounce timer; by default one from <see cref="TimerFactory"/> (none: the search applies at once).</param>
    public FilterBarState(IDraftTimer? timer = null)
    {
        _timer = timer ?? TimerFactory?.Invoke();
        if (_timer is not null) _timer.Tick += OnTimerTick;
    }

    /// <summary>The filters changed (search applied, a chip, Clear all, sort, a saved view put back): the page filters again.</summary>
    public event EventHandler? Changed;

    /// <summary>The bulk-action bar's Clear selection: the page clears its list's selection.</summary>
    public event EventHandler? ClearSelectionRequested;

    /// <summary>The name the search is kept under in saved views ("Filter", as the list pages used before the bar).</summary>
    public string SearchKey { get; init; } = "Filter";

    // ------------------------------------------------------------------ search

    /// <summary>What is in the search box now (two-way); it applies to <see cref="Search"/> after <see cref="SearchDelay"/>.</summary>
    [ObservableProperty] private string _searchText = string.Empty;

    /// <summary>The applied search (trimmed): what the list is filtered by.</summary>
    public string Search { get; private set; } = string.Empty;

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        ClearAllCommand.NotifyCanExecuteChanged();
        if (_quiet > 0) return;
        if (_timer is null) CommitSearch();
        else _timer.Start(SearchDelay);
    }

    private void OnTimerTick()
    {
        _timer?.Stop();
        CommitSearch();
    }

    /// <summary>Applies what is typed now, without waiting (Enter in the box, Esc, Clear all).</summary>
    public void CommitSearch()
    {
        _timer?.Stop();
        var applied = (SearchText ?? string.Empty).Trim();
        if (applied == Search) return;
        Search = applied;
        OnPropertyChanged(nameof(Search));
        RaiseChanged();
    }

    // ------------------------------------------------------------------ chips

    /// <summary>
    /// Chips that a page adds only after it has read its rows: a value that a saved view brings before then waits here, so the view
    /// is not opened without its filter.
    /// </summary>
    private static readonly string[] LateKeys = [SiteGroupFilter.Key];

    private readonly Dictionary<string, string> _later = new(StringComparer.Ordinal);

    /// <summary>The filter chips in the standard order: on/off chips first, then choice chips, each in the order added.</summary>
    public ObservableCollection<FilterChip> Chips { get; } = new();

    public bool HasChips => Chips.Count > 0;

    /// <summary>Adds an on/off chip ("Overdue", "Retired") and returns it, so the page can set its count and tone.</summary>
    public FilterChip AddToggle(string key, string label, string tone = FilterChip.Neutral) =>
        Add(new FilterChip(key, label) { Tone = tone });

    /// <summary>Adds a choice chip ("Modality" with CT, MR, …) and returns it.</summary>
    public FilterChip AddChoice(string key, string label, IEnumerable<string> options) => Add(new FilterChip(key, label, options));

    /// <summary>Adds <paramref name="chip"/> in its place in the standard order; a chip with the same key is replaced.</summary>
    public FilterChip Add(FilterChip chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        if (Chip(chip.Key) is { } old) Remove(old);
        var at = chip.IsChoice ? Chips.Count : Chips.Count(c => !c.IsChoice);
        Chips.Insert(at, chip);
        chip.Changed += OnChipChanged;
        OnPropertyChanged(nameof(HasChips));
        if (_later.Remove(chip.Key, out var value)) chip.Choose(value);
        return chip;
    }

    /// <summary>Takes a chip off the bar (a filter that no longer applies, such as a modality no unit has).</summary>
    public void Remove(FilterChip chip)
    {
        if (!Chips.Remove(chip)) return;
        chip.Changed -= OnChipChanged;
        OnPropertyChanged(nameof(HasChips));
        if (chip.IsActive) OnChipChanged(chip);
    }

    /// <summary>The chip called <paramref name="key"/>, or null.</summary>
    public FilterChip? Chip(string key) => Chips.FirstOrDefault(c => c.Key == key);

    /// <summary>The on/off chip <paramref name="key"/> is on (false when there is none).</summary>
    public bool IsOn(string key) => Chip(key) is { IsActive: true, IsChoice: false };

    /// <summary>The choice chip <paramref name="key"/>'s value, or null.</summary>
    public string? ValueOf(string key) => Chip(key)?.Value;

    private void OnChipChanged(FilterChip chip)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        ClearAllCommand.NotifyCanExecuteChanged();
        if (_quiet == 0) RaiseChanged();
    }

    // ------------------------------------------------------------------ Clear all

    /// <summary>A search is typed or a chip is on: Clear all shows.</summary>
    public bool HasActiveFilters => !string.IsNullOrWhiteSpace(SearchText) || Chips.Any(c => c.IsActive) || ColumnFilterCount > 0;

    /// <summary>Clear all: empties the search and turns every chip off, then filters once.</summary>
    [RelayCommand(CanExecute = nameof(HasActiveFilters))]
    public void ClearAll() => Quietly(() =>
    {
        ColumnFiltersClearRequested?.Invoke(this, EventArgs.Empty);
        SearchText = string.Empty;
        _later.Clear();
        foreach (var chip in Chips) chip.IsActive = false;
    });

    // ------------------------------------------------------------------ result count, view switch, sort

    /// <summary>The result count at the end of the bar ("13 of 214 units"); null hides it.</summary>
    [ObservableProperty] private string? _resultText;

    /// <summary>The view switch's modes, in order (none: no view switch).</summary>
    public ObservableCollection<ViewModeOption> ViewModes { get; } = new();

    public bool HasViewModes => ViewModes.Count > 0;

    /// <summary>The view mode shown (one of <see cref="ViewModes"/>); the page watches it with PropertyChanged.</summary>
    [ObservableProperty] private string? _viewMode;

    /// <summary>Sets the view switch's modes; the first is shown unless <see cref="ViewMode"/> already names one of them.</summary>
    public void SetViewModes(params string[] modes)
    {
        ViewModes.Clear();
        foreach (var mode in modes.Distinct(StringComparer.Ordinal)) ViewModes.Add(new ViewModeOption(this, mode));
        OnPropertyChanged(nameof(HasViewModes));
        var current = ViewMode is not null && modes.Contains(ViewMode) ? ViewMode : modes.FirstOrDefault();
        if (ViewMode == current) OnViewModeChanged(current);   // the new segments take the current mode
        else ViewMode = current;
    }

    partial void OnViewModeChanged(string? value)
    {
        if (value is not null && ViewModes.Count > 0 && ViewModes.All(m => m.Name != value))
        {
            ViewMode = ViewModes[0].Name;   // a mode the switch does not offer
            return;
        }

        foreach (var mode in ViewModes) mode.IsSelected = mode.Name == value;
    }

    /// <summary>The sort choices ("Due date", "Name"; none: no sort box).</summary>
    public ObservableCollection<string> SortOptions { get; } = new();

    public bool HasSortOptions => SortOptions.Count > 0;

    /// <summary>The chosen sort (one of <see cref="SortOptions"/>); a change raises <see cref="Changed"/>.</summary>
    [ObservableProperty] private string? _sort;

    /// <summary>Sets the sort choices; the first is chosen unless <see cref="Sort"/> already names one of them.</summary>
    public void SetSortOptions(params string[] options)
    {
        Quietly(() =>
        {
            SortOptions.Clear();
            foreach (var option in options.Distinct(StringComparer.Ordinal)) SortOptions.Add(option);
            if (Sort is null || !options.Contains(Sort)) Sort = options.FirstOrDefault();
        }, raise: false);
        OnPropertyChanged(nameof(HasSortOptions));
    }

    partial void OnSortChanged(string? value)
    {
        if (_quiet == 0) RaiseChanged();
    }

    // ------------------------------------------------------------------ bulk-action bar

    /// <summary>How many rows of the list are selected; the page keeps it current.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBulkMode), nameof(SelectionText))]
    private int _selectedCount;

    /// <summary>More than one row is selected: the bulk-action bar takes the filter bar's place (S3).</summary>
    public bool IsBulkMode => SelectedCount > 1;

    /// <summary>"3 selected".</summary>
    public string SelectionText => $"{SelectedCount} selected";

    /// <summary>Clear selection on the bulk-action bar: asks the page to clear its selection.</summary>
    [RelayCommand]
    private void ClearSelection()
    {
        ClearSelectionRequested?.Invoke(this, EventArgs.Empty);
        SelectedCount = 0;
    }

    // ------------------------------------------------------------------ filtering

    /// <summary>The filters now, to read off the UI thread.</summary>
    public FilterQuery Query => new(
        Search,
        Search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
        Chips.Where(c => c.IsActive && !c.IsChoice).Select(c => c.Key).ToHashSet(StringComparer.Ordinal),
        Chips.Where(c => c.IsChoice && c.Value is not null).ToDictionary(c => c.Key, c => c.Value!, StringComparer.Ordinal));

    /// <summary>
    /// The rows of <paramref name="items"/> that <paramref name="keep"/> keeps for the filters now, worked out off the UI thread
    /// (<paramref name="keep"/> must not touch view state). Null when a newer call started meanwhile: the page then leaves its list alone.
    /// </summary>
    public async Task<IReadOnlyList<T>?> FilterAsync<T>(IEnumerable<T> items, Func<T, FilterQuery, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(keep);
        var generation = ++_generation;
        var query = Query;
        var snapshot = items.ToList();
        var kept = await Task.Run(() => (IReadOnlyList<T>)snapshot.Where(item => keep(item, query)).ToList()).ConfigureAwait(true);
        return generation == _generation ? kept : null;
    }

    // ------------------------------------------------------------------ remembered filters and saved views

    /// <summary>
    /// Writes the bar into a page's <see cref="ListViewState"/>: the search under <see cref="SearchKey"/>, each chip under its key (an
    /// on/off chip as true/false, a choice chip as its value, empty for any), the view mode as "View" and the sort as "Sort".
    /// </summary>
    public ListViewState CaptureInto(ListViewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.With(SearchKey, SearchText.Trim());
        foreach (var chip in Chips)
            if (chip.IsChoice) state.With(chip.Key, chip.Value ?? string.Empty);
            else state.With(chip.Key, chip.IsActive);
        foreach (var (key, value) in _later) state.With(key, value);
        if (ViewMode is not null) state.With("View", ViewMode);
        if (Sort is not null) state.With("Sort", Sort);
        return state;
    }

    /// <summary>
    /// Puts back what <see cref="CaptureInto"/> wrote, at once (no wait for the search) and with one <see cref="Changed"/>. Names it
    /// does not find and values it cannot use (a mode or sort the bar does not offer) leave that part as it is. Never throws.
    /// </summary>
    public void ApplyFrom(ListViewState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        Quietly(() =>
        {
            if (state.Text(SearchKey) is { } search) SearchText = search;
            foreach (var chip in Chips)
                if (chip.IsChoice && state.Text(chip.Key) is { } value && (value.Length == 0 || chip.Options.Contains(value)))
                    chip.Choose(value.Length == 0 ? null : value);
                else if (!chip.IsChoice && state.Flag(chip.Key) is { } on) chip.IsActive = on;
            foreach (var key in LateKeys.Where(k => Chip(k) is null))
                if (state.Text(key) is { Length: > 0 } later) _later[key] = later;
                else if (state.ContainsKey(key)) _later.Remove(key);
            if (state.Text("View") is { } view && ViewModes.Any(m => m.Name == view)) ViewMode = view;
            if (state.Text("Sort") is { } sort && SortOptions.Contains(sort)) Sort = sort;
        });
    }

    /// <summary>Runs <paramref name="change"/> without raising <see cref="Changed"/> on each step; applies the search, then raises it once.</summary>
    private void Quietly(Action change, bool raise = true)
    {
        _quiet++;
        try
        {
            change();
        }
        finally
        {
            _quiet--;
        }

        _timer?.Stop();
        var applied = (SearchText ?? string.Empty).Trim();
        if (applied != Search)
        {
            Search = applied;
            OnPropertyChanged(nameof(Search));
        }

        if (raise) RaiseChanged();
    }

    private void RaiseChanged()
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the debounce timer and lets go of it.</summary>
    public void Dispose()
    {
        if (_timer is null) return;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
    }
}
