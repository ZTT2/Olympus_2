using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services.OfflinePack;

/// <summary>What an offline pack is prepared for: the site, its units and their modalities, and the visit day.</summary>
public sealed record OfflinePackScope(int SiteId, string SiteName, IReadOnlyList<int> UnitIds, IReadOnlyList<string> Modalities, DateTime VisitDay);

/// <summary>
/// One provider's part of an offline pack: how many of its items are on this computer, how many could not be fetched, and a
/// sentence per problem ("3 image series could not be downloaded: offline").
/// </summary>
public sealed record OfflinePackPart(string Key, string Title, int Ready, int Missing, IReadOnlyList<string> Problems)
{
    public bool IsReady => Missing == 0 && Problems.Count == 0;

    /// <summary>"Site files: 12 ready" or "Image series: 4 ready, 2 missing".</summary>
    public string Text => $"{Title}: {Ready} ready" + (Missing > 0 ? $", {Missing} missing" : string.Empty);

    public static OfflinePackPart Failed(IOfflinePackProvider provider, string problem) => new(provider.Key, provider.Title, 0, 0, new[] { problem });
}

/// <summary>
/// One area's share of the offline pack (shared block #24). Each area registers its provider once with
/// <see cref="OfflinePacks.Register"/>; preparing a pack runs every provider in <see cref="Order"/>. A provider fetches what its
/// area needs on site (files, image series, its own cached data) and reports what is ready; it never fails the whole pack.
/// </summary>
public interface IOfflinePackProvider
{
    /// <summary>A stable name ("site.files"); a second provider with the same key replaces the first.</summary>
    string Key { get; }

    /// <summary>What the part is called on screen ("Site files").</summary>
    string Title { get; }

    /// <summary>Lower runs first (the sync run is 0, so later providers see fresh data).</summary>
    int Order { get; }

    Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel);
}

/// <summary>A prepared pack: when, for which site, and each part's state.</summary>
public sealed record OfflinePackResult(int SiteId, DateTime PreparedAt, IReadOnlyList<OfflinePackPart> Parts)
{
    public bool IsReady => Parts.All(p => p.IsReady);

    /// <summary>"Offline pack ready · 2026-12-11 08:30" or "Offline pack incomplete · …".</summary>
    public string BadgeText => $"Offline pack {(IsReady ? "ready" : "incomplete")} · {PreparedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";

    public string Summary => string.Join(Environment.NewLine, Parts.Select(p => p.Text).Concat(Parts.SelectMany(p => p.Problems)));
}

/// <summary>
/// The offline pack (glossary: offline pack, shared block #24, SWS.20): before travelling to a site, Prepare Offline Pack runs every
/// registered <see cref="IOfflinePackProvider"/> for the site so its data and files are on this computer, and keeps the result for
/// this installation (AppSettings key <c>OfflinePack.Site.&lt;site id&gt;</c>, not synced: the files are local). The Site Workspace
/// registers the site's own providers (<see cref="SiteOfflinePackProviders"/>); other areas add theirs with <see cref="Register"/>.
/// </summary>
public static class OfflinePacks
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, IOfflinePackProvider> Registered = new(StringComparer.Ordinal);

    static OfflinePacks()
    {
        SiteOfflinePackProviders.RegisterDefaults();
        Register(new FieldPackOfflinePackProvider());   // RES.17
        Register(new CbtOfflinePackProvider());         // CBT.18
    }

    /// <summary>Adds a provider (or replaces the one with the same key).</summary>
    public static void Register(IOfflinePackProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        lock (Gate) Registered[provider.Key] = provider;
    }

    /// <summary>Removes a provider (tests).</summary>
    public static void Unregister(string key)
    {
        lock (Gate) Registered.Remove(key);
    }

    /// <summary>The providers in run order.</summary>
    public static IReadOnlyList<IOfflinePackProvider> Providers
    {
        get
        {
            lock (Gate) return Registered.Values.OrderBy(p => p.Order).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>
    /// Runs every provider for the scope, one after another; a provider that throws becomes a part with a problem. The result is
    /// kept (<see cref="Last"/>) unless cancelled.
    /// </summary>
    public static async Task<OfflinePackResult> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var parts = new List<OfflinePackPart>();
        foreach (var provider in Providers)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Report(provider.Title);
            try
            {
                parts.Add(await provider.PrepareAsync(scope, progress, cancel).ConfigureAwait(false));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogService.Warn($"Offline pack: {provider.Title} could not be prepared", e);
                parts.Add(OfflinePackPart.Failed(provider, $"{provider.Title} could not be prepared."));
            }
        }

        var result = new OfflinePackResult(scope.SiteId, DateTime.Now, parts);
        Save(result);
        return result;
    }

    private static string Key(int siteId) => $"OfflinePack.Site.{siteId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>"yyyy-MM-ddTHH:mm:ss|ready|summary": enough to show the header badge again.</summary>
    internal static string Encode(OfflinePackResult result) =>
        $"{result.PreparedAt.ToString("s", CultureInfo.InvariantCulture)}|{(result.IsReady ? 1 : 0)}|{result.Summary.Replace("|", "/")}";

    internal static (DateTime PreparedAt, bool IsReady, string Summary)? Decode(string? text)
    {
        var parts = text?.Split('|', 3);
        if (parts is not { Length: 3 } || !DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        return (at, parts[1] == "1", parts[2]);
    }

    private static void Save(OfflinePackResult result)
    {
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, Key(result.SiteId), Encode(result));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the offline pack's state.", e);
        }
    }

    /// <summary>The site's last prepared pack on this computer, or null.</summary>
    public static (DateTime PreparedAt, bool IsReady, string Summary)? Last(int siteId)
    {
        try
        {
            return Decode(AppSettings.Get(Key(siteId)));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the offline pack's state.", e);
            return null;
        }
    }
}
