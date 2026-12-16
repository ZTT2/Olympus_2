using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    private BackupJob JobWith(IRowStore store, Action<string>? delete = null) => new(store, Options.Create(new SyncOptions { BackupsToKeep = 2 }),
        _s.Time, _s.Get<DataPaths>(), NullLogger<BackupJob>.Instance, delete);

    [Fact]
    public void Backup_WhenDeletingAnOldFileIsRefused_StillWritesTheNewOneAndPrunesTheRest()
    {
        var folder = Path.Combine(_s.Folder, "backups");
        Directory.CreateDirectory(folder);
        var deletable = Path.Combine(folder, "rows-20200101-000001000.db");
        var stuck = Path.Combine(folder, "rows-20200101-000002000.db");
        var kept = Path.Combine(folder, "rows-20200101-000003000.db");
        foreach (var path in new[] { deletable, stuck, kept }) File.WriteAllText(path, "old");
        var refused = new List<string>();

        // Deletes are tried newest first, so the refused one comes before the deletable one. Works the same on every OS.
        var job = JobWith(_s.Get<IRowStore>(), path =>
        {
            if (path == stuck)
            {
                refused.Add(path);
                throw new UnauthorizedAccessException("refused");
            }

            File.Delete(path);
        });
        var created = job.RunOnce();

        Assert.True(File.Exists(created));
        Assert.Equal(new[] { stuck }, refused);
        Assert.False(File.Exists(deletable)); // pruning went on past the one that failed
        Assert.True(File.Exists(stuck));
    }

    [Fact]
    public void Backup_WritesToATempFileAndRenames_AFailedCopyLeavesNothingAndTempsDoNotCount()
    {
        var folder = Path.Combine(_s.Folder, "backups");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "rows-20200101-000001000.db.tmp"), "left by a crash");
        var failing = new FailingStore();

        Assert.Throws<IOException>(() => JobWith(failing).RunOnce());
        Assert.Empty(Directory.GetFiles(folder)); // no half-written backup, the failed temp and the old leftover are gone

        var job = JobWith(_s.Get<IRowStore>());
        job.RunOnce();
        _s.Time.Advance(TimeSpan.FromDays(1));
        job.RunOnce();
        _s.Time.Advance(TimeSpan.FromDays(1));
        job.RunOnce();
        Assert.Equal(2, Directory.GetFiles(folder, "*.db").Length);
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public void Backup_TwoRunsInTheSameMillisecond_KeepTheNewerCopyAndDoNotThrow()
    {
        var job = JobWith(_s.Get<IRowStore>());
        var first = job.RunOnce();
        var second = job.RunOnce(); // the fake clock has not moved, so the name is the same
        Assert.Equal(first, second);
        Assert.True(File.Exists(second));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(second)!, "*.tmp"));
    }

    private sealed class FailingStore : IRowStore
    {
        public long AllocateSeq() => 0;
        public long CurrentSeq() => 0;
        public bool IsHealthy() => true;

        public void BackupTo(string destinationFile)
        {
            File.WriteAllText(destinationFile, "half");
            throw new IOException("disk full");
        }

        public IRowWriter BeginWrite() => throw new NotSupportedException();
        public StoredRow? Find(string uid) => null;
        public IReadOnlyList<StoredRow> ReadAfter(long after, int limit, RowScope? scope, string? table = null) => [];
        public RowPage ReadPage(long after, int take, long maxBytes, RowScope? scope, string? table = null) => new([], false);
        public IReadOnlyList<StoredRow> LiveOfSite(string table, string siteUid) => [];
        public IReadOnlyList<StoredRow> LiveRows(string table) => [];

        public Olympus.SyncService.Links.ExpiringLinkRow? FindLinkByHash(string tokenHash) => null;
        public IReadOnlyList<Olympus.SyncService.Links.ExpiringLinkRow> LinksEndingAfter(DateTimeOffset at) => [];
        public CommentMark? FindCommentMark(string uid) => null;
        public bool IsFileInScope(string sha256, RowScope scope) => false;
        public RowHead? FindHead(string uid) => null;
        public IReadOnlyList<StoredRow> WithFileInScope(string sha256, RowScope scope) => [];
    }

    [Fact]
    public void Backup_WhenTheFolderCannotBeUsed_TryRunOnceLogsAndReturnsNull()
    {
        File.WriteAllText(Path.Combine(_s.Folder, "backups"), "a file where the folder should be");

        Assert.Null(_s.Get<BackupJob>().TryRunOnce());

        File.Delete(Path.Combine(_s.Folder, "backups"));
        Assert.NotNull(_s.Get<BackupJob>().TryRunOnce()); // the next interval works again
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
