using System.Net;
using Microsoft.Data.Sqlite;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Data;

namespace Olympus.SyncService.Tests;

public sealed class OperationsTests : IDisposable
{
    private readonly ServiceFixture _s = new(settings => settings["Sync:BackupsToKeep"] = "2");

    public void Dispose() => _s.Dispose();

    [Fact]
    public async Task Health_AnswersWithoutSignIn_AndIsNotLogged()
    {
        var response = await _s.GetAsync("/health", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(_s.Get<AccessLogStore>().Recent(10));
    }

    [Fact]
    public async Task AccessLog_HasOneRowPerRequest_WithAccountDeviceAndStatus_AndNoBodies()
    {
        var account = _s.AddAccount("phys", AccessLevel.Physicist);
        await _s.GetAsync("/sync/hello", null);
        await _s.LoginAsync("phys", "wrong");
        var good = await _s.SignInAsync("phys");
        await _s.GetAsync("/sync/hello?secret=1", good);

        var log = _s.Get<AccessLogStore>().Recent(10);
        Assert.Equal(4, log.Count);

        var newest = log[0];
        Assert.Equal("/sync/hello", newest.Path); // no query string
        Assert.Equal(200, newest.Status);
        Assert.Equal(account.AccountUid, newest.AccountUid);
        Assert.Equal(good.DeviceUid, newest.DeviceUid);

        Assert.Equal("/auth/login", log[1].Path);
        Assert.Equal(200, log[1].Status);
        Assert.Null(log[1].AccountUid);
        Assert.Equal("/auth/login", log[2].Path);
        Assert.Equal(401, log[2].Status);
        Assert.Equal("/sync/hello", log[3].Path);
        Assert.Equal(401, log[3].Status);
        Assert.Null(log[3].AccountUid);
        Assert.All(log, entry => Assert.False(entry.PatientFieldsSent));
    }

    [Fact]
    public void AllocateSeq_GivesUniqueNumbersWithoutGaps_UnderParallelCallers()
    {
        var store = _s.Get<IRowStore>();
        Assert.Equal(0, store.CurrentSeq());

        var taken = new System.Collections.Concurrent.ConcurrentBag<long>();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (var i = 0; i < 25; i++) taken.Add(store.AllocateSeq());
        });

        Assert.Equal(Enumerable.Range(1, 200).Select(i => (long)i), taken.OrderBy(n => n));
        Assert.Equal(200, store.CurrentSeq());
    }

    [Fact]
    public void Backup_WritesAReadableCopy_AndKeepsOnlyTheNewest()
    {
        _s.AddAccount("phys", AccessLevel.Physicist);
        var job = _s.Get<BackupJob>();

        var first = job.RunOnce();
        _s.Time.Advance(TimeSpan.FromDays(1));
        job.RunOnce();
        _s.Time.Advance(TimeSpan.FromDays(1));
        var third = job.RunOnce();

        Assert.False(File.Exists(first));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(_s.Folder, "backups")).Length);

        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = third, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Username FROM Accounts";
            Assert.Equal("phys", (string?)command.ExecuteScalar());
        }
    }
}
