using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using FellowOakDicom.Network;

namespace Olympus_2.Services.Dicom;

/// <summary>Where the DICOM listener stands.</summary>
public enum DicomListenerState
{
    /// <summary>Not listening: turned off in Settings (the port is not bound).</summary>
    Off,

    /// <summary>Bound to its port and accepting images.</summary>
    Listening,

    /// <summary>Turned on, but the port could not be bound (in use, not allowed); <see cref="DicomListener.StatusText"/> says why.</summary>
    Failed,
}

/// <summary>One image the listener stored.</summary>
/// <param name="FilePath">The stored file: <c>&lt;import folder&gt;/&lt;series UID&gt;/&lt;SOP instance UID&gt;.dcm</c>.</param>
/// <param name="SeriesInstanceUid">The image's Series Instance UID (empty when the sender left it out).</param>
/// <param name="SeriesFolder">The folder the series' images are written to.</param>
/// <param name="CallingAeTitle">The sender's AE title.</param>
public sealed record DicomInstanceReceived(string FilePath, string SeriesInstanceUid, string SeriesFolder, string CallingAeTitle);

/// <summary>A series that received no new image for <see cref="DicomListener.DefaultSettleDelay"/>: it can be imported as a whole.</summary>
/// <param name="SeriesFolder">The folder holding the series' images.</param>
/// <param name="SeriesInstanceUid">The Series Instance UID.</param>
/// <param name="InstanceCount">The images received for it since it last settled.</param>
public sealed record DicomSeriesSettled(string SeriesFolder, string SeriesInstanceUid, int InstanceCount);

/// <summary>
/// The DICOM listener (idea DCM.19; a C-STORE SCP that also answers C-ECHO): lets a CT scanner or PACS send a phantom series straight
/// to Olympus. Off by default; the port is bound only while it is on. An association is accepted only when its called AE title is the
/// configured one (exact, after trimming), and only image storage SOP classes and Verification are accepted. Each image is written to
/// <c>&lt;import folder&gt;/&lt;SeriesInstanceUID&gt;/&lt;SOPInstanceUID&gt;.dcm</c> through a temporary file in the import folder's
/// <see cref="IncomingFolderName"/> folder, then moved into place, so a reader never sees half a file. <see cref="InstanceReceived"/>
/// is raised for each image and <see cref="SeriesSettled"/> once a series has had no new image for <see cref="SettleDelay"/>.
/// Thread-safe; events are raised on the network threads. <see cref="Shared"/> is the app's listener (started at start-up when its
/// settings say so, stopped on exit); tests make their own.
/// </summary>
public sealed partial class DicomListener : IDisposable
{
    /// <summary>The folder (inside the import folder) where images are written before they are moved into their series folder.</summary>
    public const string IncomingFolderName = ".incoming";

    /// <summary>How long a series must go without a new image before <see cref="SeriesSettled"/> is raised.</summary>
    public static readonly TimeSpan DefaultSettleDelay = TimeSpan.FromSeconds(3);

    /// <summary>How long <see cref="Apply"/> waits for the port to be bound before it reports a failure.</summary>
    private static readonly TimeSpan BindTimeout = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private IDicomServer? _server;
    private DicomListenerSettings _settings = DicomListenerSettings.Default;
    private DicomListenerState _state = DicomListenerState.Off;
    private string _statusText = OffStatus;
    private int _instancesReceived, _instancesFailed, _associationsRejected;
    private DateTime? _lastReceivedAt;

    internal const string OffStatus = "Off";

    /// <summary>The app's listener.</summary>
    public static DicomListener Shared { get; } = new() { ClinicalMonitor = ClinicalNoiseMonitor.Shared };

    /// <summary>How long a series must be quiet before it settles (tests shorten it).</summary>
    public TimeSpan SettleDelay { get; set; } = DefaultSettleDelay;

    /// <summary>Raised (on any thread) when <see cref="State"/>, <see cref="StatusText"/> or the counters change.</summary>
    public event Action? StateChanged;

    /// <summary>Raised (on a network thread) after an image is stored in its series folder.</summary>
    public event Action<DicomInstanceReceived>? InstanceReceived;

    /// <summary>Raised (on a timer thread) when a series has had no new image for <see cref="SettleDelay"/>, or when the listener stops.</summary>
    public event Action<DicomSeriesSettled>? SeriesSettled;

    /// <summary>Off, Listening or Failed.</summary>
    public DicomListenerState State
    {
        get { lock (_gate) return _state; }
    }

    /// <summary>"Listening on port 11112 as OLYMPUS", "Off" or "Could not listen on port 11112: &lt;reason&gt;".</summary>
    public string StatusText
    {
        get { lock (_gate) return _statusText; }
    }

    /// <summary>The settings last applied.</summary>
    public DicomListenerSettings Settings
    {
        get { lock (_gate) return _settings; }
    }

    /// <summary>The folder received images are written to (one subfolder per series), from the settings last applied.</summary>
    public string ImportFolder
    {
        get { lock (_gate) return _settings.ImportFolderPath; }
    }

    /// <summary>Images stored since the app started.</summary>
    public int InstancesReceived => Volatile.Read(ref _instancesReceived);

    /// <summary>Images that arrived but could not be stored.</summary>
    public int InstancesFailed => Volatile.Read(ref _instancesFailed);

    /// <summary>Associations refused because their called AE title was not this listener's.</summary>
    public int AssociationsRejected => Volatile.Read(ref _associationsRejected);

    /// <summary>When the last image was stored (local time), or null.</summary>
    public DateTime? LastReceivedAt
    {
        get { lock (_gate) return _lastReceivedAt; }
    }

    /// <summary>
    /// Applies <paramref name="settings"/>: stops the listener, then starts it again when the settings are enabled (so a changed port,
    /// AE title or folder takes effect). Returns the new state. Settings with a <see cref="DicomListenerSettings.Problem"/> leave it off.
    /// </summary>
    public DicomListenerState Apply(DicomListenerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            StopLocked();
            _settings = settings;
            if (!settings.Enabled) SetStateLocked(DicomListenerState.Off, OffStatus);
            else if (settings.Problem is { } problem) SetStateLocked(DicomListenerState.Failed, $"Could not listen on port {settings.Port}: {problem}");
            else StartLocked(settings);
        }
        FlushSettling();
        RaiseStateChanged();
        return State;
    }

    /// <summary>Stops listening and frees the port; series still waiting to settle settle now.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            StopLocked();
            SetStateLocked(DicomListenerState.Off, OffStatus);
        }
        FlushSettling();
        ClinicalMonitor?.Flush();
        RaiseStateChanged();
    }

    public void Dispose() => Stop();

    /// <summary>Start-up: applies this computer's stored settings to <see cref="Shared"/> (nothing is bound while they are off). Never throws.</summary>
    public static void StartAtStartup()
    {
        try
        {
            var settings = DicomListenerSettings.Load();
            if (settings.Enabled) Shared.Apply(settings);
            else lock (Shared._gate) Shared._settings = settings;
        }
        catch (Exception e)
        {
            LogService.Error("The DICOM listener did not start", e);
        }
    }

    /// <summary>True when <paramref name="calledAe"/> is this listener's AE title (exact, after trimming both).</summary>
    internal bool AcceptsCalledAe(string? calledAe)
    {
        string configured;
        lock (_gate) configured = _settings.TrimmedAeTitle;
        return string.Equals((calledAe ?? string.Empty).Trim(), configured, StringComparison.Ordinal) || IsClinicalAe(calledAe);
    }

    /// <summary>True when <paramref name="calledAe"/> is the clinical AE title and a <see cref="ClinicalMonitor"/> is attached (B4.06).</summary>
    internal bool IsClinicalAe(string? calledAe)
    {
        string? clinical;
        lock (_gate) clinical = _settings.TrimmedClinicalAeTitle;
        return clinical is not null && ClinicalMonitor is not null
               && string.Equals((calledAe ?? string.Empty).Trim(), clinical, StringComparison.Ordinal);
    }

    /// <summary>
    /// Measures the noise of images sent to the clinical AE title (phantomless QA, B4.06); null turns the clinical AE title off.
    /// <see cref="Shared"/> uses <see cref="ClinicalNoiseMonitor.Shared"/>.
    /// </summary>
    public ClinicalNoiseMonitor? ClinicalMonitor { get; set; }

    internal void CountRejected(string? callingAe, string? calledAe)
    {
        Interlocked.Increment(ref _associationsRejected);
        LogService.Warn($"DICOM listener: refused an association from {callingAe?.Trim()} that called {calledAe?.Trim()}");
        RaiseStateChanged();
    }

    private void StartLocked(DicomListenerSettings settings)
    {
        DicomSetup.EnsureInitialised();
        IDicomServer? server = null;
        Exception? failure = null;
        try
        {
            server = DicomServerFactory.Create<DicomListenerService>(settings.Port, userState: this);
            var clock = Stopwatch.StartNew();
            while (!server.IsListening && server.Exception is null && clock.Elapsed < BindTimeout) Thread.Sleep(10);
            if (!server.IsListening) failure = server.Exception ?? new TimeoutException("the port was not opened in time.");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            failure = e;
        }

        if (failure is not null)
        {
            server?.Dispose();
            var reason = Reason(failure);
            LogService.Warn($"DICOM listener could not listen on port {settings.Port}", failure);
            SetStateLocked(DicomListenerState.Failed, $"Could not listen on port {settings.Port}: {reason}");
            return;
        }
        _server = server;
        LogService.Info($"DICOM listener: listening on port {settings.Port} as {settings.TrimmedAeTitle}, writing to {settings.ImportFolderPath}");
        SetStateLocked(DicomListenerState.Listening, $"Listening on port {settings.Port} as {settings.TrimmedAeTitle}");
    }

    private void StopLocked()
    {
        if (_server is not { } server) return;
        _server = null;
        try
        {
            server.Stop();
            // fo-dicom closes its socket on its listening task: wait (briefly) so the port is free when Stop returns.
            var clock = Stopwatch.StartNew();
            while (server.IsListening && clock.Elapsed < BindTimeout) Thread.Sleep(10);
            server.Dispose();
            LogService.Info("DICOM listener: stopped");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("DICOM listener did not stop cleanly", e);
        }
    }

    private void SetStateLocked(DicomListenerState state, string status)
    {
        _state = state;
        _statusText = status;
    }

    /// <summary>The innermost exception's message, as one sentence without its final full stop doubled.</summary>
    private static string Reason(Exception e)
    {
        var inner = e;
        while (inner.InnerException is not null) inner = inner.InnerException;
        var text = string.IsNullOrWhiteSpace(inner.Message) ? inner.GetType().Name : inner.Message.Trim();
        return text;
    }

    private void RaiseStateChanged() => Raise(StateChanged, h => h());

    /// <summary>Runs every handler, logging (not throwing) a handler's failure so the sender still gets its answer.</summary>
    private static void Raise<T>(T? handlers, Action<T> invoke) where T : Delegate
    {
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                invoke((T)handler);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                LogService.Error("A DICOM listener event handler failed", e);
            }
        }
    }

    /// <summary>The series waiting to settle, by series folder.</summary>
    private readonly Dictionary<string, Settling> _settling = new(StringComparer.OrdinalIgnoreCase);

    private sealed class Settling(string folder, string seriesUid)
    {
        public string Folder { get; } = folder;
        public string SeriesUid { get; } = seriesUid;
        public int Count { get; set; }
        public long LastTicks { get; set; }
        public Timer? Timer { get; set; }
    }
}
