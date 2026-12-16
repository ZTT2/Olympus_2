using Olympus.Sync.Contracts;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Olympus.SyncService.Accounts;

namespace Olympus.SyncService.Tests;

/// <summary>A clock the tests move by hand.</summary>
public sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan span) => _now += span;
}

/// <summary>TestServer has no socket, so it reports no remote address; this gives every request one.</summary>
internal sealed class FakeConnectionAddress : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(ServiceFixture.ConnectionAddress);
            return nextMiddleware();
        });
        next(app);
    };
}

public sealed record Session(string DeviceUid, string AccessToken, string RefreshToken);

/// <summary>
/// One in-process service with its own temporary data folder and clock. Password hashes use 1,000 iterations so the
/// suite stays fast; the app's 600,000 is the production default.
/// </summary>
public sealed class ServiceFixture : IDisposable
{
    public const string Password = "correct horse";
    public const string SetupSecret = "Test-Setup-Secret-0123456789-ABCDEFGHIJ"; // 39 characters, above the 32 minimum

    /// <summary>The address the test server reports for the connection: the reverse proxy, when one is configured.</summary>
    public const string ConnectionAddress = "10.0.0.1";

    private readonly WebApplicationFactory<Program> _factory;

    public ServiceFixture(Action<Dictionary<string, string?>>? configure = null, Action<IServiceCollection>? services = null)
    {
        Folder = Path.Combine(Path.GetTempPath(), "olympus-sync-tests-" + Guid.NewGuid().ToString("N"));
        var settings = new Dictionary<string, string?>
        {
            ["Sync:DataFolder"] = Folder,
            ["Sync:PasswordIterations"] = "1000",
            ["Sync:BackupIntervalHours"] = "0",
            ["Sync:SetupSecret"] = SetupSecret
        };
        configure?.Invoke(settings);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
            builder.ConfigureTestServices(serviceCollection =>
            {
                serviceCollection.AddSingleton<TimeProvider>(Time);
                serviceCollection.AddTransient<IStartupFilter, FakeConnectionAddress>();
                services?.Invoke(serviceCollection);
            });
        });
        Client = _factory.CreateClient();
    }

    public string Folder { get; }
    public ManualTime Time { get; } = new();
    public HttpClient Client { get; }

    /// <summary>A client that sends a body while it is written. <see cref="Client"/> follows redirects and for that reads the whole body before it sends the request.</summary>
    public HttpClient StreamingClient() => _factory.Server.CreateClient();

    public T Get<T>() where T : notnull => _factory.Services.GetRequiredService<T>();

    public Account AddAccount(string username, string level, bool passwordChangeRequired = false) =>
        Get<AccountStore>().Create(username, PasswordHasher.Hash(Password, 1000), level, passwordChangeRequired)!;

    /// <summary>Posts to <c>/admin/bootstrap</c> with the set-up secret (or the one given; null sends none).</summary>
    public async Task<HttpResponseMessage> BootstrapAsync(string username, string password, string? secret = SetupSecret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/admin/bootstrap") { Content = JsonContent.Create(new { username, password }) };
        if (secret is not null) request.Headers.Add("X-Setup-Secret", secret);
        return await Client.SendAsync(request);
    }

    /// <summary>Signs in from a client address, as a reverse proxy would report it in X-Forwarded-For.</summary>
    public async Task<HttpResponseMessage> LoginFromAsync(string clientAddress, string username, string password = Password)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/auth/login") { Content = JsonContent.Create(new { username, password, deviceName = "Test PC", databaseEncrypted = true }) };
        request.Headers.Add("X-Forwarded-For", clientAddress);
        return await Client.SendAsync(request);
    }

    public async Task<HttpResponseMessage> LoginAsync(string username, string password = Password, string device = "Test PC") =>
        await Client.PostAsJsonAsync("/auth/login", new { username, password, deviceName = device, databaseEncrypted = true });

    public async Task<Session> SignInAsync(string username, string password = Password, string device = "Test PC")
    {
        var response = await LoginAsync(username, password, device);
        response.EnsureSuccessStatusCode();
        return await ReadSessionAsync(response);
    }

    public static async Task<Session> ReadSessionAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        return new Session(root.GetProperty("deviceUid").GetString()!, root.GetProperty("accessToken").GetString()!,
            root.GetProperty("refreshToken").GetString()!);
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, Session? session, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (session is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> GetAsync(string url, Session? session) => SendAsync(HttpMethod.Get, url, session);

    public async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("error", out var error) ? error.GetString() : null;
    }

    /// <summary>
    /// Pooled connections keep a database file open, which blocks deleting it on Windows. Only this file's pool is cleared:
    /// ClearAllPools would also reach connections that tests running in parallel in this process are still using.
    /// </summary>
    public static void ClearPool(string path)
    {
        using var handle = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = true }.ToString());
        SqliteConnection.ClearPool(handle);
    }

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
        ClearPool(Path.Combine(Folder, "rows.db"));
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
        }
    }
}
