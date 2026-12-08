using System;
using System.Net.Http;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services.Maps;

/// <summary>
/// The HTTP client of the Site Map's OpenStreetMap services (tiles and Nominatim): a generic User-Agent
/// "Olympus/&lt;version&gt;" as their usage policies ask, and nothing personal (no account, e-mail or site data in headers).
/// </summary>
public static class OsmHttp
{
    /// <summary>The User-Agent sent with every tile and geocoding request.</summary>
    public static string UserAgent => $"Olympus/{AppSyncSetup.AppVersion}";

    /// <summary>The attribution the OpenStreetMap licence asks for wherever its tiles are shown.</summary>
    public const string Attribution = "© OpenStreetMap contributors";

    /// <summary>A client with the User-Agent and a short timeout; <paramref name="handler"/> is for tests (no network).</summary>
    public static HttpClient Create(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = timeout ?? TimeSpan.FromSeconds(15);
        http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return http;
    }
}
