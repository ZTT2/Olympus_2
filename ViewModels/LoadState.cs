using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// A view model's loads: whether one is running, the message of the last one that failed, and Retry. A failed load
/// keeps the data already shown (apply is not called), logs the error and sets <see cref="Error"/>, so a failure no
/// longer looks like an empty list. Pages show it with <c>LoadErrorBanner</c>.
/// </summary>
public sealed partial class LoadState : ObservableObject
{
    private readonly Dictionary<string, int> _versions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Message, Func<Task> Rerun)> _failed = new(StringComparer.Ordinal);
    private readonly List<string> _failedOrder = new(); // the keys in _failed, oldest failure first
    private int _running;
    private bool _isLoading;
    private string? _error;

    public LoadState()
    {
        RetryCommand = new AsyncRelayCommand(RetryAsync);
    }

    /// <summary>True while any load is running.</summary>
    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    /// <summary>What to tell the user about a failed load; null when none has failed.</summary>
    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => Error is not null;

    /// <summary>Re-runs every load whose last attempt failed, with the same read and apply.</summary>
    public IAsyncRelayCommand RetryCommand { get; }

    /// <summary>
    /// Reads through <see cref="Loader.Read{T}"/> and passes the result to <paramref name="apply"/> on the calling
    /// thread. <paramref name="what"/> is a noun phrase ("test sessions"); a newer load with the same
    /// <paramref name="what"/> supersedes an older one, whose result is dropped. Never throws. Inline (the default),
    /// it has finished when it returns. Retry runs the same two lambdas again later, so they may capture what the load
    /// is for (an id) but must read anything that can change meanwhile (the selection to restore, today's date) when
    /// they run.
    /// </summary>
    public Task Run<T>(string what, Func<T> read, Action<T> apply)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(apply);
        return RunAsync(what, read, apply, Loader.Read, Run);
    }

    /// <summary>
    /// <see cref="Run{T}"/> with the read on the thread pool (<see cref="Loader.Heavy{T}"/>; inline in the test run) and
    /// <paramref name="apply"/> back on the calling thread: for a read that should not hold the UI thread, such as a tab's
    /// content read the first time the tab opens (<see cref="LazyTab{T}"/>). The read must not touch view-model state.
    /// </summary>
    public Task RunHeavy<T>(string what, Func<T> read, Action<T> apply)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(apply);
        return RunAsync(what, read, apply, Loader.Heavy, RunHeavy);
    }

    /// <summary>
    /// Drops the load of <paramref name="what"/> because it no longer applies (what it was for is no longer
    /// selected): a running one is superseded, and a failed one is no longer shown or retried.
    /// </summary>
    public void Forget(string what)
    {
        ArgumentNullException.ThrowIfNull(what);
        if (_versions.TryGetValue(what, out var last)) _versions[what] = last + 1;
        Succeed(what);
    }

    private async Task RunAsync<T>(string what, Func<T> read, Action<T> apply, Func<Func<T>, Task<T>> reader,
        Func<string, Func<T>, Action<T>, Task> rerun)
    {
        var version = _versions.TryGetValue(what, out var last) ? last + 1 : 1;
        _versions[what] = version;
        _running++;
        IsLoading = true;
        try
        {
            T value;
            try
            {
                // Awaiting on the calling thread's context brings the result back to it (the UI thread) before apply.
                value = await reader(read);
            }
            catch (Exception e)
            {
                if (IsCurrent(what, version)) Fail(what, e, () => rerun(what, read, apply));
                return;
            }

            if (!IsCurrent(what, version)) return;
            try
            {
                apply(value);
                Succeed(what);
            }
            catch (Exception e)
            {
                Fail(what, e, () => rerun(what, read, apply));
            }
        }
        finally
        {
            _running--;
            IsLoading = _running > 0;
        }
    }

    private bool IsCurrent(string what, int version) => _versions.TryGetValue(what, out var current) && current == version;

    private void Fail(string what, Exception e, Func<Task> rerun)
    {
        LogService.Error($"Could not load {what}", e);
        var message = UserMessages.For(e, $"Could not load {what}.");
        _failed[what] = (message, rerun);
        _failedOrder.Remove(what);
        _failedOrder.Add(what);
        Error = message;
    }

    private void Succeed(string what)
    {
        if (!_failed.Remove(what)) return;
        _failedOrder.Remove(what);
        Error = _failedOrder.Count == 0 ? null : _failed[_failedOrder[^1]].Message;
    }

    private async Task RetryAsync()
    {
        // One at a time, oldest failure first. A rerun can reload what hangs off it (a list reloads its details), so a
        // later failure is retried only if it is still the same failed load when its turn comes.
        var failures = _failedOrder.Select(what => (What: what, _failed[what].Rerun)).ToList();
        foreach (var (what, rerun) in failures)
        {
            if (_failed.TryGetValue(what, out var current) && ReferenceEquals(current.Rerun, rerun)) await rerun();
        }
    }
}
