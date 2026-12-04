namespace Olympus.Simulation.Compute;

/// <summary>
/// Where the operator calls of one pipeline stage ran, for the stage's fingerprint. The stage opens a log (<see cref="Begin"/>) around its
/// work; a GPU twin records each call it makes (<see cref="Record"/>: on the GPU, or on its CPU twin after a fallback); the stage then
/// reads only the calls made inside its own log (<see cref="Ran"/>), so it never picks up a call of another stage, another job or an
/// earlier run. The log flows with the execution context, so calls made on worker threads the stage starts are recorded too.
/// </summary>
public sealed class ComputeCallLog : IDisposable
{
    private static readonly AsyncLocal<ComputeCallLog?> CurrentLog = new();

    private readonly ComputeCallLog? _outer;
    private readonly Dictionary<IComputeOperator, (ComputeBackend Backend, string Api, bool ByDesign)> _calls = new(ReferenceEqualityComparer.Instance);
    private readonly Lock _gate = new();

    private ComputeCallLog(ComputeCallLog? outer) => _outer = outer;

    /// <summary>Opens a log for the current execution context (and the threads it starts); dispose it to close it.</summary>
    public static ComputeCallLog Begin()
    {
        var log = new ComputeCallLog(CurrentLog.Value);
        CurrentLog.Value = log;
        return log;
    }

    /// <summary>
    /// Records that <paramref name="op"/> made a call that ran on <paramref name="backend"/> with <paramref name="api"/>, in the open log (if
    /// any). A CPU call wins over GPU calls of the same operator: a stage that fell back once is fingerprinted as CPU.
    /// </summary>
    public static void Record(IComputeOperator op, ComputeBackend backend, string api)
    {
        ArgumentNullException.ThrowIfNull(op);
        ArgumentNullException.ThrowIfNull(api);
        if (CurrentLog.Value is not { } log) return;
        lock (log._gate)
        {
            if (log._calls.TryGetValue(op, out var seen) && seen.Backend == ComputeBackend.Cpu && !seen.ByDesign) return;
            log._calls[op] = (backend, api, false);
        }
    }

    /// <summary>
    /// Records that <paramref name="op"/> made a call that runs on the CPU by design (a GPU twin's kernel tables), not a fallback: it is
    /// what the stage reads only when the operator made no other call in the log; any other call replaces it.
    /// </summary>
    public static void RecordByDesign(IComputeOperator op, string api)
    {
        ArgumentNullException.ThrowIfNull(op);
        ArgumentNullException.ThrowIfNull(api);
        if (CurrentLog.Value is not { } log) return;
        lock (log._gate) log._calls.TryAdd(op, (ComputeBackend.Cpu, api, true));
    }

    /// <summary>Where <paramref name="op"/>'s calls inside this log ran (CPU if any fell back), or null when it made none or does not record them.</summary>
    public (ComputeBackend Backend, string Api)? Ran(IComputeOperator op)
    {
        ArgumentNullException.ThrowIfNull(op);
        lock (_gate) return _calls.TryGetValue(op, out var call) ? (call.Backend, call.Api) : null;
    }

    /// <summary>
    /// Records every call of this log in the open log (if any), as <see cref="Record"/> and <see cref="RecordByDesign"/> did here: a stage
    /// whose work was started ahead of it on another thread (the scatter beside the primary, D222) takes over that work's calls.
    /// </summary>
    public void ReplayInCurrent()
    {
        KeyValuePair<IComputeOperator, (ComputeBackend Backend, string Api, bool ByDesign)>[] calls;
        lock (_gate) calls = [.. _calls];
        foreach ((IComputeOperator op, (ComputeBackend backend, string api, bool byDesign)) in calls)
        {
            if (byDesign) RecordByDesign(op, api);
            else Record(op, backend, api);
        }
    }

    /// <summary>Closes the log and restores the one it was opened in.</summary>
    public void Dispose()
    {
        if (ReferenceEquals(CurrentLog.Value, this)) CurrentLog.Value = _outer;
    }
}
