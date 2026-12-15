using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Services;

/// <summary>The sign-in calls of the sync service, and the request plumbing <see cref="ClientSession"/> shares.</summary>
public sealed class ClientApi(HttpClient http)
{
    /// <summary>
    /// Signs in. Null: the account still has its temporary password (<see cref="ChangePasswordAsync"/>). A refusal or an unreachable
    /// server throws <see cref="ClientProblemException"/>.
    /// </summary>
    public async Task<ClientSession?> SignInAsync(string username, string password)
    {
        var name = username.Trim();
        // A browser has no local database to encrypt; the service allows that since D334.
        using var response = await SendAsync(Post("/auth/login", new LoginBody(name, password, "Browser", false), WireJson.Default.LoginBody));
        var status = (int)response.StatusCode;
        var error = await ErrorOf(response);
        return ClientSignIn.OutcomeOf(status, error) switch
        {
            ClientSignInOutcome.Ok => new ClientSession(this, name, await ReadAsync(response, WireJson.Default.TokenAnswer)),
            ClientSignInOutcome.NewPasswordNeeded => null,
            _ => throw new ClientProblemException(ClientSignIn.Message(status, error, RetryAfter(response)))
        };
    }

    /// <summary>Replaces the temporary password (<c>POST /auth/password</c>); the caller then signs in with the new one.</summary>
    public async Task ChangePasswordAsync(string username, string currentPassword, string newPassword)
    {
        using var response = await SendAsync(Post("/auth/password", new NewPasswordBody(username.Trim(), currentPassword, newPassword),
            WireJson.Default.NewPasswordBody));
        if (!response.IsSuccessStatusCode)
            throw new ClientProblemException(ClientSignIn.NewPasswordMessage((int)response.StatusCode, await ErrorOf(response), RetryAfter(response)));
    }

    internal static HttpRequestMessage Post<T>(string path, T body, JsonTypeInfo<T> type) =>
        new(HttpMethod.Post, path) { Content = JsonContent.Create(body, type) };

    /// <summary>Sends one request; a server that cannot be reached is a <see cref="ClientProblemException"/>.</summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string? accessToken = null)
    {
        if (accessToken is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            using (request) return await http.SendAsync(request);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            throw new ClientProblemException(ClientSignIn.Unreachable(http.BaseAddress!.Authority));
        }
    }

    internal static async Task<T> ReadAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync(type) ?? throw new ClientProblemException(PageText.Refused(500));
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or NotSupportedException)
        {
            throw new ClientProblemException(PageText.Refused(500));
        }
    }

    private static async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return null;
        try
        {
            return (await response.Content.ReadFromJsonAsync(WireJson.Default.ErrorAnswer))?.Error;
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or NotSupportedException)
        {
            return null;
        }
    }

    private static int? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter?.Delta is { } wait ? (int)Math.Ceiling(wait.TotalSeconds) : null;

    /// <summary>The browser's local date (its time zone), sent so due states match the client's day, not the service's UTC day.</summary>
    internal static string Today => DateTime.Now.ToString(ClientDate.Format, CultureInfo.InvariantCulture);

    /// <summary>The browser's local clock, written as the message's sent time (the desktop app writes local time too).</summary>
    internal static string Now => DateTime.Now.ToString(ClientTime.Format, CultureInfo.InvariantCulture);
}
