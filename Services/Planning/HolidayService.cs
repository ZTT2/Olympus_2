using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Services.Maps;

namespace Olympus_2.Services.Planning;

/// <summary>
/// Reads public holidays from Nager.Date (no key, no account) for the practice's country (Q14): only the year and the country code
/// are sent, with the generic <see cref="OsmHttp.UserAgent"/>. The answers go to <see cref="PublicHolidays"/>, so they work offline.
/// </summary>
public sealed class HolidayService
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    /// <summary>The largest answer that is read (1 MB), and the most days kept of a year.</summary>
    public const int MaxBytes = 1024 * 1024, MaxDays = 100;

    private readonly HttpClient _http;

    /// <param name="handler">For tests: answers instead of the network.</param>
    public HolidayService(HttpMessageHandler? handler = null)
    {
        _http = OsmHttp.Create(handler, Timeout);
        _http.MaxResponseContentBufferSize = MaxBytes;
    }

    private static HolidayService _app = new();

    /// <summary>The app's service; tests that turn loading on put their own here, so that no test uses the network.</summary>
    public static HolidayService ForApp
    {
        get => _app;
        internal set => _app = value;
    }

    public static string UrlFor(int year, string country) =>
        $"https://date.nager.at/api/v3/PublicHolidays/{year.ToString(CultureInfo.InvariantCulture)}/{Uri.EscapeDataString(country)}";

    /// <summary>The holidays in a Nager.Date answer; empty when it can't be read.</summary>
    public static List<LoadedHoliday> Parse(string json)
    {
        var result = new List<LoadedHoliday>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || Text(item, "date") is not { } date
                    || !DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    || (Text(item, "name") ?? Text(item, "localName")) is not { } name || string.IsNullOrWhiteSpace(name)) continue;
                var types = Texts(item, "types");
                result.Add(new LoadedHoliday(day, name.Trim(), Texts(item, "counties"), types is null || types.Contains("Public", StringComparer.OrdinalIgnoreCase)));
            }
        }
        catch (JsonException)
        {
            result.Clear();
        }

        return result;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string>? Texts(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : null;

    /// <summary>
    /// The year's holidays of a country, at most <see cref="MaxDays"/> and none of another year. Throws <see cref="HttpRequestException"/>
    /// or a timeout when the service can't be reached or its answer is larger than <see cref="MaxBytes"/>.
    /// </summary>
    public async Task<List<LoadedHoliday>> GetAsync(int year, string country, CancellationToken ct = default) =>
        Parse(await _http.GetStringAsync(UrlFor(year, country), ct).ConfigureAwait(false)).Where(h => h.Day.Year == year).Take(MaxDays).ToList();

    /// <summary>Loads this year and next year for the practice's region. Returns how many were added. Throws when the service can't be reached.</summary>
    public async Task<int> LoadAsync(DateTime today, bool onlyMissing, CancellationToken ct = default)
    {
        var region = PublicHolidays.Region;
        if (!PublicHolidays.LoadsFromInternet || region.Length == 0) return 0;
        var added = 0;
        foreach (var year in new[] { today.Year, today.Year + 1 })
        {
            if (onlyMissing && PublicHolidays.IsLoaded(year, region)) continue;
            added += PublicHolidays.Store(region, await GetAsync(year, PublicHolidays.CountryOf(region), ct).ConfigureAwait(false));
        }

        return added;
    }

    /// <summary>
    /// The quiet yearly load: on an administrator's computer, when the setting is on and a year is missing. Offline or refused, it does
    /// nothing and tries again at the next start. Two computers may both run it: the natural key leaves one set when they sync.
    /// </summary>
    public async Task LoadMissingQuietlyAsync(User? user, DateTime today)
    {
        if (user is not { IsAdministrator: true }) return;
        try
        {
            await LoadAsync(today, onlyMissing: true).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LogService.Info($"Public holidays were not loaded: {e.GetType().Name}");
        }
    }
}
