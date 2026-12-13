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
[JsonSerializable(typeof(ClientUnitsResponse))]
[JsonSerializable(typeof(ClientUnitDetail))]
[JsonSerializable(typeof(ClientConversationsResponse))]
[JsonSerializable(typeof(ClientConversationDetail))]
[JsonSerializable(typeof(ClientSendMessage))]
[JsonSerializable(typeof(ClientMarkRead))]
[JsonSerializable(typeof(ClientWriteAnswer))]
internal sealed partial class SpikeJson : JsonSerializerContext;

/// <summary>Signs in to the sync service and reads the client endpoints (the browser's fetch under HttpClient).</summary>
public sealed class DashboardClient(Uri service)
{
    private readonly HttpClient _http = new() { BaseAddress = service };

    /// <summary>The browser's local date (its time zone), sent so due states match the client's day, not the service's UTC day.</summary>
    public static string Today => DateTime.Now.ToString(ClientDate.Format, System.Globalization.CultureInfo.InvariantCulture);

    private static string WithToday(string path) => $"{path}?{ClientDate.QueryName}={Today}";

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
        await _http.GetFromJsonAsync(WithToday("/client/dashboard"), SpikeJson.Default.ClientDashboardResponse)
        ?? throw new InvalidOperationException("The dashboard was empty.");

    public async Task<ClientUnitsResponse> UnitsAsync() =>
        await _http.GetFromJsonAsync(WithToday("/client/units"), SpikeJson.Default.ClientUnitsResponse)
        ?? throw new InvalidOperationException("The units list was empty.");

    public async Task<ClientUnitDetail> UnitAsync(string uid) =>
        await _http.GetFromJsonAsync(WithToday($"/client/units/{Uri.EscapeDataString(uid)}"), SpikeJson.Default.ClientUnitDetail)
        ?? throw new InvalidOperationException("The unit was empty.");

    /// <summary>The browser's local clock, written as the message's sent time (the desktop app writes local time too).</summary>
    public static string Now => DateTime.Now.ToString(ClientTime.Format, System.Globalization.CultureInfo.InvariantCulture);

    public async Task<ClientConversationsResponse> ConversationsAsync() =>
        await _http.GetFromJsonAsync("/client/conversations", SpikeJson.Default.ClientConversationsResponse)
        ?? throw new InvalidOperationException("The conversations list was empty.");

    public async Task<ClientConversationDetail> ConversationAsync(string uid) =>
        await _http.GetFromJsonAsync($"/client/conversations/{Uri.EscapeDataString(uid)}", SpikeJson.Default.ClientConversationDetail)
        ?? throw new InvalidOperationException("The conversation was empty.");

    public async Task<ClientWriteAnswer> SendAsync(string conversationUid, string body) =>
        await AnswerAsync(await _http.PostAsJsonAsync($"/client/conversations/{Uri.EscapeDataString(conversationUid)}/messages",
            new ClientSendMessage(body, Now), SpikeJson.Default.ClientSendMessage));

    public async Task<ClientWriteAnswer> MarkReadAsync(string conversationUid) =>
        await AnswerAsync(await _http.PostAsJsonAsync($"/client/conversations/{Uri.EscapeDataString(conversationUid)}/read",
            new ClientMarkRead(Now), SpikeJson.Default.ClientMarkRead));

    private static async Task<ClientWriteAnswer> AnswerAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"The service refused it: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync(SpikeJson.Default.ClientWriteAnswer) ?? new ClientWriteAnswer(null);
    }
}
