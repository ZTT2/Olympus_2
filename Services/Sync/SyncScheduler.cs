using System;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Sync;

/// <summary>
/// When the engine runs (design OLY-19 §11.1, D167): one run at a time on the thread pool, after sign-in (<see cref="Start"/>),
/// every <see cref="Interval"/> while signed in, on <see cref="RequestRun"/> (<i>Sync now</i>) and once on exit
/// (<see cref="StopAsync"/>, at most <see cref="ExitBudget"/>). A run that ends offline or with an error waits twice as long
/// each time, up to <see cref="MaxBackOff"/>. Sign-out, a database restore, a change of data folder and exit cancel the run
/// and wait for it (<see cref="CancelAsync"/>, at most <see cref="CancelWait"/>); the engine leaves no partial batch, because
/// each batch is one transaction and an unanswered push is sent again with its id. Times come from the context's
/// <see cref="TimeProvider"/>, so tests move the clock by hand. The factory builds a fresh <see cref="SyncContext"/> for each
/// run, or null while sync is not set up: then nothing runs.
/// </summary>
public sealed class SyncScheduler
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    /// <summary>The wait between runs while a test is watched or shared live (B4.20, <see cref="BeginLive"/>).</summary>
    public static readonly TimeSpan LiveInterval = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan MaxBackOff = TimeSpan.FromHours(1);
    public static readonly TimeSpan CancelWait = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ExitBudget = TimeSpan.FromSeconds(30);

    private readonly Func<SyncContext?> _contextFactory;
    private readonly TimeProvider _time;
    private readonly Func<SyncContext, CancellationToken, Task<SyncRunResult>> _run;
    private readonly SemaphoreSlim _oneRun = new(1, 1);
    private readonly object _gate = new();
    private CancellationTokenSource? _loop;
    private CancellationTokenSource? _current;
    private TaskCompletionSource _wake = NewWake();
    private Task? _loopTask;
    private int _failures;
    private int _live;

    /// <summary>
    /// B4.20: while the returned token lives, the schedule runs every <see cref="LiveInterval"/> instead of <see cref="Interval"/> (a
    /// test being watched or shared live), and a run starts now. A failing run still backs off. Dispose it when the test closes.
    /// </summary>
    public IDisposable BeginLive()
    {
        Interlocked.Increment(ref _live);
        RequestRun();
        return new LiveToken(this);
    }

    /// <summary>How many live tests are open.</summary>
    public int LiveCount => Volatile.Read(ref _live);

    private sealed class LiveToken(SyncScheduler owner) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref owner._live);
        }
    }

    public SyncScheduler(Func<SyncContext?> contextFactory, TimeProvider time,
        Func<SyncContext, CancellationToken, Task<SyncRunResult>>? run = null)
    {
        _contextFactory = contextFactory;
        _time = time;
        _run = run ?? SyncEngine.RunAsync;
    }

    /// <summary>The last run's result (null before the first), for the status indicator (3b).</summary>
    public SyncRunResult? LastResult { get; private set; }

    /// <summary>Raised on the thread pool when a run starts (a context was built), before it does anything; the status indicator shows *Syncing…*.</summary>
    public event Action? RunStarted;

    /// <summary>Raised on the thread pool after each run, cancelled ones included (with <see cref="SyncRunResult.ErrorCode"/> "cancelled").</summary>
    public event Action<SyncRunResult>? RunFinished;

    /// <summary>True while a run is in progress.</summary>
    public bool Running => _oneRun.CurrentCount == 0;

    /// <summary>The wait before the next scheduled run: the interval, doubled after each failed run, at most an hour.</summary>
    public TimeSpan NextDelay
    {
        get
        {
            var delay = Volatile.Read(ref _live) > 0 && _failures == 0 ? LiveInterval : Interval;
            for (var i = 0; i < _failures && delay < MaxBackOff; i++) delay += delay;
            return delay < MaxBackOff ? delay : MaxBackOff;
        }
    }

    /// <summary>Starts the schedule: a run now, then every <see cref="NextDelay"/>. Starting twice does nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_loop is not null) return;
            _loop = new CancellationTokenSource();
            var stop = _loop.Token;
            _loopTask = Task.Run(() => LoopAsync(stop), stop);
        }
    }

    /// <summary><i>Sync now</i>: the loop runs at once instead of waiting.</summary>
    public void RequestRun()
    {
        lock (_gate) _wake.TrySetResult();
    }

    /// <summary>One run now, outside the schedule (the harness, <i>Sync now</i> while stopped); waits for a run already going.</summary>
    public async Task<SyncRunResult?> RunOnceAsync(CancellationToken cancel = default)
    {
        await _oneRun.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (_contextFactory() is not { } context) return null;
            CancellationTokenSource run;
            lock (_gate) run = _current = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            RunStarted?.Invoke();
            SyncRunResult result;
            try
            {
                result = await Task.Run(() => _run(context, run.Token), CancellationToken.None).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                result = new SyncRunResult(0, 0, 0, "Sync was stopped; it carries on at the next run.", "cancelled");
            }
            finally
            {
                lock (_gate) _current = null;
                run.Dispose();
            }

            _failures = result.Succeeded || result.ErrorCode == "cancelled" ? 0 : _failures + 1;
            LastResult = result;
            RunFinished?.Invoke(result);
            return result;
        }
        finally
        {
            _oneRun.Release();
        }
    }

    /// <summary>
    /// Cancels the run in progress, if any, and waits for it to end (at most <see cref="CancelWait"/>). The schedule goes on;
    /// its next run builds a new context (another account, database or folder). True when no run is left going.
    /// </summary>
    public async Task<bool> CancelAsync()
    {
        lock (_gate) _current?.Cancel();
        if (!await _oneRun.WaitAsync(CancelWait).ConfigureAwait(false)) return false;
        _oneRun.Release();
        return true;
    }

    /// <summary>
    /// Stops the schedule (exit, sign-out). With <paramref name="finalRun"/> the run in progress may finish and one more run
    /// pushes the last changes, together at most <see cref="ExitBudget"/>; otherwise the run in progress is cancelled.
    /// </summary>
    public async Task StopAsync(bool finalRun)
    {
        CancellationTokenSource? loop;
        Task? loopTask;
        lock (_gate)
        {
            loop = _loop;
            loopTask = _loopTask;
            _loop = null;
            _loopTask = null;
        }

        loop?.Cancel();
        if (!finalRun)
        {
            await CancelAsync().ConfigureAwait(false);
        }
        else
        {
            using var budget = new CancellationTokenSource(ExitBudget, _time);
            try
            {
                await RunOnceAsync(budget.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The budget ran out while waiting for the run in progress: exit goes on; the outbox keeps the changes.
            }
        }

        if (loopTask is not null)
            try { await loopTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        loop?.Dispose();
    }

    private async Task LoopAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await RunOnceAsync(stop).ConfigureAwait(false);
            Task wake;
            lock (_gate)
            {
                if (_wake.Task.IsCompleted) _wake = NewWake();
                wake = _wake.Task;
            }

            try
            {
                await Task.WhenAny(wake, Task.Delay(NextDelay, _time, stop)).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static TaskCompletionSource NewWake() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
