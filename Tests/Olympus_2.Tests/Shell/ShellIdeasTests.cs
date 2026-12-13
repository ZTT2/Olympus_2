using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Notifications;

namespace Olympus_2.Tests.Shell;

/// <summary>The shell ideas (SHL.07 sidebar counts, SHL.08 search operators, SHL.09 search result status).</summary>
public class ShellIdeasTests : IDisposable
{
    public ShellIdeasTests() => SignIn();

    private static void SignIn() =>
        GlobalConfig.currentUser = new User { UserId = 9001, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };

    /// <summary>A test database with the physicist signed in (TestDatabase.Create signs out).</summary>
    private static TestDatabase SignedIn()
    {
        var db = TestDatabase.Create();
        SignIn();
        return db;
    }

    public void Dispose() => GlobalConfig.currentUser = null;

    [Fact]
    public void Search_operators_are_read_out_of_the_query()
    {
        var q = SearchQuery.Parse("u: in:north CT t:pass 08:30");
        Assert.Equal(new[] { SearchHit.Unit, SearchHit.Test }.Order(), q.Kinds.Order());
        Assert.Equal(new[] { "north" }, q.SiteWords);
        Assert.Equal(new[] { "ct", "pass", "08:30" }, q.Words);
        Assert.True(q.HasOperators);
        Assert.False(q.Allows(SearchHit.Site));

        var plain = SearchQuery.Parse("Aquilion 4");
        Assert.False(plain.HasOperators);
        Assert.True(plain.Allows(SearchHit.Document));
        Assert.Equal("aquilion 4", plain.Text);
    }

    [Fact]
    public void A_kind_operator_and_in_limit_the_results()
    {
        using var db = SignedIn();
        var north = db.AddSiteAndUnit("North Clinic", "SN-N1");
        db.AddSiteAndUnit("South Clinic", "SN-S1");
        var index = GlobalSearch.BuildIndex();

        // Every word "clinic" matches both sites and their units; u: keeps the units only.
        Assert.Contains(GlobalSearch.Find(index, "clinic"), h => h.Kind == SearchHit.Site);
        var units = GlobalSearch.Find(index, "u: clinic");
        Assert.Equal(2, units.Count);
        Assert.All(units, h => Assert.Equal(SearchHit.Unit, h.Kind));

        // in:north keeps North Clinic's records; an operator alone lists every result it allows.
        var atNorth = GlobalSearch.Find(index, "u: in:north");
        Assert.Equal(north.Unit.id, Assert.Single(atNorth).UnitId);
        Assert.Empty(GlobalSearch.Find(index, "in:nowhere"));

        // An operator leaves out the Actions group.
        Assert.Empty(GlobalSearch.ScopedActions(index, "s: north", GlobalConfig.currentUser));
        Assert.NotEmpty(GlobalSearch.ScopedActions(index, "north", GlobalConfig.currentUser));
    }

    [Fact]
    public void Documents_follow_the_operators()
    {
        using var db = SignedIn();
        var north = db.AddSiteAndUnit("North Clinic", "SN-N1");
        var south = db.AddSiteAndUnit("South Clinic", "SN-S1");
        var index = GlobalSearch.BuildIndex();
        List<SearchHit> Find(string text) =>
        [
            new(SearchHit.Document, "Survey", "North", 0, north.Site.SiteID) { GroupHeader = SearchHit.DocumentsCaption },
            new(SearchHit.Document, "Survey", "South", 0, south.Site.SiteID)
        ];

        Assert.Empty(GlobalSearch.ScopedDocuments(index, "u: survey", Find));
        Assert.Equal(2, GlobalSearch.ScopedDocuments(index, "d: survey", Find).Count);
        var southOnly = Assert.Single(GlobalSearch.ScopedDocuments(index, "in:south survey", Find));
        Assert.Equal(SearchHit.DocumentsCaption, southOnly.GroupHeader);   // the caption moves to the first kept document
    }

    [Fact]
    public void Unit_and_test_results_carry_their_status()
    {
        using var db = SignedIn();
        db.AddSiteAndUnit("North Clinic", "SN-N1");
        var unit = Assert.Single(GlobalSearch.Find(GlobalSearch.BuildIndex(), "SN-N1"), h => h.Kind == SearchHit.Unit);
        Assert.Equal(UnitStatusWord.NeverTested, unit.Status);
        Assert.True(unit.IsBadTone);

        Assert.Equal(("Draft", UnitStatusWord.Tone.Info), GlobalSearch.TestOutcome(TestSession.Draft, null));
        Assert.Equal(("Fail", UnitStatusWord.Tone.Bad), GlobalSearch.TestOutcome(TestSession.Complete, "Fail"));
        Assert.Equal(("Pass", UnitStatusWord.Tone.Ok), GlobalSearch.TestOutcome(TestSession.Complete, "Pass"));
    }

    [Fact]
    public void Sidebar_counts_come_from_the_notifications()
    {
        NotificationItem Item(NotificationKind kind, int count = 1) =>
            new(kind, kind + Guid.NewGuid().ToString(), "t", "d", "s", false, DateTime.Now, null, count);
        var counts = SidebarCounts.From(
        [
            Item(NotificationKind.Message, 3), Item(NotificationKind.Message, 2), Item(NotificationKind.FollowUp),
            Item(NotificationKind.Task), Item(NotificationKind.UnitOverdue)
        ], awaitingApproval: 4);

        Assert.Equal(5, counts.Messages);
        Assert.Equal(1, counts.FollowUps);
        Assert.Equal(5, counts.Boards);
        Assert.Equal("Boards: 1 of your tasks due, 4 awaiting approval", counts.BoardsTip);
        Assert.False(SidebarCounts.None.HasMessages);
        Assert.Equal("99+", SidebarCounts.Badge(120));
    }

    [Fact]
    public void Turning_the_sidebar_counts_off_clears_them()
    {
        var centre = new NotificationCentreViewModel(user: () => null);
        centre.ShowsSidebarCounts = false;
        Assert.Same(SidebarCounts.None, centre.Sidebar);
    }
}
