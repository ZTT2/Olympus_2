using Olympus.Sync.Contracts;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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

public sealed record Session(string DeviceUid, string AccessToken, string RefreshToken);

/// <summary>
/// One in-process service with its own temporary data folder and clock. Password hashes use 1,000 iterations so the
/// suite stays fast; the app's 600,000 is the production default.
/// </summary>
public sealed class ServiceFixture : IDisposable
{
    public const string Password = "correct horse";

    private readonly WebApplicationFactory<Program> _factory;

    public ServiceFixture(Action<Dictionary<string, string?>>? configure = null)
    {
        Folder = Path.Combine(Path.GetTempPath(), "olympus-sync-tests-" + Guid.NewGuid().ToString("N"));
        var settings = new Dictionary<string, string?>
        {
            ["Sync:DataFolder"] = Folder,
            ["Sync:PasswordIterations"] = "1000",
            ["Sync:BackupIntervalHours"] = "0"
        };
        configure?.Invoke(settings);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
        });
        Client = _factory.CreateClient();
    }

    public string Folder { get; }
    public ManualTime Time { get; } = new();
    public HttpClient Client { get; }

    public T Get<T>() where T : notnull => _factory.Services.GetRequiredService<T>();

    public Account AddAccount(string username, string level, bool passwordChangeRequired = false) =>
        Get<AccountStore>().Create(username, PasswordHasher.Hash(Password, 1000), level, passwordChangeRequired)!;

    public async Task<HttpResponseMessage> LoginAsync(string username, string password = Password, string device = "Test PC") =>
        await Client.PostAsJsonAsync("/auth/login", new { username, password, deviceName = device });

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

    public void Dispose()
    {
        Client.Dispose();
        _factory.Dispose();
        // Pooled connections keep the files open, which blocks deleting them on Windows.
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        }
        catch (IOException)
        {
        }
    }
}
