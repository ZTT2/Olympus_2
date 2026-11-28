using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The photo decodes of a page's site cards (<see cref="SitePickerCards"/>): starts a background decode
/// (<see cref="PhotoLoader"/>) for each shown card that has no photo yet, and hands the bitmap to <c>apply</c> when it
/// arrives; the card shows its placeholder until then. A card that goes away (filtered out, site changed) has its decode
/// cancelled, so it does not stay queued. The bitmaps themselves are only in <see cref="PhotoLoader"/>'s cache, whose key
/// includes the file's time and size: a photo overwritten on disk is decoded again.
/// </summary>
internal sealed class CardPhotoLoads
{
    private readonly int _width;
    private readonly Action<string, Bitmap> _apply;

    /// <summary>Photos still being decoded, by stored path.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _loads = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="width">Width the photos are decoded to.</param>
    /// <param name="apply">Puts the arrived bitmap on the cards of the stored path (called on the UI thread).</param>
    public CardPhotoLoads(int width, Action<string, Bitmap> apply)
    {
        _width = width;
        _apply = apply;
    }

    /// <summary>The photo of the stored path as it is on disk now, when already decoded; else null (<see cref="PhotoLoader.TryGetCached"/>).</summary>
    public Bitmap? Cached(string? path) => PhotoLoader.TryGetCached(path, _width);

    /// <summary>
    /// Starts the decode of every shown card's photo that the card does not have yet and that is not already being
    /// decoded, and cancels (and forgets, so a later <see cref="Load"/> asks again) the decodes of photos no card shows any more.
    /// </summary>
    public void Load(IEnumerable<(string? Path, bool HasPhoto)> cards)
    {
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var starts = new List<string>();
        foreach (var (path, hasPhoto) in cards)
        {
            if (path is not { Length: > 0 }) continue;
            wanted.Add(path);
            if (!hasPhoto) starts.Add(path);
        }

        foreach (var (stalePath, cancel) in _loads.Where(l => !wanted.Contains(l.Key)).ToList())
        {
            cancel.Cancel();
            _loads.Remove(stalePath);
        }

        foreach (var path in starts)
            if (!_loads.ContainsKey(path)) _ = LoadAsync(path);
    }

    private async Task LoadAsync(string path)
    {
        var cancel = new CancellationTokenSource();
        _loads[path] = cancel;   // loading: not started twice
        var photo = await PhotoLoader.LoadAsync(path, _width, cancel.Token);
        if (cancel.IsCancellationRequested) return;
        _loads.Remove(path);
        if (photo is not null) _apply(path, photo);
    }
}
