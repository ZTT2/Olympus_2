using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Spike;

public sealed record LoginBody(string Username, string Password, string DeviceName, bool DatabaseEncrypted);

public sealed record LoginAnswer(string AccessToken, string RefreshToken, string DeviceUid);

/// <summary>Source-generated JSON: a trimmed browser build has no reflection-based serializer.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(LoginBody))]
[JsonSerializable(typeof(LoginAnswer))]
[JsonSerializable(typeof(ClientDashboardResponse))]
internal sealed partial class SpikeJson : JsonSerializerContext;

/// <summary>Signs in to the sync service and reads <c>GET /client/dashboard</c> (the browser's fetch under HttpClient).</summary>
public sealed class DashboardClient(Uri service)
{
    private readonly HttpClient _http = new() { BaseAddress = service };

    public async Task SignInAsync(string username, string password)
    {
        // A browser has no local database to encrypt: the service must be told so, or allow it (a policy question for later).
        var response = await _http.PostAsJsonAsync("/auth/login", new LoginBody(username, password, "Browser spike", false), SpikeJson.Default.LoginBody);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Sign-in failed: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        var answer = await response.Content.ReadFromJsonAsync(SpikeJson.Default.LoginAnswer)
                     ?? throw new InvalidOperationException("Sign-in gave no token.");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer.AccessToken);
    }

    public async Task<ClientDashboardResponse> DashboardAsync() =>
        await _http.GetFromJsonAsync("/client/dashboard", SpikeJson.Default.ClientDashboardResponse)
        ?? throw new InvalidOperationException("The dashboard was empty.");
}
