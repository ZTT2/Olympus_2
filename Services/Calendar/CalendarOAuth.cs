using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Olympus_2.Services.Calendar;

/// <summary>A user's calendar tokens on this computer (never synced, never logged).</summary>
public sealed record CalendarTokenSet(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt)
{
    /// <summary>True when the access token is used up or will be within a minute.</summary>
    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt.AddMinutes(-1);
}

/// <summary>Why the calendar service refused or could not be reached; the message is for the user and holds no token.</summary>
public sealed class CalendarException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// OAuth 2.0 for the calendar services (BRD.19): authorization code with PKCE (RFC 7636, S256) through the system browser and a
/// loopback redirect (RFC 8252), no client secret kept by Olympus except Google's non-confidential desktop one. Builds the sign-in
/// address and the token requests, and reads the token answers. Pure: no network here.
/// </summary>
public static class CalendarOAuth
{
    public const string MicrosoftScope = "offline_access Calendars.ReadWrite";
    public const string GoogleScope = "https://www.googleapis.com/auth/calendar.events";
    public const string GoogleAuthorize = "https://accounts.google.com/o/oauth2/v2/auth";
    public const string GoogleToken = "https://oauth2.googleapis.com/token";

    public static string MicrosoftAuthorize(string tenant) => $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant)}/oauth2/v2.0/authorize";

    public static string MicrosoftToken(string tenant) => $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant)}/oauth2/v2.0/token";

    /// <summary>A new code verifier: 32 random bytes in base64url (43 characters).</summary>
    public static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>A new state value that ties the answer to this sign-in.</summary>
    public static string NewState() => Base64Url(RandomNumberGenerator.GetBytes(16));

    /// <summary>The S256 code challenge of a verifier.</summary>
    public static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>The address the browser opens to sign in and allow Olympus to use the calendar.</summary>
    public static Uri AuthorizeUri(CalendarProviderKind kind, CalendarRegistration registration, Uri redirect, string challenge, string state)
    {
        var query = new List<(string, string)>
        {
            ("client_id", ClientId(kind, registration)), ("response_type", "code"), ("redirect_uri", redirect.ToString()),
            ("code_challenge", challenge), ("code_challenge_method", "S256"), ("state", state)
        };
        string address;
        if (kind == CalendarProviderKind.Microsoft)
        {
            address = MicrosoftAuthorize(registration.Tenant);
            query.Add(("scope", MicrosoftScope));
            query.Add(("response_mode", "query"));
            query.Add(("prompt", "select_account"));
        }
        else
        {
            address = GoogleAuthorize;
            query.Add(("scope", GoogleScope));
            query.Add(("access_type", "offline"));
            query.Add(("prompt", "consent"));
        }

        return new Uri(address + "?" + string.Join("&", query.Select(p => p.Item1 + "=" + Uri.EscapeDataString(p.Item2))));
    }

    /// <summary>The token request that trades the code from the redirect for tokens.</summary>
    public static HttpRequestMessage CodeRequest(CalendarProviderKind kind, CalendarRegistration registration, string code, string verifier, Uri redirect)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("client_id", ClientId(kind, registration)), new("grant_type", "authorization_code"), new("code", code),
            new("code_verifier", verifier), new("redirect_uri", redirect.ToString())
        };
        AddKindFields(kind, registration, form);
        return new HttpRequestMessage(HttpMethod.Post, TokenAddress(kind, registration)) { Content = new FormUrlEncodedContent(form) };
    }

    /// <summary>The token request that renews the access token with the refresh token.</summary>
    public static HttpRequestMessage RefreshRequest(CalendarProviderKind kind, CalendarRegistration registration, string refreshToken)
    {
        var form = new List<KeyValuePair<string, string>>
        {
            new("client_id", ClientId(kind, registration)), new("grant_type", "refresh_token"), new("refresh_token", refreshToken)
        };
        AddKindFields(kind, registration, form);
        return new HttpRequestMessage(HttpMethod.Post, TokenAddress(kind, registration)) { Content = new FormUrlEncodedContent(form) };
    }

    /// <summary>
    /// Reads a token answer. A renewal that sends no new refresh token keeps <paramref name="previousRefresh"/> (Google sends one only
    /// at first sign-in). Throws <see cref="CalendarException"/> for an error answer; its message never holds a token.
    /// </summary>
    public static CalendarTokenSet ReadTokens(string json, DateTimeOffset now, string? previousRefresh = null)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new CalendarException("The calendar service sent an answer Olympus could not read.", e);
        }

        if (root?["error"] is { } error)
            throw new CalendarException("The calendar service refused the sign-in (" + Short(error.ToString()) + ").");
        var access = root?["access_token"]?.GetValue<string>();
        if (string.IsNullOrEmpty(access)) throw new CalendarException("The calendar service sent no access token.");
        var seconds = root?["expires_in"] is JsonValue v && (v.TryGetValue<long>(out var n) || long.TryParse(v.ToString(), out n)) ? n : 3600;
        var refresh = root?["refresh_token"]?.GetValue<string>();
        return new CalendarTokenSet(access, string.IsNullOrEmpty(refresh) ? previousRefresh : refresh, now.AddSeconds(seconds));
    }

    /// <summary>The query values of a redirect address (<c>?code=…&amp;state=…</c>).</summary>
    public static Dictionary<string, string> Query(string pathAndQuery)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var mark = pathAndQuery.IndexOf('?', StringComparison.Ordinal);
        if (mark < 0) return values;
        foreach (var pair in pathAndQuery[(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=', StringComparison.Ordinal);
            var key = Uri.UnescapeDataString((equals < 0 ? pair : pair[..equals]).Replace('+', ' '));
            var value = equals < 0 ? "" : Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
            values[key] = value;
        }

        return values;
    }

    private static string ClientId(CalendarProviderKind kind, CalendarRegistration registration) =>
        (kind == CalendarProviderKind.Microsoft ? registration.MicrosoftClientId : registration.GoogleClientId)?.Trim()
        ?? throw new CalendarException("An administrator has not added the calendar app registration yet.");

    private static string TokenAddress(CalendarProviderKind kind, CalendarRegistration registration) =>
        kind == CalendarProviderKind.Microsoft ? MicrosoftToken(registration.Tenant) : GoogleToken;

    private static void AddKindFields(CalendarProviderKind kind, CalendarRegistration registration, List<KeyValuePair<string, string>> form)
    {
        if (kind == CalendarProviderKind.Microsoft) form.Add(new("scope", MicrosoftScope));
        else if (!string.IsNullOrWhiteSpace(registration.GoogleClientSecret)) form.Add(new("client_secret", registration.GoogleClientSecret.Trim()));
    }

    private static string Short(string text) => text.Length <= 60 ? text : text[..60];
}
