using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A window of the preview pane: its label, centre and width (HU).</summary>
public sealed record PreviewWindow(string Label, double Centre, double Width)
{
    public override string ToString() => Label;
}

/// <summary>
/// Preview Image and the set-up estimate (step 6.5b). Preview Image runs the Preview recipe of the set-up as shown through the
/// simulation jobs (latest wins; paused while an acquisition uses the CPU) and shows it in the shared preview pane, never in the
/// viewer and never stored; with Auto Preview on (the account's <c>UserSimulationSettings.AutoPreview</c>) it runs again 600 ms
/// after the last change. The estimate gives the acquisition's time, raw data size and compute from the CPU benchmark, and the
/// instant CTDIvol from the simulated unit's CTDI table.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>The wait after the last change before Auto Preview runs Preview Image again (plan §3.4: 600 ms).</summary>
    public static readonly TimeSpan AutoPreviewDelay = TimeSpan.FromMilliseconds(600);

    /// <summary>The preview pane's label: the image is not stored (glossary: Preview Image).</summary>
    public const string PreviewLabel = "Preview — not stored";

    public const string PreviewPausedText = "Paused while the acquisition runs";
    public const string PreviewRunningText = "Making the preview…";
    public const string PreviewEmptyText = "Preview Image shows a fast, approximate slice of the set-up. It is never stored.";
    public const string CtdiCalculatingText = "Calculating the dose of this simulated unit at this kV and bowtie (once, about 15 s)…";
    public const string CtdiUnavailableText = "Not available for this simulated unit";

    /// <summary>False in the tests: a Draft study does not start Preview Image when it opens.</summary>
    internal static bool PreviewOnOpen { get; set; } = true;

    /// <summary>Auto Preview may run a preview after a change (false in the tests by default, T2: a set-up change in a test must not start
    /// a real Preview job another test would see; the Auto Preview test turns it on).</summary>
    internal static bool AutoPreviewAllowed { get; set; } = true;

    /// <summary>The windows of the preview pane (soft tissue first: the usual CT window; then the ACR uniformity and a wide window).</summary>
    public static IReadOnlyList<PreviewWindow> PreviewWindows { get; } =
    [
        new("Soft tissue (W 400 / L 40)", 40, 400), new("Narrow (W 100 / L 0)", 0, 100), new("Wide (W 1000 / L 0)", 0, 1000),
    ];

    private DispatcherTimer? _previewTimer;
    private CtImageVolume? _previewVolume;
    private bool _previewStarted;

    /// <summary>Runs a Preview request (the simulation jobs by default; tests set their own).</summary>
    public Func<SimulatedStudy, CtAcquisitionRequest, Task<CtAcquisitionResult?>> RequestPreview { get; set; } = SimulationJobs.RequestPreview;

    /// <summary>The last Preview Image run (tests await it).</summary>
    public Task PreviewTask { get; private set; } = Task.CompletedTask;

    /// <summary>Auto Preview: Preview Image runs again 600 ms after each change (saved for the account).</summary>
    [ObservableProperty] private bool _isAutoPreview;

    [ObservableProperty] private Bitmap? _previewBitmap;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewStatus))]
    private string? _previewStatus = PreviewEmptyText;

    public bool HasPreviewStatus => !string.IsNullOrEmpty(PreviewStatus);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewImageCommand))]
    private bool _isPreviewRunning;

    [ObservableProperty] private PreviewWindow _selectedPreviewWindow = PreviewWindows[0];

    /// <summary>A Draft study: Preview Image and Auto Preview are shown.</summary>
    public bool IsDraftStudy => !IsMissing && State == SimulatedStudyState.Draft;

    /// <summary>The preview pane is shown while the study has no reconstruction to look at (Draft, Running, Failed, Interrupted).</summary>
    public bool ShowsPreviewPane => !IsMissing && State != SimulatedStudyState.Complete;

    /// <summary>About how long the acquisition takes ("about 3 min").</summary>
    [ObservableProperty] private string _estimateTimeText = string.Empty;

    /// <summary>The raw data's size ("120 MB").</summary>
    [ObservableProperty] private string _estimateRawText = string.Empty;

    /// <summary>Where it runs ("CPU · 16 threads").</summary>
    [ObservableProperty] private string _estimateComputeText = string.Empty;

    /// <summary>The instant CTDIvol ("CTDIvol,32 13.4 mGy"), or why there is none yet.</summary>
    [ObservableProperty] private string _ctdiText = string.Empty;

    private bool CanPreview() => !IsMissing && State == SimulatedStudyState.Draft && HasSetup && !IsPreviewRunning;

    /// <summary>Preview Image (Outline, Ctrl+P): a fast, approximate slice of the set-up as shown, in the preview pane, never stored.</summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private Task PreviewImage() => PreviewTask = RunPreviewAsync();

    partial void OnIsAutoPreviewChanged(bool value)
    {
        if (_settings.AutoPreview == value) return;
        _settings = _settings with { AutoPreview = value };
        var saved = _settings;
        Try("Auto Preview", () => UserSimulationSettingsManager.Save(saved));
    }

    partial void OnSelectedPreviewWindowChanged(PreviewWindow value) => _ = RenderPreviewAsync();

    /// <summary>After a change: with Auto Preview on, Preview Image runs once nothing has changed for <see cref="AutoPreviewDelay"/>.</summary>
    private void SchedulePreview()
    {
        if (!IsAutoPreview || !AutoPreviewAllowed || _disposed) return;
        if (_previewTimer is null)
        {
            _previewTimer = new DispatcherTimer { Interval = AutoPreviewDelay };
            _previewTimer.Tick += (_, _) =>
            {
                _previewTimer?.Stop();
                if (CanPreview()) PreviewTask = RunPreviewAsync();
            };
        }
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    /// <summary>The first read of a Draft: Preview Image starts at once when Auto Preview is on (plan §3.8).</summary>
    private void PreviewOnFirstRead()
    {
        if (_previewStarted || !PreviewOnOpen || !IsAutoPreview || !CanPreview()) return;
        _previewStarted = true;
        PreviewTask = RunPreviewAsync();
    }

    private async Task RunPreviewAsync()
    {
        if (_stored is not { } stored || Setup.Current() is not { } settings) return;
        CtAcquisitionRequest request;
        try
        {
            request = SimulationRequestMapper.Request(stored, settings, preview: true);
        }
        catch (InvalidOperationException e)
        {
            PreviewStatus = e.Message;
            return;
        }
        IsPreviewRunning = true;
        PreviewStatus = PreviewRunningText;
        try
        {
            CtAcquisitionResult? result = null;
            var ok = await TryAsync("Preview Image", async () => result = await RequestPreview(stored, request), failure: "The preview could not be made.");
            if (_disposed) return;
            if (!ok)
            {
                PreviewStatus = "The preview could not be made.";
                return;
            }
            // Null: a newer Preview Image replaced this one, or it was cancelled; the newer one shows its own.
            if (result is null) return;
            _previewVolume = result.Volume;
            await RenderPreviewAsync();
            PreviewStatus = null;
        }
        finally
        {
            IsPreviewRunning = false;
        }
    }

    /// <summary>Draws the preview's slice through the chosen window off the UI thread; the bitmap is made on the UI thread.</summary>
    private async Task RenderPreviewAsync()
    {
        if (_previewVolume is not { } volume) return;
        var window = SelectedPreviewWindow;
        var png = await Task.Run(() => SimulationThumbnails.RenderPng(volume.Hu.AsSpan(0, volume.Columns * volume.Rows), volume.Columns, volume.Rows,
            window.Centre, window.Width, Math.Max(volume.Columns, volume.Rows)));
        if (_disposed) return;
        using var stream = new MemoryStream(png);
        var old = PreviewBitmap;
        PreviewBitmap = new Bitmap(stream);
        old?.Dispose();
    }

    /// <summary>Puts the preview's job state in the pane: "Paused while the acquisition runs" while an acquisition holds the CPU.</summary>
    private void ApplyPreviewJob(bool paused)
    {
        if (!IsPreviewRunning) return;
        PreviewStatus = paused ? PreviewPausedText : PreviewRunningText;
    }

    // ------------------------------------------------------------------ the estimate

    /// <summary>The estimate and the CTDIvol of the set-up as shown (empty while a field is out of range).</summary>
    private void RefreshEstimate()
    {
        if (_disposed) return;
        if (_stored is not { } stored || Setup.Current() is not { } settings)
        {
            EstimateTimeText = EstimateRawText = EstimateComputeText = CtdiText = string.Empty;
            return;
        }
        try
        {
            var request = SimulationRequestMapper.Request(stored, settings);
            var rate = SimulationEstimates.SecondsPerWork ?? SimulationEstimates.FallbackSecondsPerWork;
            var estimate = SimulationEstimates.Estimate(request, rate);
            _estimateSeconds = estimate.Seconds;
            EstimateTimeText = SimulationEstimates.DurationText(estimate.Seconds);
            EstimateRawText = SimulationEstimates.SizeText(estimate.RawBytes);
            EstimateComputeText = estimate.Compute;
        }
        catch (InvalidOperationException e)
        {
            EstimateTimeText = e.Message;
            EstimateRawText = EstimateComputeText = string.Empty;
        }
        CtdiText = CtdiFor(settings);
    }

    /// <summary>
    /// The instant CTDIvol of the set-up from the one CTDI cache (<see cref="SimulationDoseTables"/>); a missing entry is asked for once per
    /// unit, kV and bowtie (a Dose table job) and the estimate is made again when it is there.
    /// </summary>
    private string CtdiFor(StudySettings settings)
    {
        if (_unit is not { } baseUnit) return CtdiUnavailableText;
        try
        {
            var unit = SimulationRequestMapper.WithSetup(baseUnit, settings);
            var store = SimulationStore.Default;
            if (SimulationDoseTables.Cached(unit, settings.Kv, settings.Bowtie, settings.MAs, store) is { } ready) return SimulationDoseTables.Text(ready);
            var key = string.Join("|", SimulationDoseTables.GridKvs(unit, settings.Kv).Select(kv => SimulationDoseTables.EntryKey(unit, kv, settings.Bowtie)));
            if (_ctdiRequestedKey == key) return _ctdiDone ? CtdiUnavailableText : CtdiCalculatingText;
            _ctdiRequestedKey = key;
            _ctdiDone = false;
            var task = SimulationDoseTables.EnsureAsync(unit, settings.Kv, settings.Bowtie, store);
            if (task.IsCompleted)
            {
                _ctdiDone = true;
                return SimulationDoseTables.Cached(unit, settings.Kv, settings.Bowtie, settings.MAs, store) is { } made ? SimulationDoseTables.Text(made) : CtdiUnavailableText;
            }
            _ = task.ContinueWith(_ => Dispatcher.UIThread.Post(() =>
            {
                if (_disposed || _ctdiRequestedKey != key) return;
                _ctdiDone = true;
                RefreshEstimate();
            }), TaskScheduler.Default);
            return CtdiCalculatingText;
        }
        catch (InvalidOperationException)
        {
            return CtdiUnavailableText;
        }
        catch (KeyNotFoundException)
        {
            return CtdiUnavailableText;
        }
        catch (ArgumentException)
        {
            return CtdiUnavailableText;
        }
    }

    /// <summary>The cache entries the last missing CTDIvol asked for, and whether that request has ended.</summary>
    private string? _ctdiRequestedKey;

    private bool _ctdiDone;

    /// <summary>The benchmark (once per computer) is read or run; the estimate is made again when it is known.</summary>
    private void StartBenchmark()
    {
        var task = SimulationEstimates.EnsureBenchmarkAsync();
        if (task.IsCompleted) return;
        _ = task.ContinueWith(_ => Dispatcher.UIThread.Post(RefreshEstimate), TaskScheduler.Default);
    }

    private void DisposePreview()
    {
        _previewTimer?.Stop();
        _previewTimer = null;
        PreviewBitmap?.Dispose();
        PreviewBitmap = null;
    }
}
