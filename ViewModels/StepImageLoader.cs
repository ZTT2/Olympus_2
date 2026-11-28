using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Loads the step images of a set of walkthrough steps, for the View Suite dialog and the testing walkthrough: the files are read on
/// the thread pool and each picture is made on the UI thread. A step whose file is missing (or whose folder is missing, or that can't
/// be decoded) shows "Image missing"; nothing here throws. A newer load, or <see cref="Cancel"/>, discards a load that is still running.
/// </summary>
internal sealed class StepImageLoader
{
    private readonly LatestOnly<byte[]?[]> _latest = new();
    private int _loadVersion;

    /// <summary>The latest pool read of the step image files (finished when none is running); a pure pool task, so tests may wait on it.</summary>
    public Task PoolRead { get; private set; } = Task.CompletedTask;

    /// <summary>How many times <see cref="LoadAsync"/> was called (for tests).</summary>
    public int Requests { get; private set; }

    /// <summary>How many loads got as far as showing their pictures; a load that a newer one replaced is not counted (for tests).</summary>
    public int Applied { get; private set; }

    /// <summary>Loads the pictures of the <paramref name="steps"/> that have an image, from the store <paramref name="store"/> gives.</summary>
    public async Task LoadAsync(IEnumerable<WalkthroughStepDisplay> steps, Func<ContentImageStore> store)
    {
        Requests++;
        var version = Interlocked.Increment(ref _loadVersion);
        var pending = steps.Where(s => s.HasImage).ToList();
        if (pending.Count == 0) return;

        var source = store();
        var paths = pending.Select(s => s.ImagePath).ToList();
        bool isCurrent;
        byte[]?[] bytes;
        try
        {
            (isCurrent, bytes) = await _latest.Run(ct =>
            {
                var pool = Task.Run(() =>
                {
                    var read = new byte[]?[paths.Count];
                    for (var i = 0; i < paths.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        read[i] = source.ReadBytes(paths[i]);
                    }
                    return read;
                }, ct);
                PoolRead = pool;
                return pool;
            });
        }
        catch (OperationCanceledException)
        {
            return;   // a newer request replaced this one
        }

        // A newer request, or a close, may have come in while the files were being read.
        if (!isCurrent || version != Volatile.Read(ref _loadVersion)) return;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Show(pending, bytes, version);
        else await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Show(pending, bytes, version));
    }

    /// <summary>Discards the result of a load that is still running.</summary>
    public void Cancel()
    {
        Interlocked.Increment(ref _loadVersion);
        _latest.Cancel();
    }

    private void Show(IReadOnlyList<WalkthroughStepDisplay> steps, byte[]?[] bytes, int version)
    {
        if (version != Volatile.Read(ref _loadVersion)) return;
        Applied++;
        for (var i = 0; i < steps.Count; i++) steps[i].ShowImage(PictureOf(bytes[i]));
    }

    /// <summary>The picture in <paramref name="bytes"/>, or null when there are none or Avalonia can't decode them.</summary>
    internal static Bitmap? PictureOf(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            return new Bitmap(new MemoryStream(bytes));
        }
        catch (ArgumentException)
        {
            return null;   // not a picture Avalonia can decode: shown as missing
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
