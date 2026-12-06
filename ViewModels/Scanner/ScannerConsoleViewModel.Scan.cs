using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

// Running the planned scan and opening its images (D262).
public sealed partial class ScannerConsoleViewModel
{
    private CancellationTokenSource? _scanCts;

    /// <summary>The score of the scan running now (worked out when it starts; D270).</summary>
    public Olympus.Simulation.Geometry.Scanner.ScanScore? PendingScore { get; private set; }

    /// <summary>Runs a scan (the app: Sim Rad's CT engine on the whole-body phantom); returns the series folder, or null when it can't.</summary>
    public Func<SimRadScannerScanRequest, CancellationToken, Task<string?>> Scan { get; set; } =
        (r, ct) => SimRadScannerScan.RunAsync(r, ct);

    /// <summary>Opens series folders in a viewer (the view sets it; tests record the call).</summary>
    public Func<IReadOnlyList<string>, Task>? OpenImages { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartScanCommand), nameof(StopScanCommand), nameof(ReportProblemCommand))]
    private bool _isScanning;

    /// <summary>The folder of the last scan's series, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImages))]
    [NotifyCanExecuteChangedFor(nameof(OpenImagesCommand))]
    private string? _imagesFolder;

    public bool HasImages => ImagesFolder is not null;

    private bool CanStartScan() => HasTopogram && !IsScanning && !IsStopped && Technique.Problem() is null;

    /// <summary>
    /// Start: drives the table to the range's start, then scans the planned range (minutes, on the GPU when there is one). The images are
    /// ready to open when it finishes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartScan))]
    private async Task StartScanAsync()
    {
        if (Topogram is not { } t) return;
        var zHead = t.ZOfRow(RowOf(RangeHeadMm));
        var zFoot = t.ZOfRow(RowOf(RangeFootMm));
        var request = new SimRadScannerScanRequest(Exam.PatientName, Exam.AgeYears, Exam.Female, Exam.WeightKg, Exam.HeightCm,
            StudyKey, Math.Min(zHead, zFoot), Math.Max(zHead, zFoot), CanUseContrast ? ScanPhase : null) { Technique = EngineTechnique() };
        var score = ScoreNow();
        PendingScore = score;
        _scanCts = new CancellationTokenSource();
        IsScanning = true;
        Say($"Scanning {RangeText} ({Plan.ScanTimeS:0.0} s of exposure; the simulation takes a few minutes).", false);
        _ = BreathHoldAsync(Plan.ScanTimeS, NewBreath());
        try
        {
            var folder = await Scan(request, _scanCts.Token);
            if (folder is null)
            {
                Say("The body phantom or its organ labels are not on this computer yet; the scan can't run until they are.", true);
                return;
            }
            ImagesFolder = folder;
            Score = score;
            KeepScore?.Invoke(this, score);
            Say($"Scan done: {Plan.Images} images, DLP {DlpText}." + (Exam.IsSimMed
                ? " The images went back to Sim Med, and the patient is off the table."
                : " Open the images to read them.") + $" Score {score.Total}/{score.Max}.", false);
            if (score.Parts.FirstOrDefault(p => p.Name == "Safety check") is { Points: 0 } missed)
                Say($"Scan done, but there was a planted error: {missed.Why} Score {score.Total}/{score.Max}.", true);
        }
        catch (OperationCanceledException)
        {
            Say("Scan stopped.", true);
        }
        finally
        {
            IsScanning = false;
            _scanCts?.Dispose();
            _scanCts = null;
        }
    }

    [RelayCommand(CanExecute = nameof(IsScanning))]
    private void StopScan()
    {
        _scanCts?.Cancel();
        StopVoice();
    }

    [RelayCommand(CanExecute = nameof(HasImages))]
    private async Task OpenImagesAsync()
    {
        if (ImagesFolder is { } f && OpenImages is { } open) await open([f]);
    }

    partial void OnTopogramChanged(Olympus.Simulation.Geometry.Scanner.TopogramImage? value) => StartScanCommand.NotifyCanExecuteChanged();

    /// <summary>Stops a scan in progress (the window is closing).</summary>
    public void Close()
    {
        _scanCts?.Cancel();
        StopVoice();
    }
}
