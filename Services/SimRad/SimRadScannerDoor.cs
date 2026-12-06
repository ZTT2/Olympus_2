using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>A Sim Med order waiting at the scanner console (D269): the patient as they were on the table, and where its images go back.</summary>
public sealed class SimRadScannerOrder
{
    private readonly TaskCompletionSource<SimImagingResult?> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal SimRadScannerOrder(SimImagingRequest request, DateTime receivedUtc)
    {
        Request = request;
        ReceivedUtc = receivedUtc;
    }

    public SimImagingRequest Request { get; }
    public DateTime ReceivedUtc { get; }
    internal Task<SimImagingResult?> Done => _done.Task;
    internal bool Finish(SimImagingResult? result) => _done.TrySetResult(result);
}

/// <summary>
/// Sim Med's imaging provider with a door to the Scanner tab (D269). With the door open, a CT order goes to the scanner worklist when the
/// patient is on the table, and its images are the ones the console scans; closed, or for any other modality, Sim Rad makes the images
/// as it always has (<see cref="SimRadImaging"/>). One door for the app, shared by Sim Med and the Scanner tab.
/// </summary>
public sealed class SimRadScannerDoor : ISimImagingProvider, ISimImagingConsole
{
    private static readonly Lazy<SimRadScannerDoor> AppDoor = new(() => new SimRadScannerDoor(SimRadImaging.ForApp));

    private readonly Lazy<ISimImagingProvider> _auto;
    private readonly Func<DateTime> _utcNow;
    private readonly List<SimRadScannerOrder> _waiting = [];
    private readonly object _gate = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SimImagingResult, string> _notes = new();

    /// <summary>A door in front of <paramref name="auto"/> (made when it is first needed).</summary>
    public SimRadScannerDoor(Func<ISimImagingProvider> auto, Func<DateTime>? utcNow = null)
    {
        ArgumentNullException.ThrowIfNull(auto);
        _auto = new Lazy<ISimImagingProvider>(auto);
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>The app's door.</summary>
    public static SimRadScannerDoor App => AppDoor.Value;

    /// <summary>True: Sim Med's CT orders come to the scanner worklist. False (the default): Sim Rad makes them by itself.</summary>
    public bool IsOpen { get; set; }

    /// <summary>How long Sim Med waits for the console's images (D269): long enough to position, plan and scan.</summary>
    public TimeSpan ConsoleTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Raised (on any thread) when an order arrives or leaves the worklist.</summary>
    public event EventHandler? OrdersChanged;

    /// <summary>The orders waiting at the console, oldest first.</summary>
    public IReadOnlyList<SimRadScannerOrder> Waiting
    {
        get { lock (_gate) return _waiting.ToList(); }
    }

    public bool AtConsole(ImagingStudy study) => IsOpen && study is { Modality: "CT" };

    public string? NoteFor(SimImagingResult result) => result is not null && _notes.TryGetValue(result, out var note) ? note : null;

    public Task<SimImagingResult?> MakeImagesAsync(SimImagingRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AtConsole(request.Study)) return _auto.Value.MakeImagesAsync(request, cancellationToken);
        var order = new SimRadScannerOrder(request, _utcNow());
        lock (_gate) _waiting.Add(order);
        OrdersChanged?.Invoke(this, EventArgs.Empty);
        // Sim Med stops waiting after the timeout: the order leaves the worklist then too.
        _ = Task.Delay(ConsoleTimeout, cancellationToken).ContinueWith(_ => Finish(order, null), TaskScheduler.Default);
        return order.Done;
    }

    /// <summary>
    /// Sends the console's images back to Sim Med (null: none) and takes the order off the worklist; <paramref name="note"/> (the scan score,
    /// D270) goes in the run log with them.
    /// </summary>
    public void Finish(SimRadScannerOrder order, SimImagingResult? result, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (result is not null && note is not null) _notes.AddOrUpdate(result, note);
        bool removed;
        lock (_gate) removed = _waiting.Remove(order);
        order.Finish(result);
        if (removed) OrdersChanged?.Invoke(this, EventArgs.Empty);
    }
}
