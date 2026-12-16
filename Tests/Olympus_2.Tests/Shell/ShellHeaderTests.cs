using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Shell;

/// <summary>
/// The app shell's header and sidebar (UI/UX wave 8): recent and pinned places (SHL-01), the bell's schedule (SHL-03), the search
/// box's pause and Recent group (SHL-04), the breadcrumb (SHL-05) and the sync flyout's conflict actions (SHL-06).
/// </summary>
public class ShellHeaderTests
{
    private static ShellPlacesStore TempStore()
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-shell-tests", Guid.NewGuid().ToString("N"), ShellPlacesStore.FileName);
        return new ShellPlacesStore(() => path);
    }

    private static ShellPlace Site(int id, string name) => new() { Kind = SearchHit.Site, Id = id, SiteId = id, Title = name };

    [Fact]
    public void Recent_places_put_the_newest_first_once_and_keep_at_most_twenty()
    {
        var state = new ShellPlacesState();
        for (var i = 1; i <= 25; i++) state.Remember(Site(i, $"Site {i}"));
        state.Remember(Site(23, "Site 23 renamed"));

        Assert.Equal(ShellPlacesState.RecentKept, state.Recent.Count);
        Assert.Equal("Site 23 renamed", state.Recent[0].Title);
        Assert.Single(state.Recent, p => p.Id == 23);

        Assert.True(state.TogglePin(Site(7, "Site 7")));
        Assert.True(state.IsPinned(Site(7, "x")));
        state.Remember(Site(7, "Site 7 renamed"));
        Assert.Equal("Site 7 renamed", state.Pinned.Single().Title);   // a pin shows the newest name
        Assert.False(state.TogglePin(Site(7, "Site 7")));
        Assert.Empty(state.Pinned);
    }

    [Fact]
    public async Task A_pinned_unit_shows_its_status_once_the_switcher_opens()
    {
        var user = new User { UserId = 7, AccessLevel = AccessLevels.Physicist };
        IReadOnlyCollection<int>? asked = null;
        var places = new ShellPlacesViewModel(TempStore(), () => user, readStatus: ids =>
        {
            asked = ids;
            return new Dictionary<int, (string Word, string Tone)> { [42] = (UnitStatusWord.Overdue, UnitStatusWord.Tone.Bad) };
        });
        places.Follow();
        var unit = new ShellPlace { Kind = SearchHit.Unit, Id = 42, SiteId = 3, UnitId = 42, Title = "CT 2", Subtitle = "Cedar Ridge" };
        places.TogglePinCommand.Execute(new ShellPlaceRow(unit, string.Empty, false));
        places.TogglePinCommand.Execute(new ShellPlaceRow(Site(3, "Cedar Ridge"), string.Empty, false));
        Assert.All(places.Pinned, row => Assert.False(row.HasStatus));   // nothing read before the switcher opens

        await places.RefreshPinnedStatusAsync();

        Assert.Equal([42], asked);                                         // units only: a pinned site has no status
        var row = Assert.Single(places.Pinned, r => r.Place.Kind == SearchHit.Unit);
        Assert.Equal((true, UnitStatusWord.Overdue, UnitStatusWord.Tone.Bad), (row.HasStatus, row.StatusWord, row.StatusTone));
        Assert.False(places.Pinned.Single(r => r.Place.Kind == SearchHit.Site).HasStatus);
    }

    [Fact]
    public void Only_sites_units_and_tests_become_places()
    {
        var at = new DateTime(2026, 12, 9, 10, 0, 0);
        Assert.NotNull(ShellPlace.From(new SearchHit(SearchHit.Unit, "CT 2", "Cedar Ridge", 4, 1, 4), at));
        Assert.Null(ShellPlace.From(new SearchHit(SearchHit.Document, "Report", "", 0, 1), at));
        Assert.Null(ShellPlace.From(new SearchHit(SearchHit.Site, "No site id", "", 1), at));
        Assert.Null(ShellPlace.From(new SearchHit(SearchHit.ActionKind, "Plan visit", "", 1, 1)
        {
            Action = new SearchAction(SearchActionKind.PlanVisit, SiteId: 1)
        }, at));
    }

    [Fact]
    public void The_switcher_shows_the_last_site_its_recent_sites_and_pins_per_account()
    {
        User? user = new() { UserId = 12, AccessLevel = AccessLevels.Physicist };
        var now = new DateTime(2026, 12, 9, 10, 0, 0);
        var places = new ShellPlacesViewModel(TempStore(), () => user, () => now);
        places.Follow();
        Assert.Equal(ShellPlacesViewModel.NoSiteText, places.SwitcherText);
        Assert.Empty(places.RecentHits());

        places.Remember(Site(1, "North Valley"));
        places.Remember(new ShellPlace { Kind = SearchHit.Unit, Id = 9, SiteId = 2, UnitId = 9, Title = "CT 2", Subtitle = "Cedar Ridge" });
        places.Remember(Site(2, "Cedar Ridge"));

        Assert.Equal("Cedar Ridge", places.SwitcherText);
        Assert.Equal(new[] { "Cedar Ridge", "North Valley" }, places.RecentSites.Select(r => r.Title));   // sites only
        Assert.Equal("now", places.RecentSites[0].When);
        var hits = places.RecentHits();
        Assert.Equal(new[] { "Cedar Ridge", "CT 2", "North Valley" }, hits.Select(h => h.Title));
        Assert.Equal(ShellPlacesViewModel.RecentCaption, hits[0].GroupHeader);

        ShellPlace? opened = null;
        places.OpenRequested += p => opened = p;
        places.OpenCommand.Execute(places.RecentSites[1]);
        Assert.Equal(1, opened?.SiteId);

        places.TogglePinCommand.Execute(places.RecentSites[1]);
        Assert.True(places.HasPinned);
        Assert.True(places.RecentSites[1].IsPinned);

        // Another account has its own places; the first account's come back with it.
        user = new User { UserId = 13, AccessLevel = AccessLevels.Physicist };
        places.Follow();
        Assert.False(places.HasRecentSites);
        Assert.False(places.HasPinned);
        user = new User { UserId = 12, AccessLevel = AccessLevels.Physicist };
        places.Follow();
        Assert.Equal("North Valley", places.Pinned.Single().Title);
    }

    [Fact]
    public void Recent_sites_say_when_they_were_opened()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0);
        Assert.Equal("now", ShellPlacesViewModel.When(now.AddMinutes(-30), now));
        Assert.NotEqual("now", ShellPlacesViewModel.When(now.AddHours(-2), now));
        Assert.Equal("yesterday", ShellPlacesViewModel.When(now.AddDays(-1), now));
    }

    [Fact]
    public async Task The_bell_reads_at_a_sign_in_s_first_page_and_not_on_every_page_after()
    {
        var reads = 0;
        var user = new User { UserId = 5, AccessLevel = AccessLevels.Physicist };
        var path = Path.Combine(Path.GetTempPath(), "olympus-shell-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
        var centre = new NotificationCentreViewModel(() => user, () => 0, new NotificationStateStore(() => path), () => NotificationBuilderTests.Now,
            _ =>
            {
                reads++;
                return Task.FromResult(NotificationBuilderTests.Sources());
            });

        await centre.RefreshForSignInAsync();
        await centre.RefreshForSignInAsync();
        await centre.RefreshForSignInAsync();
        Assert.Equal(1, reads);

        // Opening the bell, the timer and a sync run read again (RefreshAsync); a new sign-in reads at its first page.
        await centre.RefreshAsync();
        Assert.Equal(2, reads);
        centre.ReadAgainAtNextPage();
        await centre.RefreshForSignInAsync();
        Assert.Equal(3, reads);
    }

    [Fact]
    public async Task A_save_reads_the_bell_again_after_a_pause()
    {
        var reads = 0;
        var user = new User { UserId = 6, AccessLevel = AccessLevels.Physicist };
        var path = Path.Combine(Path.GetTempPath(), "olympus-shell-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
        var centre = new NotificationCentreViewModel(() => user, () => 0, new NotificationStateStore(() => path), () => NotificationBuilderTests.Now,
            _ =>
            {
                reads++;
                return Task.FromResult(NotificationBuilderTests.Sources());
            });
        var every = new FakeTimer();
        var afterSave = new FakeTimer();
        centre.AttachTimer(every, afterSave);

        centre.Saved();                                    // the bell is not shown yet: nothing waits
        Assert.False(afterSave.Running);

        await centre.RefreshForSignInAsync();
        Assert.Equal(1, reads);
        centre.Saved();
        centre.Saved();                                    // a burst of saves restarts the one pause
        Assert.True(afterSave.Running);
        Assert.Equal(NotificationCentreViewModel.SaveRefreshDelay, afterSave.Interval);
        Assert.Equal(1, reads);

        afterSave.Fire();
        Assert.Equal(2, reads);
        Assert.False(afterSave.Running);

        // The shell left the window: both timers stop, and a save no longer waits for one.
        centre.Saved();
        centre.DetachTimer(every);
        Assert.False(every.Running);
        Assert.False(afterSave.Running);
        centre.Saved();
        every.Fire();
        Assert.False(afterSave.Running);
        Assert.Equal(2, reads);
        centre.AttachTimer(every, afterSave);
        Assert.True(every.Running);
    }

    [Fact]
    public void The_sync_pill_s_tone_follows_the_state_and_the_conflicts()
    {
        using var status = new SyncStatusViewModel(user: () => null, connectionString: () => string.Empty, isSetUp: (_, _) => false,
            scheduler: new SyncScheduler(() => null, TimeProvider.System), post: a => a());
        Assert.Equal("Neutral", status.Tone);
        status.State = SyncIndicatorState.Synced;
        Assert.Equal("Ok", status.Tone);
        status.ConflictCount = 2;
        Assert.Equal("Warn", status.Tone);
        status.State = SyncIndicatorState.Problem;
        Assert.Equal("Bad", status.Tone);
        status.State = SyncIndicatorState.Syncing;
        Assert.Equal("Info", status.Tone);
    }

    [Fact]
    public void A_conflict_opens_its_site_or_unit_and_nothing_else()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Conflict Site", "SN-C");
        var siteUid = Db.Query("SELECT Uid FROM Sites WHERE ID = $id", r => r.GetString(0), ("$id", site.SiteID!.Value)).Single();
        var unitUid = Db.Query("SELECT Uid FROM Units WHERE ID = $id", r => r.GetString(0), ("$id", unit.id!.Value)).Single();
        SyncConflictEntry Entry(string table, string row) => new("c1", table, row, "lost", null, DateTimeOffset.Now, null);

        Assert.Equal((site.SiteID!.Value, (int?)null), SyncConflictRecord.Find(Entry("Sites", siteUid)));
        Assert.Equal((site.SiteID!.Value, unit.id), SyncConflictRecord.Find(Entry("Units", unitUid)));
        Assert.Null(SyncConflictRecord.Find(Entry("Units", "no-such-uid")));
        Assert.Null(SyncConflictRecord.Find(Entry("TestSessions", unitUid)));
        Assert.False(SyncConflictRecord.CanOpen(Entry("TestSessions", unitUid)));
    }

    [AvaloniaFact]
    public void With_the_shell_s_timer_typing_waits_for_the_pause_and_an_empty_box_lists_recent_places()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit("Waiting Site", "SN-W");
        GlobalConfig.currentUser = new User { UserId = 9101, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            home.RefreshSearchIndex();
            var timer = new FakeTimer();
            home.UseSearchTimer(timer);

            home.SearchText = "Waiting";
            Assert.Empty(home.SearchResults);                 // nothing yet: the search waits for the pause
            Assert.Equal(HomeViewModel.SearchDelay, timer.Interval);
            timer.Fire();                                      // the pause ended: the search runs (at once in tests)
            Assert.Contains(home.SearchResults, h => h.Title == "Waiting Site");
            Assert.False(home.IsSearchingDocuments);

            // Opening a result makes it a recent place; an empty box lists it under Recent.
            home.OpenSearchHit(home.SearchResults.First(h => h.Title == "Waiting Site"));
            home.ShowRecent();
            Assert.Equal("Waiting Site", home.SearchResults[0].Title);
            Assert.Equal(ShellPlacesViewModel.RecentCaption, home.SearchResults[0].GroupHeader);
            Assert.Equal("Waiting Site", home.Places.SwitcherText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_breadcrumb_names_the_page_on_screen()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = new User { Username = "crumbs", FirstName = "Crumb", AccessLevel = AccessLevels.Physicist };
        try
        {
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            Assert.Equal("Dashboard", Assert.Single(home.Crumbs).Text);
            home.GoToFollowUpsCommand.Execute(null);
            var crumb = Assert.Single(home.Crumbs);
            Assert.Equal(("Follow-ups", true, false), (crumb.Text, crumb.IsCurrent, crumb.ShowsSeparator));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
