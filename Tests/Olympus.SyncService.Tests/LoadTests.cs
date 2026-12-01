using System.Collections.Concurrent;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;
using static Olympus.SyncService.Tests.SyncDriver;

namespace Olympus.SyncService.Tests;

/// <summary>
/// Launch size (design §10.1, D-4: 4 physicists, 100 client accounts; §16.7 2): pushers in parallel and at least 100 pulling
/// devices at the same time. Every puller that follows its cursor sees every record exactly once: no sequence number is
/// skipped because a lower one committed later.
/// </summary>
public sealed class LoadTests : IDisposable
{
    private readonly ServiceFixture _s = new();

    public void Dispose() => _s.Dispose();

    [Fact]
    public async Task Four_pushers_and_a_hundred_pullers_leave_no_gap_in_the_pull_sequence()
    {
        const int pushers = 4, batches = 8, sitesPerBatch = 5, pullers = 100;
        _s.AddAccount("admin", AccessLevel.Administrator);
        var drivers = new List<SyncDriver>();
        for (var i = 0; i < pushers; i++) drivers.Add(new SyncDriver(_s, await _s.SignInAsync("admin", device: "pusher " + i)));
        var readers = new List<SyncDriver>();
        for (var i = 0; i < pullers; i++) readers.Add(new SyncDriver(_s, await _s.SignInAsync("admin", device: "puller " + i)));

        var pushing = Task.WhenAll(drivers.Select((d, p) => Task.Run(async () =>
        {
            for (var b = 0; b < batches; b++)
            {
                var changes = Enumerable.Range(0, sitesPerBatch).Select(k => Site(NewUid(), $"Site {p}-{b}-{k}")).ToArray();
                var answer = await d.PushAsync(changes);
                Assert.All(answer.Results, r => Assert.Equal(ChangeStatus.Accepted, r.Status));
            }
        })));

        var seen = new ConcurrentDictionary<int, List<long>>();
        var pulling = Task.WhenAll(readers.Select((r, i) => Task.Run(async () =>
        {
            var mine = seen.GetOrAdd(i, _ => []);
            long cursor = 0;
            while (true)
            {
                var done = pushing.IsCompleted;   // read before pulling: after the pushers finish, one more full catch-up
                while (true)
                {
                    var page = await r.PullAsync(cursor, 50);
                    mine.AddRange(page.Changes.Select(c => c.Seq));
                    cursor = page.LastSeq;
                    if (!page.More) break;
                }
                if (done) return;
                await Task.Delay(5);
            }
        })));

        await Task.WhenAll(pushing, pulling);

        var total = _s.Get<IRowStore>().CurrentSeq();
        Assert.Equal(pushers * batches * sitesPerBatch, total);
        var expected = Enumerable.Range(1, (int)total).Select(n => (long)n).ToList();
        Assert.Equal(pullers, seen.Count);
        foreach (var (i, list) in seen)
            Assert.True(expected.SequenceEqual(list), $"puller {i} saw {list.Count} changes, {list.Distinct().Count()} distinct, of {total}");
    }
}
