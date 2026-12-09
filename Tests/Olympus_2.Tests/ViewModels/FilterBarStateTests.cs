using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The filter bar's state (FND-04, standards S2/S3): debounced search, chips in the standard order, Clear all, view
/// switch, sort, bulk mode, off-thread filtering and saved views.</summary>
public class FilterBarStateTests
{
    [Fact]
    public void Typing_waits_for_the_pause_before_the_search_applies_and_filters_once()
    {
        var timer = new FakeTimer();
        using var bar = new FilterBarState(timer);
        var changes = 0;
        bar.Changed += (_, _) => changes++;

        bar.SearchText = "c";
        bar.SearchText = "ct";
        Assert.Equal(string.Empty, bar.Search);
        Assert.Equal(0, changes);
        Assert.True(timer.Running);
        Assert.Equal(TimeSpan.FromMilliseconds(200), timer.Interval);

        timer.Fire();
        Assert.Equal("ct", bar.Search);
        Assert.Equal(1, changes);
        Assert.False(timer.Running);
    }

    [Fact]
    public void Commit_search_applies_at_once_and_an_unchanged_search_does_not_filter_again()
    {
        var timer = new FakeTimer();
        using var bar = new FilterBarState(timer);
        var changes = 0;
        bar.Changed += (_, _) => changes++;

        bar.SearchText = "  siemens ";
        bar.CommitSearch();
        Assert.Equal("siemens", bar.Search);
        Assert.False(timer.Running);
        bar.CommitSearch();
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Without_a_timer_the_search_applies_at_once()
    {
        using var bar = new FilterBarState();
        bar.SearchText = "mr";
        Assert.Equal("mr", bar.Search);
    }

    [Fact]
    public void On_off_chips_come_before_choice_chips_whatever_the_order_added()
    {
        using var bar = new FilterBarState();
        bar.AddChoice("Modality", "Modality", ["CT", "MR"]);
        bar.AddToggle("Overdue", "Overdue", FilterChip.Bad);
        bar.AddChoice("Site", "Site", ["North"]);
        bar.AddToggle("Retired", "Retired");

        Assert.Equal(["Overdue", "Retired", "Modality", "Site"], bar.Chips.Select(c => c.Key));
        Assert.True(bar.Chip("Overdue")!.IsBad);
    }

    [Fact]
    public void A_chip_filters_at_once_and_clear_all_turns_everything_off_with_one_change()
    {
        using var bar = new FilterBarState(new FakeTimer());
        var overdue = bar.AddToggle("Overdue", "Overdue");
        var modality = bar.AddChoice("Modality", "Modality", ["CT", "MR"]);
        var changes = 0;
        bar.Changed += (_, _) => changes++;
        Assert.False(bar.HasActiveFilters);
        Assert.False(bar.ClearAllCommand.CanExecute(null));

        overdue.IsActive = true;
        modality.Choose("MR");
        bar.SearchText = "lake";
        Assert.Equal(2, changes);
        Assert.Equal("Modality: MR", modality.Text);
        Assert.True(modality.IsActive);
        Assert.True(bar.HasActiveFilters);
        Assert.True(bar.ClearAllCommand.CanExecute(null));

        bar.ClearAllCommand.Execute(null);
        Assert.Equal(3, changes);
        Assert.False(overdue.IsActive);
        Assert.Null(modality.Value);
        Assert.False(modality.IsActive);
        Assert.Equal(string.Empty, bar.Search);
        Assert.False(bar.HasActiveFilters);
    }

    [Fact]
    public void Removing_a_choice_chip_clears_its_value_and_filters_once()
    {
        using var bar = new FilterBarState();
        var modality = bar.AddChoice("Modality", "Modality", ["CT"]);
        modality.Choose("CT");
        var changes = 0;
        bar.Changed += (_, _) => changes++;

        modality.RemoveCommand.Execute(null);
        Assert.Equal(1, changes);
        Assert.Equal("Modality", modality.Text);

        modality.Choose("Not offered");
        Assert.Null(modality.Value);
    }

    [Fact]
    public void A_count_shows_only_once_it_is_known()
    {
        var chip = new FilterChip("Overdue", "Overdue");
        Assert.False(chip.HasCount);
        chip.Count = 0;
        Assert.True(chip.HasCount);
        Assert.Equal("0", chip.CountText);
    }

    [Fact]
    public void The_view_switch_keeps_one_mode_and_a_sort_change_filters()
    {
        using var bar = new FilterBarState();
        bar.SetViewModes("List", "Timeline");
        Assert.Equal("List", bar.ViewMode);
        Assert.True(bar.ViewModes[0].IsSelected);

        bar.ViewModes[1].IsSelected = true;
        Assert.Equal("Timeline", bar.ViewMode);
        Assert.False(bar.ViewModes[0].IsSelected);

        bar.ViewMode = "Gallery";   // not offered
        Assert.Equal("List", bar.ViewMode);

        bar.SetSortOptions("Due date", "Name");
        Assert.Equal("Due date", bar.Sort);
        var changes = 0;
        bar.Changed += (_, _) => changes++;
        bar.Sort = "Name";
        Assert.Equal(1, changes);
    }

    [Fact]
    public void More_than_one_selected_row_shows_the_bulk_bar_and_clear_selection_asks_the_page()
    {
        using var bar = new FilterBarState();
        var asked = 0;
        bar.ClearSelectionRequested += (_, _) => asked++;
        bar.SelectedCount = 1;
        Assert.False(bar.IsBulkMode);
        bar.SelectedCount = 3;
        Assert.True(bar.IsBulkMode);
        Assert.Equal("3 selected", bar.SelectionText);

        bar.ClearSelectionCommand.Execute(null);
        Assert.Equal(1, asked);
        Assert.False(bar.IsBulkMode);
    }

    [Fact]
    public async Task Filtering_runs_off_the_ui_thread_with_a_snapshot_and_a_superseded_result_is_dropped()
    {
        using var bar = new FilterBarState();
        var overdue = bar.AddToggle("Overdue", "Overdue");
        var rows = new[] { ("CT 2 Siemens", true), ("MR 1 Siemens", false), ("CT 1 GE", true) };
        bar.SearchText = "siemens ct";
        overdue.IsActive = true;

        var kept = await bar.FilterAsync(rows, (r, q) => q.Matches(r.Item1) && (!q.IsOn("Overdue") || r.Item2));
        Assert.NotNull(kept);
        Assert.Equal(["CT 2 Siemens"], kept!.Select(r => r.Item1));

        var gate = new TaskCompletionSource();
        var slow = bar.FilterAsync(rows, (_, _) => gate.Task.Wait(TimeSpan.FromSeconds(5)));
        var fast = await bar.FilterAsync(rows, (_, _) => true);
        gate.SetResult();
        Assert.Null(await slow);
        Assert.Equal(3, fast!.Count);
    }

    [Fact]
    public void Matches_needs_every_word_in_some_field_and_an_empty_search_matches_all()
    {
        Assert.True(FilterQuery.None.Matches("anything"));
        var q = new FilterQuery("ct siemens", ["ct", "siemens"], new HashSet<string>(), new Dictionary<string, string>());
        Assert.True(q.Matches("CT 2", "SIEMENS go.Up"));
        Assert.False(q.Matches("CT 2", "GE"));
        Assert.False(q.Matches(null, "Siemens"));
    }

    [Fact]
    public void Saved_views_round_trip_and_unknown_values_leave_the_bar_alone()
    {
        using var bar = NewBar();
        bar.SearchText = "north";
        bar.Chip("Retired")!.IsActive = true;
        bar.Chip("Modality")!.Choose("MR");
        bar.ViewMode = "Timeline";
        bar.Sort = "Name";
        var saved = bar.CaptureInto(new ListViewState());
        Assert.Equal("north", saved.Text("Filter"));
        Assert.True(saved.Flag("Retired"));
        Assert.Equal("MR", saved.Text("Modality"));

        using var other = NewBar();
        var changes = 0;
        other.Changed += (_, _) => changes++;
        other.ApplyFrom(saved);
        Assert.Equal(1, changes);
        Assert.Equal("north", other.Search);
        Assert.True(other.IsOn("Retired"));
        Assert.Equal("MR", other.ValueOf("Modality"));
        Assert.Equal("Timeline", other.ViewMode);
        Assert.Equal("Name", other.Sort);

        other.ApplyFrom(new ListViewState().With("Modality", "PET").With("View", "Gallery").With("Sort", "Size").With("Unknown", "x"));
        Assert.Equal("MR", other.ValueOf("Modality"));
        Assert.Equal("Timeline", other.ViewMode);
        Assert.Equal("Name", other.Sort);

        other.ApplyFrom(new ListViewState().With("Modality", string.Empty).With("Retired", false));
        Assert.Null(other.ValueOf("Modality"));
        Assert.False(other.IsOn("Retired"));
    }

    private static FilterBarState NewBar()
    {
        var bar = new FilterBarState();
        bar.AddToggle("Retired", "Retired");
        bar.AddChoice("Modality", "Modality", ["CT", "MR"]);
        bar.SetViewModes("List", "Timeline");
        bar.SetSortOptions("Due date", "Name");
        return bar;
    }
}
