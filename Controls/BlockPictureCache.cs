using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.Controls;

/// <summary>
/// The block pictures of the report designer (D288), drawn by <see cref="BlockPictures"/> off the UI thread, two at a time, and kept
/// by key (the block, the page settings, the sample data, the region and the size): a block that did not change is never drawn again.
/// <see cref="Changed"/> is raised on the UI thread when a picture is ready. The oldest pictures are dropped past
/// <see cref="Capacity"/>.
/// </summary>
internal sealed class BlockPictureCache
{
    /// <summary>A drawn picture (or why it failed): the bitmap and the block's size in points.</summary>
    internal sealed record Entry(Bitmap? Image, double WidthPoints, double HeightPoints, string? Error);

    /// <summary>The cache the canvas and the palette share.</summary>
    internal static BlockPictureCache Shared { get; } = new();

    /// <summary>How many pictures are kept.</summary>
    internal const int Capacity = 600;

    private readonly Dictionary<string, LinkedListNode<(string Key, Entry Entry)>> _done = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, Entry Entry)> _order = new();
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(2);

    /// <summary>
    /// Draws pictures on the calling thread instead of the thread pool (the headless UI tests, where a background draw would finish
    /// after the test). Off in the app.
    /// </summary>
    internal static bool Synchronous { get; set; }

    /// <summary>Raised on the UI thread after a picture is ready.</summary>
    internal event Action? Changed;

    /// <summary>The picture with this key, or null when it is not drawn yet.</summary>
    internal Entry? Get(string key)
    {
        if (!_done.TryGetValue(key, out var node)) return null;
        _order.Remove(node);
        _order.AddFirst(node);
        return node.Value.Entry;
    }

    /// <summary>The picture with this key; null while it is drawn (<paramref name="draw"/> runs once per key, off the UI thread).</summary>
    internal Entry? GetOrRequest(string key, Func<BlockPicture> draw)
    {
        if (Get(key) is { } entry) return entry;
        if (!_pending.Add(key)) return null;
        if (Synchronous)
        {
            Store(key, Run(draw));
            _pending.Remove(key);
            return Get(key);
        }

        _ = Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            (BlockPicture? Picture, string? Error) result;
            try { result = Run(draw); }
            finally { _gate.Release(); }
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _pending.Remove(key);
                Store(key, result);
                Changed?.Invoke();
            });
        });
        return null;
    }

    private static (BlockPicture? Picture, string? Error) Run(Func<BlockPicture> draw)
    {
        try { return (draw(), null); }
        catch (Exception ex)
        {
            LogService.Warn("A block picture of the report designer could not be drawn.", ex);
            var first = ex.Message.Split('\n', '\r')[0].Trim();
            return (null, first.Length > 160 ? first[..160] + "..." : first);
        }
    }

    private void Store(string key, (BlockPicture? Picture, string? Error) result)
    {
        Entry entry;
        if (result.Picture is { } picture)
        {
            try
            {
                using var stream = new MemoryStream(picture.Png);
                entry = new Entry(new Bitmap(stream), picture.WidthPoints, picture.HeightPoints, null);
            }
            catch (Exception ex)
            {
                entry = new Entry(null, picture.WidthPoints, 0, ex.Message);
            }
        }
        else
        {
            entry = new Entry(null, 0, 0, result.Error ?? "The block could not be drawn.");
        }

        if (_done.TryGetValue(key, out var old))
        {
            _order.Remove(old);
            _done.Remove(key);
        }
        _done[key] = _order.AddFirst((key, entry));
        while (_done.Count > Capacity && _order.Last is { } last)
        {
            _order.RemoveLast();
            _done.Remove(last.Value.Key);
        }
    }

    /// <summary>
    /// The key of a block picture: the sample data's key, the block (with its children), the page and style settings, the region, the
    /// size in points (whole points), the client copy flag and the resolution.
    /// </summary>
    internal static string KeyOf(string sampleKey, ReportBlock block, ReportLayout layout, ReportRenderer.PictureRegion region,
        double widthPoints, double? heightPoints, bool clientCopy, double dpi)
    {
        var wrapper = new ReportLayout { Page = layout.Page, Styles = layout.Styles };
        wrapper.Body.Add(block);
        var hash = LayoutJson.ComputeHash(LayoutJson.Canonical(wrapper));
        static string N(double d) => Math.Round(d).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return string.Join('|', sampleKey, hash, region.ToString(), N(widthPoints), heightPoints is { } h ? N(h) : "auto",
            clientCopy ? "client" : "internal", N(dpi));
    }
}
