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

public sealed record NewPasswordBody(string Username, string CurrentPassword, string NewPassword);

public sealed record ErrorAnswer(string? Error);

/// <summary>A sign-in the service refused, or could not get to it; <see cref="Exception.Message"/> is for the person.</summary>
public sealed class SignInRefusedException(string message) : Exception(message);

/// <summary>Source-generated JSON: a trimmed browser build has no reflection-based serializer.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(LoginBody))]
[JsonSerializable(typeof(LoginAnswer))]
[JsonSerializable(typeof(NewPasswordBody))]
[JsonSerializable(typeof(ErrorAnswer))]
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

    /// <summary>
    /// Signs in. <see cref="ClientSignInOutcome.NewPasswordNeeded"/>: the account still has its temporary password
    /// (<see cref="ChangePasswordAsync"/>). A refusal or an unreachable server throws <see cref="SignInRefusedException"/> with a
    /// sentence for the person (<see cref="ClientSignIn"/>).
    /// </summary>
    public async Task<ClientSignInOutcome> SignInAsync(string username, string password)
    {
        // A browser has no local database to encrypt; the service allows that since D334.
        var response = await SendAsync(() => _http.PostAsJsonAsync("/auth/login", new LoginBody(username.Trim(), password, "Browser", false),
            SpikeJson.Default.LoginBody));
        var status = (int)response.StatusCode;
        var error = await ErrorOf(response);
        switch (ClientSignIn.OutcomeOf(status, error))
        {
            case ClientSignInOutcome.Ok:
                var answer = await response.Content.ReadFromJsonAsync(SpikeJson.Default.LoginAnswer)
                             ?? throw new SignInRefusedException(ClientSignIn.Message(500, null));
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", answer.AccessToken);
                return ClientSignInOutcome.Ok;
            case ClientSignInOutcome.NewPasswordNeeded:
                return ClientSignInOutcome.NewPasswordNeeded;
            default:
                throw new SignInRefusedException(ClientSignIn.Message(status, error, RetryAfter(response)));
        }
    }

    /// <summary>Replaces the temporary password (<c>POST /auth/password</c>); the caller then signs in with the new one.</summary>
    public async Task ChangePasswordAsync(string username, string currentPassword, string newPassword)
    {
        var response = await SendAsync(() => _http.PostAsJsonAsync("/auth/password",
            new NewPasswordBody(username.Trim(), currentPassword, newPassword), SpikeJson.Default.NewPasswordBody));
        if (response.IsSuccessStatusCode) return;
        throw new SignInRefusedException(ClientSignIn.NewPasswordMessage((int)response.StatusCode, await ErrorOf(response), RetryAfter(response)));
    }

    private async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return await send();
        }
        catch (HttpRequestException)
        {
            throw new SignInRefusedException(ClientSignIn.Unreachable(_http.BaseAddress!.ToString().TrimEnd('/')));
        }
    }

    private static async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return null;
        try
        {
            return (await response.Content.ReadFromJsonAsync(SpikeJson.Default.ErrorAnswer))?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter?.Delta is { } wait ? (int)Math.Ceiling(wait.TotalSeconds) : null;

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
