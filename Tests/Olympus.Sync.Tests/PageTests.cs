using Olympus.Sync.Tests.Harness;
using Olympus_2.Models.Testing;
using TestResult = Olympus_2.Models.Testing.TestResult;
using Olympus_2.Models.Testing.Suites;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// Rev. 2 P5, the acceptance test of the shared input pages rule on the sync client (design OLY-19 §8.7, D71; D168): the
/// highest page revision wins whichever save is later, and a different page at the same revision is shown as a page conflict
/// on every installation. No per-cell merge.
/// </summary>
public sealed class PageTests
{
    private static readonly string[] Sessions = ["Sites", "Units", "TestSessions"];

    /// <summary>A draft session with two results that both read page p1 (dose 1, revision 1), on A and B.</summary>
    private static async Task<(SyncHarness H, Installation A, Installation B, string Session)> SharedPageAsync()
    {
        var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        var uid = Uid(a, "TestSessions", h.AddSession(a, h.AddSiteAndUnit(a), "draft", TestSession.Draft, "kvp", "mas"));
        h.EditSession(a, uid, s => s.Results.ForEach(r => SetPage(r, "1", 1)));
        await h.SyncAllAsync();
        return (h, a, b, uid);
    }

    private static void SetPage(TestResult result, string dose, long revision)
    {
        result.Inputs[PageKeys.Cell("p1", "dose")] = dose;
        result.Inputs[PageKeys.Revision("p1")] = revision.ToString();
    }

    private static LoadedPage Page(SyncHarness h, Installation at, string uid) => h.As(at, () =>
        PageRevisions.Load(TestManager.GetSession((int)Count(at, "SELECT ID FROM TestSessions WHERE Uid = $u", ("$u", uid)))!.Results, "p1"));

    [Fact]
    public async Task A_page_saved_at_a_higher_revision_survives_a_later_save_of_the_session_elsewhere()
    {
        var (h, a, b, uid) = await SharedPageAsync();
        using var _ = h;

        h.EditSession(b, uid, s => s.Results.ForEach(r => SetPage(r, "2", 2)));
        await Later();
        h.EditSession(a, uid, s => s.Notes = "notes from A, saved later");   // A still has page revision 1
        await h.SyncAsync(b);   // accepted
        await h.SyncAsync(a);   // later: last write wins on the service, page revision 1 with it
        await h.SyncAllAsync(rounds: 3);

        foreach (var at in new[] { a, b })
        {
            var page = Page(h, at, uid);
            Assert.False(page.Conflict);
            Assert.Equal(2, page.Revision);
            Assert.Equal("2", page.Keys[PageKeys.Cell("p1", "dose")]);
            Assert.Equal("notes from A, saved later", Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        }

        Projection.AssertConverged(a, b, Sessions);
    }

    [Fact]
    public async Task A_page_saved_at_a_higher_revision_survives_when_its_own_push_loses()
    {
        var (h, a, b, uid) = await SharedPageAsync();
        using var _ = h;

        h.EditSession(b, uid, s => s.Results.ForEach(r => SetPage(r, "2", 2)));
        await Later();
        h.EditSession(a, uid, s => s.Notes = "notes from A, saved later");
        await h.SyncAsync(a);   // accepted
        await h.SyncAsync(b);   // B's earlier save loses; B keeps its page and sends the merged session
        await h.SyncAllAsync(rounds: 3);

        foreach (var at in new[] { a, b })
        {
            Assert.Equal(2, Page(h, at, uid).Revision);
            Assert.Equal("notes from A, saved later", Scalar(at, "SELECT Notes FROM TestSessions WHERE Uid = $u", ("$u", uid)));
        }

        Projection.AssertConverged(a, b, Sessions);
    }

    [Fact]
    public async Task Two_different_pages_at_the_same_revision_become_a_page_conflict_on_every_installation()
    {
        var (h, a, b, uid) = await SharedPageAsync();
        using var _ = h;

        h.EditSession(b, uid, s => s.Results.ForEach(r => SetPage(r, "2", 2)));
        await Later();
        h.EditSession(a, uid, s => s.Results.ForEach(r => SetPage(r, "3", 2)));
        await h.SyncAsync(b);
        await h.SyncAsync(a);
        await h.SyncAllAsync(rounds: 3);

        foreach (var at in new[] { a, b })
        {
            var page = Page(h, at, uid);
            Assert.True(page.Conflict);
            Assert.Equal(["2", "3"], page.Versions.Select(v => v.Keys[PageKeys.Cell("p1", "dose")]).Order());
        }

        Projection.AssertConverged(a, b, Sessions);
    }
}
