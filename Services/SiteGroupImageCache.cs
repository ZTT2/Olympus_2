using System;
using System.Collections.Generic;
using System.Data.Common;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services;

/// <summary>
/// The decoded pictures of the site groups (D378), each decoded once until the group gets another one, which releases the old one. Which
/// groups have a picture is read once, and again after a change here or from sync. A row that came from another computer is checked before it is
/// decoded; a broken picture counts as none, so the group shows its normal look. UI thread only.
/// </summary>
public static class SiteGroupImageCache
{
    private sealed record Entry(SiteGroupImageStamp Stamp, Bitmap? Picture);

    private static readonly Dictionary<string, Entry> Decoded = new(StringComparer.Ordinal);
    private static IReadOnlyDictionary<string, SiteGroupImageStamp>? _stamps;

    /// <summary>The database and the account that the cache was filled for: another one reads again.</summary>
    private static (string Database, User? Account) _for;

    /// <summary>Another picture may show now. Raised on the UI thread.</summary>
    public static event Action? Changed;

    /// <summary>How many pictures were decoded (tests).</summary>
    internal static int Decodes { get; private set; }

    static SiteGroupImageCache()
    {
        SiteGroupImages.Changed += () => OnUiThread(Reload);
        AppSyncNotifier.Changed += (tables, _) =>
        {
            foreach (var table in tables)
                if (table is SiteGroupImageRules.Table or "HealthSystems")
                {
                    OnUiThread(Reload);
                    return;
                }
        };
    }

    private static void OnUiThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    /// <summary>The picture of the group with this <see cref="HealthSystemNode.Key"/>; null when it has none that can be shown.</summary>
    public static Bitmap? Of(string? key)
    {
        if (string.IsNullOrEmpty(key) || !Stamps().TryGetValue(key, out var stamp)) return null;
        if (Decoded.TryGetValue(key, out var held) && held.Stamp == stamp) return held.Picture;
        var picture = Decode(stamp, out var gone);
        if (gone)
        {
            _stamps = null;   // sync put another row in its place
            if (!Stamps().TryGetValue(key, out stamp)) return null;
            picture = Decode(stamp, out _);
        }

        Decoded[key] = new Entry(stamp, picture);
        return picture;
    }

    /// <summary>A group has a picture, so a list keeps its place in every line and the names stay in one column.</summary>
    public static bool HasAny => Stamps().Count > 0;

    public static bool Has(string? key) => key is not null && Stamps().ContainsKey(key);

    private static IReadOnlyDictionary<string, SiteGroupImageStamp> Stamps()
    {
        var current = (GlobalConfig.ConnectionString, GlobalConfig.currentUser);
        if (_stamps is { } stamps && _for == current) return stamps;
        if (_for != current) Decoded.Clear();   // not disposed: a page of the account before may still be on screen
        _for = current;
        try
        {
            return _stamps = SiteGroupImages.Stamps();
        }
        catch (DbException ex)
        {
            LogService.Warn("Could not read which site groups have a picture.", ex);
            return _stamps = new Dictionary<string, SiteGroupImageStamp>();
        }
    }

    private static Bitmap? Decode(SiteGroupImageStamp stamp, out bool gone)
    {
        gone = false;
        try
        {
            var png = SiteGroupImages.Read(stamp.RowId);
            gone = png is null;
            if (png is null || SiteGroupImageRules.Problem(png) is not null) return null;
            Decodes++;
            return ImageService.TryDecode(png);
        }
        catch (DbException ex)
        {
            LogService.Warn("Could not read the picture of a site group.", ex);
            return null;
        }
    }

    /// <summary>Reads again which groups have a picture. The controls take the new ones first, then the old ones are released.</summary>
    private static void Reload()
    {
        var old = new Dictionary<string, Entry>(Decoded, StringComparer.Ordinal);
        _stamps = null;
        var now = Stamps();
        foreach (var (key, entry) in old)
            if (!now.TryGetValue(key, out var stamp) || stamp != entry.Stamp) Decoded.Remove(key);
        Changed?.Invoke();
        foreach (var (key, entry) in old)
            if (!Decoded.TryGetValue(key, out var held) || !ReferenceEquals(held.Picture, entry.Picture)) entry.Picture?.Dispose();
    }
}
