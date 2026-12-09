using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>list-views.json: each account's last filters and saved views per page, local and never synced.</summary>
public class ListViewStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(TestEnvironment.Root, "list-views-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_folder, ListViewStore.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private ListViewStore Store() => new(() => FilePath);

    [Fact]
    public void Last_filters_round_trip_per_account_and_page()
    {
        var store = Store();
        Assert.Null(store.LoadLast(1, "FollowUps"));
        Assert.True(store.SaveLast(1, "FollowUps", new ListViewState().With("Filter", "CT").With("ShowResolved", false)));
        Assert.True(store.SaveLast(2, "FollowUps", new ListViewState().With("Filter", "MR")));
        Assert.True(store.SaveLast(1, "Boards", new ListViewState().With("Assignee", 7)));

        var fresh = Store();
        var mine = fresh.LoadLast(1, "FollowUps")!;
        Assert.Equal("CT", mine.Text("Filter"));
        Assert.False(mine.Flag("ShowResolved"));
        Assert.Equal("MR", fresh.LoadLast(2, "FollowUps")!.Text("Filter"));
        Assert.Equal(7, fresh.LoadLast(1, "Boards")!.Number("Assignee"));
        Assert.Null(fresh.LoadLast(2, "Boards"));
    }

    [Fact]
    public void Saved_views_are_named_listed_in_order_replaced_by_name_and_deleted()
    {
        var store = Store();
        Assert.True(store.SaveView(1, "EquipmentManager", "  Texas CT  ", new ListViewState().With("SiteState", "TX")));
        Assert.True(store.SaveView(1, "EquipmentManager", "Arizona", new ListViewState().With("SiteState", "AZ")));
        Assert.False(store.SaveView(1, "EquipmentManager", "   ", new ListViewState()));
        Assert.Equal(new[] { "Arizona", "Texas CT" }, store.ViewNames(1, "EquipmentManager"));
        Assert.Empty(store.ViewNames(2, "EquipmentManager"));

        // The same name in another case replaces the view.
        Assert.True(store.SaveView(1, "EquipmentManager", "texas ct", new ListViewState().With("SiteState", "NM")));
        Assert.Equal(new[] { "Arizona", "texas ct" }, store.ViewNames(1, "EquipmentManager"));
        Assert.Equal("NM", store.LoadView(1, "EquipmentManager", "TEXAS CT")!.Text("SiteState"));

        Assert.True(store.DeleteView(1, "EquipmentManager", "Arizona"));
        Assert.False(store.DeleteView(1, "EquipmentManager", "Arizona"));
        Assert.Equal(new[] { "texas ct" }, store.ViewNames(1, "EquipmentManager"));
    }

    [Fact]
    public void A_long_name_is_cut_and_the_last_filters_are_kept_beside_the_views()
    {
        var store = Store();
        Assert.True(store.SaveLast(1, "Dosimetry", new ListViewState().With("View", "Timeline")));
        Assert.True(store.SaveView(1, "Dosimetry", new string('x', 100), new ListViewState()));
        Assert.Equal(ListViewStore.MaxNameLength, Assert.Single(store.ViewNames(1, "Dosimetry")).Length);
        Assert.Equal("Timeline", store.LoadLast(1, "Dosimetry")!.Text("View"));
    }

    [Fact]
    public void Unknown_and_old_names_in_the_file_are_ignored()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, """
            {
              "1": {
                "FollowUps": {
                  "Last": { "Filter": "CT", "OldSetting": "whatever" },
                  "Views": { "Mine": { "Folder": "escalated" } },
                  "Pinned": true
                },
                "PageFromANewerVersion": { "Last": { "X": "1" } }
              },
              "SchemaVersion": { }
            }
            """);
        var store = Store();
        var last = store.LoadLast(1, "FollowUps")!;
        Assert.Equal("CT", last.Text("Filter"));
        Assert.Null(last.Flag("OldSetting"));   // not a flag: ignored by a page that would read one
        Assert.Equal("escalated", store.LoadView(1, "FollowUps", "Mine")!.Text("Folder"));

        // Writing keeps what this version does not know about other pages.
        Assert.True(store.SaveLast(1, "FollowUps", new ListViewState().With("Filter", "MR")));
        Assert.Equal("1", Store().LoadLast(1, "PageFromANewerVersion")!.Text("X"));
    }

    [Fact]
    public void A_file_that_cannot_be_read_gives_nothing_and_is_replaced_on_save()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{ not json");
        var store = Store();
        Assert.Null(store.LoadLast(1, "Boards"));
        Assert.Empty(store.ViewNames(1, "Boards"));
        Assert.True(store.SaveLast(1, "Boards", new ListViewState().With("Filter", "x")));
        Assert.Equal("x", store.LoadLast(1, "Boards")!.Text("Filter"));
    }

    [Fact]
    public void Values_that_are_not_numbers_or_flags_read_as_null()
    {
        var state = new ListViewState().With("A", "yes").With("B", "12x").With("C", (string?)null);
        Assert.Null(state.Flag("A"));
        Assert.Null(state.Number("B"));
        Assert.False(state.ContainsKey("C"));
        Assert.Null(state.Text("Missing"));
    }
}
