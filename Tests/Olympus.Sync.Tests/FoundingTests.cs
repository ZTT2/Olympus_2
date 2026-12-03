using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The founding upload and joining from empty (design OLY-19 §14.1, §14.2; D163): one installation uploads its whole
/// database; every other one starts empty, seeds nothing until its first full pull, and converges.
/// </summary>
public sealed class FoundingTests
{
    /// <summary>Every record table both installations have, for the projection.</summary>
    private static string[] SharedTables(Installation a, Installation b)
    {
        static HashSet<string> Tables(Installation at) =>
            Db.Query(at.Open(), "SELECT name FROM sqlite_master WHERE type = 'table'", r => r.GetString(0)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var left = Tables(a);
        var right = Tables(b);
        return SyncSchema.Tables.Where(t => t.IsRecord && t.LocalOnlyRows is null && t.Group != SyncGroup.LocalWithSyncedKeys
                                            && left.Contains(t.Name) && right.Contains(t.Name)).Select(t => t.Name).ToArray();
    }

    private static async Task<Installation> FoundAsync(SyncHarness h)
    {
        var a = await h.AddAsync("A", suites: true);
        var unit = h.AddSiteAndUnit(a);
        h.AddSession(a, unit, "on the founder", TestSession.Complete, "kvp", "mas");
        return a;
    }

    [Fact]
    public async Task A_founding_upload_then_a_join_from_empty_converges_and_later_seeding_on_the_joiner_adds_nothing()
    {
        using var h = new SyncHarness();
        var a = await FoundAsync(h);

        var upload = await SyncEngine.FoundingUploadAsync(a.Context, TestContext.Current.CancellationToken);
        Assert.True(upload.Succeeded, upload.Error);
        Assert.True(upload.Pushed > 0);
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncOutbox"));
        Assert.Equal("1", Scalar(a, "SELECT Value FROM SyncState WHERE Key = 'Joined'"));
        Assert.Equal(0, (await h.SyncAsync(a)).Pulled);   // the cursor moved past its own upload

        var j = await h.AddAsync("J", join: true);
        Assert.Equal(0, Count(j, "SELECT COUNT(*) FROM Users"));   // nothing seeded before the first pull
        await h.SyncAsync(j);

        Assert.Null(Scalar(j, "SELECT Value FROM SyncState WHERE Key = 'JoinPending'"));
        var tables = SharedTables(a, j);
        Projection.AssertConverged(a, j, tables);
        Assert.Equal(1, Count(j, "SELECT COUNT(*) FROM Users WHERE Username = 'Admin'"));

        // The next start runs the seeders; what they would make already arrived with the same Uids.
        h.As(j, () => DatabaseSchema.EnsureCreated(includeSuites: true));
        Assert.Null(Scalar(j, "SELECT Value FROM AppSettings WHERE Key = 'SuiteSeedLastError'"));
        await h.SyncAllAsync();
        Projection.AssertConverged(a, j, tables);
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts") + Count(j, "SELECT COUNT(*) FROM SyncConflicts"));
    }

    [Fact]
    public async Task A_second_founding_upload_is_refused()
    {
        using var h = new SyncHarness();
        var a = await FoundAsync(h);
        Assert.True((await SyncEngine.FoundingUploadAsync(a.Context, TestContext.Current.CancellationToken)).Succeeded);
        var b = await h.AddAsync("B");

        var second = await SyncEngine.FoundingUploadAsync(b.Context, TestContext.Current.CancellationToken);

        Assert.Equal("already_founded", second.ErrorCode);
        Assert.Equal(0, Count(b, "SELECT COUNT(*) FROM SyncOutbox WHERE BaseSeq IS NULL AND TableName = 'Sites'"));
    }

    [Fact]
    public async Task An_interrupted_founding_upload_is_run_again_and_completes()
    {
        using var h = new SyncHarness();
        var a = await FoundAsync(h);
        var pushes = 0;
        a.Interceptor.AfterResponse = (request, _) =>
        {
            // The first batch reaches the service but its answer is lost: the run stops, and the batch is sent again next time.
            if (request.RequestUri?.AbsolutePath == "/sync/push" && ++pushes == 1) throw new HttpRequestException("connection dropped");
            return Task.CompletedTask;
        };

        var first = await SyncEngine.FoundingUploadAsync(a.Context, TestContext.Current.CancellationToken);
        Assert.Equal("offline", first.ErrorCode);
        a.Interceptor.AfterResponse = null;

        var again = await SyncEngine.FoundingUploadAsync(a.Context, TestContext.Current.CancellationToken);
        Assert.True(again.Succeeded, again.Error);

        var j = await h.AddAsync("J", join: true);
        await h.SyncAsync(j);
        Projection.AssertConverged(a, j, SharedTables(a, j));
        Assert.Equal(0, Count(a, "SELECT COUNT(*) FROM SyncConflicts"));
    }
}
