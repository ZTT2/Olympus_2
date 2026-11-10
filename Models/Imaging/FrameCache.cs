using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// Decoded frames of one series, kept within a memory budget around the frame being viewed. Loads run on the
/// thread pool, at most two at a time. A failed load returns null and its reason is kept in
/// <see cref="Failures"/>, so scrolling carries on past a bad slice.
/// </summary>
public sealed class FrameCache : IDisposable
{
    public const long DefaultBudgetBytes = 40L * 1024 * 1024;

    private readonly Func<int, CancellationToken, ImageFrame> _load;
    private readonly long _budget;
    private readonly int _prefetch;
    private readonly object _gate = new();
    private readonly Dictionary<int, ImageFrame> _frames = new();
    private readonly Dictionary<int, Task<ImageFrame?>> _pending = new();
    private readonly ConcurrentDictionary<int, string> _failures = new();
    private readonly SemaphoreSlim _slots = new(2);
    private readonly CancellationTokenSource _life = new();
    private int _current;
    private bool _disposed;

    private readonly Func<int, ImageFrame?>? _ready;

    /// <param name="ready">Frames decoded ahead of viewing by someone else (the preload after an import): asked
    /// first, answered at once, and never counted against this cache's budget.</param>
    public FrameCache(int count, Func<int, CancellationToken, ImageFrame> load, long budgetBytes = DefaultBudgetBytes, int prefetch = 3,
        Func<int, ImageFrame?>? ready = null)
    {
        Count = count;
        _load = load;
        _budget = budgetBytes;
        _prefetch = prefetch;
        _ready = ready;
    }

    public int Count { get; }

    public IReadOnlyDictionary<int, string> Failures => _failures;

    public long CachedBytes
    {
        get { lock (_gate) return _frames.Values.Sum(f => f.SizeBytes); }
    }

    /// <summary>The frame at <paramref name="index"/>, loading it if needed; null when it can't be decoded.</summary>
    public Task<ImageFrame?> GetAsync(int index, CancellationToken ct)
    {
        if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
        lock (_gate)
        {
            _current = index;
            if (_frames.TryGetValue(index, out var cached)) return Task.FromResult<ImageFrame?>(cached);
        }
        if (_ready?.Invoke(index) is { } ready) return Task.FromResult<ImageFrame?>(ready);
        return Start(index).WaitAsync(ct);
    }

    /// <summary>The frame at <paramref name="index"/> if it is already decoded, without loading it.</summary>
    public bool TryGetCached(int index, out ImageFrame frame)
    {
        lock (_gate)
        {
            _current = index;
            if (_frames.TryGetValue(index, out var f)) { frame = f; return true; }
        }
        if (_ready?.Invoke(index) is { } ready) { frame = ready; return true; }
        frame = null!;
        return false;
    }

    /// <summary>Starts loading the frames on either side of <paramref name="around"/>.</summary>
    public void Prefetch(int around)
    {
        for (var d = 1; d <= _prefetch; d++)
        {
            foreach (var i in new[] { around + d, around - d })
            {
                if (i < 0 || i >= Count || _failures.ContainsKey(i) || _ready?.Invoke(i) is not null) continue;
                lock (_gate)
                    if (_frames.ContainsKey(i)) continue;
                _ = Start(i);
            }
        }
    }

    private Task<ImageFrame?> Start(int index)
    {
        lock (_gate)
        {
            if (_disposed) return Task.FromResult<ImageFrame?>(null);
            if (_pending.TryGetValue(index, out var running)) return running;
            var task = LoadAsync(index);
            if (!task.IsCompleted) _pending[index] = task;
            return task;
        }
    }

    private async Task<ImageFrame?> LoadAsync(int index)
    {
        var token = _life.Token;
        try
        {
            await _slots.WaitAsync(token).ConfigureAwait(false);
            try
            {
                // The user has scrolled on: a frame far from the one shown is no longer worth decoding.
                lock (_gate)
                    if (Math.Abs(index - _current) > _prefetch) return null;
                var frame = await Task.Run(() => _load(index, token), token).ConfigureAwait(false);
                lock (_gate)
                {
                    // A load that finishes after Dispose must not keep its frame alive.
                    if (_disposed) return null;
                    _frames[index] = frame;
                    Evict();
                }
                _failures.TryRemove(index, out _);
                return frame;
            }
            finally
            {
                _slots.Release();
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            _failures[index] = e.Message;
            return null;
        }
        finally
        {
            lock (_gate) _pending.Remove(index);
        }
    }

    private void Evict()
    {
        long total = _frames.Values.Sum(f => f.SizeBytes);
        while (total > _budget && _frames.Count > 1)
        {
            var victim = _frames.Keys.Where(k => k != _current).OrderByDescending(k => Math.Abs(k - _current)).First();
            total -= _frames[victim].SizeBytes;
            _frames.Remove(victim);
        }
    }

    public void Dispose()
    {
        Task[] pending;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _frames.Clear();
            pending = _pending.Values.Cast<Task>().ToArray();
        }
        _life.Cancel();
        // Running loads still use the token and the slots: dispose them once those loads have finished.
        Task.WhenAll(pending).ContinueWith(_ =>
        {
            _life.Dispose();
            _slots.Dispose();
        }, TaskScheduler.Default);
    }
}

/// <summary>
/// Runs async work so that only the most recent run counts: starting a new run cancels the previous one, and a
/// superseded run reports <c>IsCurrent = false</c> so its result is ignored.
/// </summary>
public sealed class LatestOnly<T>
{
    private CancellationTokenSource? _cts;
    private int _version;

    /// <summary>Cancels the run in progress and makes it report <c>IsCurrent = false</c>, without starting a new one (the owner has closed).</summary>
    public void Cancel()
    {
        Interlocked.Exchange(ref _cts, null)?.Cancel();
        Interlocked.Increment(ref _version);
    }

    public async Task<(bool IsCurrent, T Value)> Run(Func<CancellationToken, Task<T>> work)
    {
        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _cts, cts);
        previous?.Cancel();
        var version = Interlocked.Increment(ref _version);
        var value = await work(cts.Token).ConfigureAwait(false);
        return (version == Volatile.Read(ref _version), value);
    }
}
