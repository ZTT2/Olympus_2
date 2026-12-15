using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using Olympus_2.Tests.Infrastructure;

namespace Olympus.Sync.Tests.Harness;

/// <summary>
/// The service's and every installation's clock (design OLY-19 §16.4 "time control"): the real clock moved by an offset the
/// test sets. It follows real time because the outbox's change times come from SQLite's own clock, as in the app; a frozen
/// clock would make every change "later than the server" and the service clamps those to its own time (§8.1).
/// </summary>
public sealed class HarnessTime : TimeProvider
{
    private TimeSpan _offset;
    public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + _offset;
    public void Advance(TimeSpan span) => _offset += span;
}

/// <summary>Records what each pull told the UI (§11.3: plain tests have no dispatcher).</summary>
public sealed class RecordingNotifier : ISyncNotifier
{
    public List<(IReadOnlyCollection<string> Tables, IReadOnlyCollection<string> Uids)> Calls { get; } = [];
    public void RecordsChanged(IReadOnlyCollection<string> tables, IReadOnlyCollection<string> uids) => Calls.Add((tables.ToList(), uids.ToList()));
}

/// <summary>Collects the engine's log lines.</summary>
public sealed class ListLog : ISyncLog
{
    public List<string> Lines { get; } = [];
    public void Info(string message) => Lines.Add(message);
    public void Warn(string message, Exception? error = null) => Lines.Add(message + (error is null ? "" : ": " + error.Message));
}

/// <summary>One installation of Olympus: its own data folder, encrypted database and sync state.</summary>
public sealed class Installation
{
    internal Installation(string name, string folder, SyncContext context, Interceptor interceptor)
    {
        Interceptor = interceptor;
        Name = name;
        Folder = folder;
        Context = context;
    }

    public string Name { get; }
    public string Folder { get; }

    /// <summary>Runs code between the engine and the service (an edit while a push is out; a dropped connection).</summary>
    public Interceptor Interceptor { get; internal set; }
    public string DatabasePath => Path.Combine(Folder, "Olympus2_Test.db");
    public SyncContext Context { get; internal set; }
    public RecordingNotifier Notifier => (RecordingNotifier)Context.Notifier;
    public ListLog Log => (ListLog)Context.Log;

    public SqliteConnection Open() => Db.Open(Context.ConnectionString);

    public override string ToString() => Name;
}

/// <summary>
/// The two-installation simulation (design OLY-19 §16.4): one sync service in-process and two or three installations, each
/// with its own data folder. Cooperative and on one thread: <see cref="As{T}"/> points <c>GlobalConfig</c> at an
/// installation for a manager call (<c>GlobalConfig.UseDataFolder</c>), <see cref="SyncAsync"/> runs the real engine with
/// that installation's <see cref="SyncContext"/>. The engine never reads <c>GlobalConfig</c>, so a run cannot pass by
/// using the wrong installation's statics; <c>GlobalConfig</c> points at a folder of its own outside <see cref="As{T}"/>.
/// </summary>
public sealed class SyncHarness : IDisposable
{
    public const string AdminUsername = "Admin";
    public const string ServicePassword = "correct horse battery";
    public const string SetupSecret = "Harness-Setup-Secret-0123456789-ABCDEFG";

    private WebApplicationFactory<global::Program> _service;
    private readonly Dictionary<string, string?> _settings;
    private readonly List<Installation> _installations = [];
    private readonly IDisposable _elsewhere;

    /// <param name="requireEncryptedInstallations">Turns on <c>Sync:RequireEncryptedInstallations</c> (off by default since the browser sign-in decision).</param>
    public SyncHarness(bool requireEncryptedInstallations = false)
    {
        Root = Path.Combine(TestEnvironment.Root, "harness-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Root);
        _settings = new Dictionary<string, string?>
        {
            ["Sync:DataFolder"] = Path.Combine(Root, "service"),
            ["Sync:PasswordIterations"] = "1000",
            ["Sync:BackupIntervalHours"] = "0",
            ["Sync:SetupSecret"] = SetupSecret,
            ["Sync:RequireEncryptedInstallations"] = requireEncryptedInstallations ? "true" : "false"
        };
        _service = BuildService();

        // Outside As(), GlobalConfig points at an empty folder of its own: an engine that read it would find nothing (§11.1).
        _elsewhere = GlobalConfig.UseDataFolder(Path.Combine(Root, "elsewhere"));
        GlobalConfig.currentUser = null;
    }

    private WebApplicationFactory<global::Program> BuildService() =>
        new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in _settings) builder.UseSetting(key, value);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(Time);
                services.AddSingleton<Olympus.SyncService.Mail.IMailTransport>(Mail);   // no real email, ever
            });
        });

    /// <summary>
    /// Stops the service and starts it again on the same data folder (§16.4 fault injection: a restart between a push and a
    /// pull). Each installation gets a new connection; its refresh token is still good, as on a real restart.
    /// </summary>
    public void RestartService()
    {
        var old = _service;
        _service = BuildService();
        old.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (var installation in _installations)
        {
            installation.Context.Http.Dispose();
            installation.Interceptor = new Interceptor();
            installation.Context = installation.Context with { Http = CreateClient(installation.Interceptor) };
        }
    }

    /// <summary>
    /// A copy of the service's backups at this moment (D213 tests): the row store (as Litestream would restore it) and the
    /// stored files (as the nightly copy holds them). Returns the folder for <see cref="RestoreService"/>.
    /// </summary>
    public string SnapshotService()
    {
        var snapshot = Path.Combine(Root, "snapshot-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(snapshot);
        using (var connection = Service<Olympus.SyncService.Data.SqliteDatabase>().Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "VACUUM INTO $file";
            command.Parameters.AddWithValue("$file", Path.Combine(snapshot, "rows.db"));
            command.ExecuteNonQuery();
        }

        CopyFolder(Path.Combine(ServiceFolder, "blobs"), Path.Combine(snapshot, "blobs"));
        return snapshot;
    }

    /// <summary>
    /// Restores the service from <paramref name="snapshot"/> as the runbook does: the row store and the stored files are put
    /// back and the service starts again. In place, the data folder's other files stay (the restore marker among them);
    /// <paramref name="newVolume"/> starts from a data folder that has lost them (a new disk).
    /// </summary>
    public void RestoreService(string snapshot, bool newVolume = false)
    {
        _service.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (var name in new[] { "rows.db", "rows.db-wal", "rows.db-shm" })
            File.Delete(Path.Combine(ServiceFolder, name));
        File.Copy(Path.Combine(snapshot, "rows.db"), Path.Combine(ServiceFolder, "rows.db"));
        var blobs = Path.Combine(ServiceFolder, "blobs");
        if (Directory.Exists(blobs)) Directory.Delete(blobs, recursive: true);
        CopyFolder(Path.Combine(snapshot, "blobs"), blobs);
        if (newVolume) File.Delete(Path.Combine(ServiceFolder, "restore-marker"));

        _service = BuildService();
        foreach (var installation in _installations)
        {
            installation.Context.Http.Dispose();
            installation.Interceptor = new Interceptor();
            installation.Context = installation.Context with { Http = CreateClient(installation.Interceptor) };
        }
    }

    /// <summary>
    /// Another sync service answers at the same address (D229 tests): a new, empty data folder with its own administrator. The
    /// installations keep their databases and tokens, which this service does not know.
    /// </summary>
    public async Task ReplaceWithAnotherServiceAsync()
    {
        _service.Dispose();
        SqliteConnection.ClearAllPools();
        _settings["Sync:DataFolder"] = Path.Combine(Root, "other-service-" + Guid.NewGuid().ToString("N")[..8]);
        _service = BuildService();
        _bootstrapped = false;
        await BootstrapAsync();
        foreach (var installation in _installations)
        {
            installation.Context.Http.Dispose();
            installation.Interceptor = new Interceptor();
            installation.Context = installation.Context with { Http = CreateClient(installation.Interceptor) };
        }
    }

    /// <summary>The service's data folder.</summary>
    public string ServiceFolder => _settings["Sync:DataFolder"]!;

    private static void CopyFolder(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private bool _bootstrapped;

    /// <summary>The service's first administrator, made once (TestServer allows no synchronous call, so not in the constructor).</summary>
    private async Task BootstrapAsync()
    {
        if (_bootstrapped) return;
        _bootstrapped = true;
        using var client = _service.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/admin/bootstrap")
            { Content = JsonContent.Create(new { username = AdminUsername, password = ServicePassword }) };
        request.Headers.Add("X-Setup-Secret", SetupSecret);
        (await client.SendAsync(request, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
    }

    public string Root { get; }
    public HarnessTime Time { get; } = new();

    /// <summary>The service's mail transport: records each email instead of sending it.</summary>
    public HarnessMailTransport Mail { get; } = new();
    public IReadOnlyList<Installation> Installations => _installations;

    /// <summary>A service resource (the row store, accounts) for assertions.</summary>
    public T Service<T>() where T : notnull => _service.Services.GetRequiredService<T>();

    /// <summary>A count from the service's row store (<c>Rows</c>, <c>RowHistory</c>, <c>Conflicts</c>), for assertions.</summary>
    public long ServiceCount(string sql, params (string, object?)[] parameters)
    {
        using var connection = Service<Olympus.SyncService.Data.SqliteDatabase>().Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A new installation with a fresh database (the tests' template, encrypted with the test key), signed in to the
    /// service as the administrator. <paramref name="encrypted"/> false says the database is plain at sign-in.
    /// </summary>
    public async Task<Installation> AddAsync(string name, bool encrypted = true, bool signIn = true, string username = AdminUsername,
        int accessLevel = AccessLevels.Administrator, bool suites = false, bool join = false)
    {
        await BootstrapAsync();
        var folder = Path.Combine(Root, name);
        Directory.CreateDirectory(folder);
        var interceptor = new Interceptor();
        using (GlobalConfig.UseDataFolder(folder))
        {
            GlobalConfig.EnsureFolders();
            var target = GlobalConfig.dbLocation_test;
            if (join)
            {
                // Joining (§14.2, D166): a new, empty database marked before the app builds its schema, so nothing is seeded.
                using (var connection = Db.Open(Db.ConnectionStringFor(target, TestEnvironment.TestKey))) SyncStore.PrepareForJoining(connection);
                SqliteConnection.ClearAllPools();
                DatabaseSchema.EnsureCreated(includeSuites: true);
                SqliteConnection.ClearAllPools();
            }
            else
            {
                using var template = TestDatabase.Create(includeSuites: suites);
                SqliteConnection.ClearAllPools();
                File.Copy(template.Path, target);
            }
        }

        var context = new SyncContext(
            Db.ConnectionStringFor(Path.Combine(folder, "Olympus2_Test.db"), TestEnvironment.TestKey),
            Path.Combine(folder, "Assets"),
            CreateClient(interceptor),
            new MemoryTokenStore(),
            encrypted,
            accessLevel,
            "99.0.0",
            new RecordingNotifier(),
            Time,
            new ListLog(),
            TimeSpan.Zero) { Account = username };   // as the app: the signed-in account syncs (D190)
        var installation = new Installation(name, folder, context, interceptor);
        _installations.Add(installation);
        if (signIn) await SignInAsync(installation, username);
        return installation;
    }

    /// <summary>
    /// A client installation (§10.2): <paramref name="admin"/> makes the client's <c>Users</c> record with its assigned sites
    /// through the app and syncs it (the service makes the account), the account gets the harness password (the temporary
    /// password flow has its own service tests), and a new installation signs in as the client.
    /// </summary>
    public async Task<Installation> AddClientAsync(Installation admin, string name, string username, params int[] siteIdsOnAdmin)
    {
        var userId = As(admin, () => UserManager.SaveAccount(
            new User { Username = username, FirstName = "Client", LastName = username, AccessLevel = AccessLevels.Client },
            "local-password-1", siteIdsOnAdmin, null, false));
        await SyncAsync(admin);
        var userUid = Fixtures.Scalar(admin, "SELECT Uid FROM Users WHERE ID = $id", ("$id", userId))!;
        var accounts = Service<Olympus.SyncService.Accounts.AccountStore>();
        var account = accounts.FindByUserUid(userUid) ?? throw new InvalidOperationException("The service made no account for " + username);
        accounts.SetPassword(account.AccountUid, Olympus.Sync.Contracts.PasswordHasher.Hash(ServicePassword, 1000));
        return await AddAsync(name, username: username, accessLevel: AccessLevels.Client);
    }

    public Task SignInAsync(Installation installation, string username, string password = ServicePassword) =>
        SyncEngine.SignInAsync(installation.Context, username, password, installation.Name, TestContext.Current.CancellationToken);

    /// <summary>Runs <paramref name="work"/> (manager calls) as <paramref name="installation"/>, signed in as <paramref name="user"/> (null: nobody, which managers treat as the app itself).</summary>
    public T As<T>(Installation installation, Func<T> work, User? user = null)
    {
        var previousUser = GlobalConfig.currentUser;
        using var scope = GlobalConfig.UseDataFolder(installation.Folder);
        GlobalConfig.currentUser = user;
        try
        {
            return work();
        }
        finally
        {
            GlobalConfig.currentUser = previousUser;
            SqliteConnection.ClearAllPools();
        }
    }

    public void As(Installation installation, Action work, User? user = null) => As(installation, () =>
    {
        work();
        return 0;
    }, user);

    /// <summary>One run of the real engine as <paramref name="installation"/>; fails the test if it stopped with an error, unless asked not to.</summary>
    public async Task<SyncRunResult> SyncAsync(Installation installation, bool expectSuccess = true)
    {
        // The file registry's background pass runs inline here (§16.4: no scheduler, the hasher runs inline).
        As(installation, () =>
        {
            using var connection = installation.Open();
            Olympus_2.Services.SyncAttachmentHasher.RunPass(connection, GlobalConfig.assetsRoot);
        });
        var result = await SyncEngine.RunAsync(installation.Context, TestContext.Current.CancellationToken);
        if (expectSuccess && !result.Succeeded)
            throw new Xunit.Sdk.XunitException($"{installation.Name}: sync stopped ({result.ErrorCode}): {result.Error}\n" +
                                               string.Join("\n", installation.Log.Lines));
        return result;
    }

    /// <summary>Syncs every installation in turn, <paramref name="rounds"/> times (A, B, A, B … converges in two rounds for plain edits).</summary>
    public async Task SyncAllAsync(int rounds = 2)
    {
        for (var i = 0; i < rounds; i++)
            foreach (var installation in _installations) await SyncAsync(installation);
    }

    private HttpClient CreateClient(Interceptor interceptor)
    {
        var client = _service.CreateDefaultClient(interceptor);
        return client;
    }

    public void Dispose()
    {
        foreach (var installation in _installations) installation.Context.Http.Dispose();
        _service.Dispose();
        _elsewhere.Dispose();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Removed with the test root at exit.
        }
    }
}

/// <summary>
/// Sits between an installation's engine and the service: <see cref="BeforePush"/> runs once a push request has been
/// packed and before the service sees it; <see cref="AfterResponse"/> runs once an answer has come back.
/// </summary>
public sealed class Interceptor : DelegatingHandler
{
    public Func<Task>? BeforePush { get; set; }
    public Func<HttpRequestMessage, HttpResponseMessage, Task>? AfterResponse { get; set; }

    /// <summary>
    /// Fault injection (§16.4): asked for each request with its running number; <see cref="Fault.BeforeSend"/> drops the
    /// connection before the service sees the request, <see cref="Fault.AfterResponse"/> after it answered (a lost answer).
    /// </summary>
    public Func<HttpRequestMessage, int, Fault>? Faults { get; set; }

    /// <summary>An answer the service never gave (a throttle, an outage): a non-null response is returned without sending the request.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Respond { get; set; }

    private int _requests;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var fault = Faults?.Invoke(request, ++_requests) ?? Fault.None;
        if (fault == Fault.BeforeSend) throw new HttpRequestException("connection dropped before the request");
        if (Respond?.Invoke(request) is { } canned) return canned;
        if (BeforePush is { } before && request.RequestUri?.AbsolutePath == "/sync/push")
        {
            BeforePush = null;
            await before();
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (fault == Fault.AfterResponse)
        {
            response.Dispose();
            throw new HttpRequestException("connection dropped before the answer");
        }

        if (AfterResponse is { } after) await after(request, response);
        return response;
    }
}

public enum Fault
{
    None,
    BeforeSend,
    AfterResponse
}

/// <summary>The harness service's mail transport: keeps what would have been sent, so a test sees the email without any server.</summary>
public sealed class HarnessMailTransport : Olympus.SyncService.Mail.IMailTransport
{
    private readonly Lock _gate = new();
    private readonly List<Olympus.SyncService.Mail.OutgoingMail> _sent = [];

    public IReadOnlyList<Olympus.SyncService.Mail.OutgoingMail> Sent
    {
        get { lock (_gate) return _sent.ToList(); }
    }

    public Task SendAsync(Olympus.SyncService.Mail.MailConfig config, Olympus.SyncService.Mail.OutgoingMail mail, CancellationToken cancel)
    {
        lock (_gate) _sent.Add(mail);
        return Task.CompletedTask;
    }

    public Task<int> ReceiveAsync(Olympus.SyncService.Mail.MailConfig config, int max, Action<Olympus.SyncService.Mail.IncomingMail> handle, CancellationToken cancel) => Task.FromResult(0);
}
