using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The photos of a page's site cards (Equipment, Shielding): decodes each distinct stored path once, in the background
/// (<see cref="PhotoLoader"/>), and hands the bitmap to <c>apply</c> when it arrives; the card shows its placeholder until then.
/// A card that goes away (filtered out, site changed) has its decode cancelled, so it does not stay queued.
/// </summary>
internal sealed class CardPhotoLoads
{
    private readonly int _width;
    private readonly Action<int, Bitmap> _apply;

    /// <summary>Decoded photos by stored path; null while loading, or when the photo is missing or does not decode.</summary>
    private readonly Dictionary<string, Bitmap?> _photos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Photos still being decoded, by stored path.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _loads = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="width">Width the photos are decoded to.</param>
    /// <param name="apply">Puts the arrived bitmap on the card of the site id (called on the UI thread).</param>
    public CardPhotoLoads(int width, Action<int, Bitmap> apply)
    {
        _width = width;
        _apply = apply;
    }

    /// <summary>The photo already decoded for the stored path, or null (not loaded yet, missing or undecodable).</summary>
    public Bitmap? Cached(string? path) => path is { Length: > 0 } && _photos.TryGetValue(path, out var photo) ? photo : null;

    /// <summary>
    /// Starts the decode of every shown card's photo that has not been requested, and cancels (and forgets, so a later
    /// <see cref="Load"/> asks again) the pending decodes of photos no card shows any more.
    /// </summary>
    public void Load(IEnumerable<(int SiteId, string? Path)> cards)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var starts = new List<(int SiteId, string Path)>();
        foreach (var (siteId, path) in cards)
        {
            if (path is not { Length: > 0 }) continue;
            wanted.Add(path);
            if (!_photos.ContainsKey(path)) starts.Add((siteId, path));
        }

        foreach (var (stalePath, cancel) in _loads.Where(l => !wanted.Contains(l.Key)).ToList())
        {
            cancel.Cancel();
            _loads.Remove(stalePath);
            _photos.Remove(stalePath);
        }

        foreach (var (siteId, path) in starts)
            if (_photos.TryAdd(path, null)) _ = LoadAsync(siteId, path);
    }

    private async Task LoadAsync(int siteId, string path)
    {
        var cancel = new CancellationTokenSource();
        _loads[path] = cancel;   // loading: not started twice
        var photo = await PhotoLoader.LoadAsync(path, _width, cancel.Token);
        if (cancel.IsCancellationRequested) return;
        _loads.Remove(path);
        _photos[path] = photo;
        if (photo is not null) _apply(siteId, photo);
    }
}
