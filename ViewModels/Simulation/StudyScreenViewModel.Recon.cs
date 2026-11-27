using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The Reconstructions, Ground truth and Details tabs (steps 6.7–6.7c) and the two missing-files states: Reconstruct… (Ctrl+R, ⋯, the
/// Reconstruct ribbon tab) makes a new immutable reconstruction as a simulation job; the list's default star, Open in Viewer and Delete
/// (never the last one); Details shows the recipe and the fingerprint made readable with Copy. "Raw data not on this computer" disables
/// Reconstruct… with the reason and offers Acquire Again in ⋯; "Reconstruction files missing" changes the chip and the Primary.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    private readonly StudyMenuEntry _acquireAgainEntry;
    private SimulatedStudy? _detailsStudy;

    /// <summary>Queues a reconstruction (the simulation jobs by default; tests set their own). Returns the job's id.</summary>
    public Func<SimulatedStudy, CtAcquisitionRequest, ReconstructionJobSpec, Action?, long> EnqueueReconstruction { get; set; } = SimulationJobs.EnqueueReconstruction;

    /// <summary>Queues Acquire Again of a Complete study (the simulation jobs by default; tests set their own).</summary>
    public Func<SimulatedStudy, CtAcquisitionRequest, Action?, long> EnqueueAcquireAgain { get; set; } = SimulationJobs.EnqueueAcquireAgain;

    /// <summary>Tests: what the Reconstruct… dialog would return (without a dialog manager the command uses it; null cancels).</summary>
    public Func<ReconstructViewModel, ReconstructionSettings?>? AnswerReconstructDialog { get; set; }

    /// <summary>The study's reconstructions, oldest first.</summary>
    public ObservableCollection<ReconstructionRow> Reconstructions { get; } = new();

    /// <summary>The list's empty state.</summary>
    public bool HasNoReconstructions => Reconstructions.Count == 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenReconstructionCommand), nameof(SetDefaultReconstructionCommand), nameof(DeleteReconstructionCommand))]
    private ReconstructionRow? _selectedReconstruction;

    /// <summary>The reconstruction in the viewer (the default when the study opens).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPreviewPane))]
    private ReconstructionRow? _shownReconstruction;

    /// <summary>The raw data (<c>projections.osim</c>) is in this computer's simulation cache.</summary>
    [ObservableProperty] private bool _hasRawData;

    /// <summary>The ground truth of the reconstruction on screen.</summary>
    public GroundTruthTabViewModel GroundTruth { get; private set; } = null!;

    /// <summary>The Details tab's recipe lines.</summary>
    [ObservableProperty] private IReadOnlyList<DetailRow> _detailRows = [];

    /// <summary>The Details tab's fingerprint lines (readable).</summary>
    [ObservableProperty] private IReadOnlyList<DetailRow> _fingerprintRows = [];

    public bool HasFingerprint => FingerprintRows.Count > 0;

    partial void OnFingerprintRowsChanged(IReadOnlyList<DetailRow> value)
    {
        OnPropertyChanged(nameof(HasFingerprint));
        CopyFingerprintCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Complete, with a reconstruction row whose folder is not on this computer (plan §3.4: "Reconstruction files missing").</summary>
    public bool ShowsFilesMissing => !IsMissing && State == SimulatedStudyState.Complete && ShownReconstruction is { HasFiles: false };

    /// <summary>The "Raw data not on this computer" chip beside Complete.</summary>
    public bool ShowsRawDataChip => !IsMissing && State == SimulatedStudyState.Complete && !HasRawData;

    /// <summary>Under the header for the two missing-files states: what is missing and what brings it back; null otherwise.</summary>
    public string? MissingFilesText =>
        ShowsFilesMissing
            ? HasRawData
                ? "The reconstruction's DICOM files are not on this computer. Reconstruct… makes them again from the raw data."
                : "The reconstruction's DICOM files and the raw data are not on this computer. Acquire Again makes them again (a statistically equivalent result)."
            : ShowsRawDataChip
                ? "The raw data is not on this computer, so Reconstruct… is unavailable. The reconstructions still open; Acquire Again (⋯) makes the raw data again."
                : null;

    public bool HasMissingFilesText => MissingFilesText is not null;

    /// <summary>Why Reconstruct… is not available now, or null.</summary>
    public string? ReconstructUnavailableReason =>
        IsMissing ? null
        : State != SimulatedStudyState.Complete ? "Reconstruct… is available once the study is acquired."
        : !HasRawData ? SimulationJobs.NoRawDataMessage
        : HasReconstructionJob ? "A reconstruction of this study is waiting or running."
        : null;

    public bool HasReconstructUnavailableReason => ReconstructUnavailableReason is not null;

    private void InitReconstructions()
    {
        GroundTruth = new GroundTruthTabViewModel(_notify) { ShowRois = DrawTruthRois, ApplyWindow = ApplyViewerWindow };
    }

    partial void OnStateChanged(SimulatedStudyState value) => RaiseReconstructionState();

    /// <summary>Index of the Ground truth side-panel tab.</summary>
    public const int GroundTruthTab = 2;

    partial void OnSelectedSidePanelTabChanged(int value)
    {
        if (value == GroundTruthTab) GroundTruth.IsActive = true;
    }

    partial void OnHasRawDataChanged(bool value) => RaiseReconstructionState();

    partial void OnShownReconstructionChanged(ReconstructionRow? value) => RaiseReconstructionState();

    /// <summary>The hosted viewer's empty text by state (glossary: Empty viewer, study screen); never the DICOM Viewer page's drag hint.</summary>
    public string EmptyViewerText => ShowsFilesMissing ? EmptyViewerFilesMissingText : State switch
    {
        SimulatedStudyState.Draft => EmptyViewerDraftText,
        SimulatedStudyState.Running => EmptyViewerRunningText,
        SimulatedStudyState.Complete => EmptyViewerOpeningText,
        _ => EmptyViewerNotAcquiredText,
    };

    public const string EmptyViewerDraftText = "Acquire to make images. The preview is on the left.";
    public const string EmptyViewerRunningText = "The images appear here when the acquisition finishes.";
    public const string EmptyViewerOpeningText = "Opening the reconstruction…";
    public const string EmptyViewerNotAcquiredText = "No images: the acquisition did not finish.";
    public const string EmptyViewerFilesMissingText = "The reconstruction's images are not on this computer.";

    private void RaiseReconstructionState()
    {
        Viewer.EmptyPaneText = EmptyViewerText;
        OnPropertyChanged(nameof(EmptyViewerText));
        OnPropertyChanged(nameof(ShowsFilesMissing));
        OnPropertyChanged(nameof(ShowsRawDataChip));
        OnPropertyChanged(nameof(MissingFilesText));
        OnPropertyChanged(nameof(HasMissingFilesText));
        OnPropertyChanged(nameof(ReconstructUnavailableReason));
        OnPropertyChanged(nameof(HasReconstructUnavailableReason));
        OnPropertyChanged(nameof(Chip));
        OnPropertyChanged(nameof(Primary));
        OnPropertyChanged(nameof(PrimaryLabel));
        OnPropertyChanged(nameof(HasPrimary));
        ReconstructCommand.NotifyCanExecuteChanged();
        RetryReconstructionCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasFailedReconstruction));
        AcquireAgainCommand.NotifyCanExecuteChanged();
        RunPrimaryCommand.NotifyCanExecuteChanged();
        var wantsEntry = ShowsRawDataChip || ShowsFilesMissing;
        if (wantsEntry && !MoreEntries.Contains(_acquireAgainEntry)) MoreEntries.Insert(1, _acquireAgainEntry);
        else if (!wantsEntry) MoreEntries.Remove(_acquireAgainEntry);
    }

    /// <summary>Called by <see cref="Apply"/>: the list, the shown reconstruction, the raw-data flag, Details and the ground truth.</summary>
    private void ApplyReconstructions(SimulatedStudy study, IReadOnlyList<ReconstructionRow> rows, bool hasRawData)
    {
        var settings = SafeSettings(study);
        var original = OriginalReconstruction(study, settings);
        var withSettings = rows.Select(r =>
        {
            if (original is null) return r;
            var s = ReconstructionSettings.Read(r.ParametersJson, original);
            var limited = KernelDetails.LimitedSentenceIn(ReconstructionSettings.FingerprintIn(r.ParametersJson) ?? (r.IsDefault ? study.FingerprintJson : null));
            return r with { Settings = s, Detail = s.MethodText + " · " + s.ImageText + (limited is null ? string.Empty : " · " + limited) };
        }).ToList();
        var selectedId = SelectedReconstruction?.Id;
        var shownId = ShownReconstruction?.Id;
        Reconstructions.Clear();
        foreach (var row in withSettings) Reconstructions.Add(row);
        OnPropertyChanged(nameof(HasNoReconstructions));
        DeleteReconstructionCommand.NotifyCanExecuteChanged();
        SelectedReconstruction = Reconstructions.FirstOrDefault(r => r.Id == selectedId);
        ShownReconstruction = Reconstructions.FirstOrDefault(r => r.Id == shownId) ?? Reconstructions.FirstOrDefault(r => r.IsDefault) ?? Reconstructions.FirstOrDefault();
        HasRawData = hasRawData;
        Setup.UseMeasuredKernels(MeasuredKernels());
        _detailsStudy = study;
        RefreshDetails();
        RaiseReconstructionState();
        LoadGroundTruth();
    }

    /// <summary>What the study's own acquisition reconstructed (its set-up and recipe), or null when the set-up can't be read.</summary>
    private static ReconstructionSettings? OriginalReconstruction(SimulatedStudy study, StudySettings? settings)
    {
        if (settings is null) return null;
        try
        {
            return ReconstructionSettings.From(settings, SimulationRequestMapper.Request(study, settings).Recipe);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void RefreshDetails()
    {
        if (_detailsStudy is not { } study) return;
        DetailRows = StudyDetails.Recipe(study, SafeSettings(study), ShownReconstruction);
        FingerprintRows = StudyDetails.Fingerprint(ReconstructionSettings.FingerprintIn(ShownReconstruction?.ParametersJson) ?? study.FingerprintJson);
    }

    private Task OpenInHostedViewer(string folder) => Viewer.OpenSimulatedAsync([folder]);

    // ------------------------------------------------------------------ Reconstruct…

    private bool CanReconstruct() => !IsMissing && State == SimulatedStudyState.Complete && HasRawData && !HasReconstructionJob && _stored is not null;

    /// <summary>Reconstruct… (Ctrl+R, ⋯, the Reconstructions tab, the Reconstruct ribbon tab): the dialog, then a new reconstruction as a job.</summary>
    [RelayCommand(CanExecute = nameof(CanReconstruct))]
    private void Reconstruct()
    {
        if (_stored is not { } stored || SafeSettings(stored) is not { } settings || OriginalReconstruction(stored, settings) is not { } original) return;
        var start = ShownReconstruction?.Settings ?? original;
        var dialog = new ReconstructViewModel(start, original, _dialog, ReconstructKernelPicker(stored, settings, start.Kernel), settings.SliceRangeMm(),
            SimulationPhysicsVersion.Notice(stored.FingerprintJson));
        if (_dialog is null)
        {
            if (AnswerReconstructDialog?.Invoke(dialog) is { } answer) QueueReconstruction(answer);
            return;
        }
        _dialog.CreateDialog(dialog).Dismissible().WithSuccessCallback(_ =>
        {
            if (dialog.Result is { } chosen) QueueReconstruction(chosen);
        }).Show();
    }

    /// <summary>Queues a new reconstruction made with <paramref name="reconstruction"/>; false when it could not be queued (a toast says why).</summary>
    public bool QueueReconstruction(ReconstructionSettings reconstruction)
    {
        ArgumentNullException.ThrowIfNull(reconstruction);
        if (_stored is not { } stored || SafeSettings(stored) is not { } settings || OriginalReconstruction(stored, settings) is not { } original) return false;
        var name = UniqueName(reconstruction.NameAgainst(original));
        var queued = Try("Reconstruct", () =>
        {
            var request = SimulationRequestMapper.WithReconstruction(stored, settings, reconstruction);
            EnqueueReconstruction(stored, request, new ReconstructionJobSpec(name, reconstruction), SimulationNavigator.OpenAction(stored.Uid));
        }, $"{name} is queued. The study's other reconstructions stay as they are.", "The reconstruction could not be queued.");
        if (!queued) return false;
        _queuedReconstructionNames.Add(name);
        _queuedReconstructionSettings[name] = reconstruction;
        RefreshJob();
        return queued;
    }

    /// <summary>The name, with " (2)", " (3)"… when the study already has one of that name or a queued or running reconstruction makes one.</summary>
    private string UniqueName(string name)
    {
        var taken = Reconstructions.Select(r => r.Name).Concat(PendingReconstructionNames()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!taken.Contains(name)) return name;
        for (var i = 2; ; i++)
            if (!taken.Contains($"{name} ({i})")) return $"{name} ({i})";
    }

    /// <summary>The names this screen queued that are not in the list yet (forgotten when a job of the study ends).</summary>
    private readonly HashSet<string> _queuedReconstructionNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of the study's queued or running reconstructions: those this screen queued and those the jobs know of.</summary>
    private IEnumerable<string> PendingReconstructionNames() =>
        _queuedReconstructionNames.Concat(SimulationJobs.Jobs
            .Where(j => j.Kind == SimulationJobKind.Reconstruction && j.StudyUid == _stored?.Uid && j.ReconstructionName is not null)
            .Select(j => j.ReconstructionName!));

    /// <summary>The study's job came or went: Reconstruct… and its reason follow at once (it waits for a queued reconstruction).</summary>
    partial void OnJobChanged(SimulationJobInfo? value) => RaiseReconstructionState();

    // ------------------------------------------------------------------ the list

    private bool HasSelectedFiles() => SelectedReconstruction is { HasFiles: true };

    /// <summary>Open in Viewer: the selected reconstruction in the study screen's viewer (and the Ground truth and Details tabs follow it).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedFiles))]
    private Task OpenReconstruction()
    {
        if (SelectedReconstruction is not { HasFiles: true } row) return Task.CompletedTask;
        ShownReconstruction = row;
        RefreshDetails();
        LoadGroundTruth();
        return ViewerTask = TryAsync("Open in Viewer", () => OpenInHostedViewer(row.Folder), failure: "Could not open the reconstruction.");
    }

    private bool CanSetDefault() => SelectedReconstruction is { IsDefault: false };

    /// <summary>Set as Default (the star): the selected reconstruction opens first and is the one Export DICOM… exports.</summary>
    [RelayCommand(CanExecute = nameof(CanSetDefault))]
    private void SetDefaultReconstruction()
    {
        if (SelectedReconstruction is not { IsDefault: false } row) return;
        if (Try("Set as Default", () => SimulationManager.SetDefaultReconstruction(row.Id), $"{row.Name} is now the default reconstruction.",
                "Could not change the default reconstruction."))
            AcquireTask = Load();
    }

    private bool CanDeleteReconstruction() => SelectedReconstruction is not null && Reconstructions.Count > 1;

    /// <summary>Delete (the reconstruction): asks first; never the study's last reconstruction (delete the study instead).</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteReconstruction))]
    private void DeleteReconstruction()
    {
        if (SelectedReconstruction is not { } row || Reconstructions.Count <= 1) return;
        if (_dialog is not { } dialog)
        {
            DeleteReconstructionNow(row);
            return;
        }
        dialog.CreateDialog($"Delete the reconstruction \"{row.Name}\"?", "Its DICOM files are deleted with it. The study and its other reconstructions stay.")
            .WithPrimaryButton("Delete", () =>
            {
                DeleteReconstructionNow(row);
                dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void DeleteReconstructionNow(ReconstructionRow row)
    {
        if (ShownReconstruction?.Id == row.Id) ShownReconstruction = null;
        if (Try("Delete", () => SimulationManager.DeleteReconstruction(row.Id), "Reconstruction deleted", "Could not delete the reconstruction."))
            AcquireTask = Load();
    }

    // ------------------------------------------------------------------ Acquire Again (missing raw data or files)

    private bool CanAcquireAgain() => !IsMissing && State == SimulatedStudyState.Complete && (ShowsRawDataChip || ShowsFilesMissing) && HasSetup;

    /// <summary>Acquire Again of a Complete study whose raw data or files are gone: the same set-up and seed, a statistically equivalent result.</summary>
    [RelayCommand(CanExecute = nameof(CanAcquireAgain))]
    private void AcquireAgain()
    {
        if (_stored is not { } stored || SafeSettings(stored) is not { } settings) return;
        if (Try("Acquire Again", () => EnqueueAcquireAgain(stored, SimulationRequestMapper.Request(stored, settings), SimulationNavigator.OpenAction(stored.Uid)),
                failure: "The study could not be acquired again."))
            AcquireTask = Load();
    }

    // ------------------------------------------------------------------ side panel, Details, ground truth, viewer

    /// <summary>Shows a side-panel tab by its index (0 Set-up, 1 Reconstructions, 2 Ground truth, 3 Details): the ribbon's buttons.</summary>
    [RelayCommand]
    private void ShowSidePanelTab(string? index)
    {
        if (!int.TryParse(index, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var tab) || tab is < 0 or > 3) return;
        // The side panel is hidden under Focus Image: a button that asks for one of its tabs leaves Focus Image first.
        IsFocusImage = false;
        SelectedSidePanelTab = tab;
    }

    /// <summary>Copy (Details): the recipe and the readable fingerprint lines, then the fingerprint's JSON.</summary>
    [RelayCommand(CanExecute = nameof(HasFingerprint))]
    private Task CopyFingerprint()
    {
        var json = ReconstructionSettings.FingerprintIn(ShownReconstruction?.ParametersJson) ?? _detailsStudy?.FingerprintJson ?? string.Empty;
        var text = StudyDetails.Text(DetailRows.Concat(FingerprintRows)) + Environment.NewLine + Environment.NewLine + json;
        return TryAsync("Copy", async () =>
        {
            await CopyToClipboard(text);
            NotifyUser("Copy", "The recipe and fingerprint are on the clipboard.");
        }, failure: "The details could not be copied.");
    }

    /// <summary>The ACR window presets in the View ribbon tab (the Ground truth tab has the same ones).</summary>
    public IReadOnlyList<AcrWindow> WindowPresets => AcrWindows.All;

    /// <summary>A window preset on the image (the View ribbon tab and the Ground truth tab).</summary>
    [RelayCommand]
    private void ApplyWindowPreset(AcrWindow? window)
    {
        if (window is not null) ApplyViewerWindow(window);
    }

    private void LoadGroundTruth()
    {
        if (_stored is not { } stored || State != SimulatedStudyState.Complete || ShownReconstruction is not { } shown)
        {
            _ = GroundTruth.Load(null);
            return;
        }
        if (!shown.HasFiles)
        {
            _ = GroundTruth.Load(null, GroundTruthTabViewModel.NoFilesText);
            return;
        }
        if (SafeSettings(stored) is not { } settings || shown.Settings is not { } recon)
        {
            _ = GroundTruth.Load(null);
            return;
        }
        try
        {
            var request = SimulationRequestMapper.WithReconstruction(stored, settings, recon);
            _ = GroundTruth.Load(new GroundTruthSource(shown.Folder, request, request.Phantom, ScanPreset.Matching(settings)?.Name, stored.Uid, Name));
        }
        catch (InvalidOperationException)
        {
            _ = GroundTruth.Load(null);
        }
    }

    private void ApplyViewerWindow(AcrWindow window)
    {
        if (Viewer.ActivePane is not { HasSeries: true } pane) return;
        pane.SetWindow(new WindowLevel(window.LevelHu, window.WidthHu), notify: true);
    }

    private readonly List<Annotation> _truthAnnotations = [];

    /// <summary>The ROIs as unsaved ellipse annotations on their slices of the viewer's pane; the selected one is selected and shown.</summary>
    private void DrawTruthRois(IReadOnlyList<TruthRoi> rois, string? selectedId)
    {
        if (Viewer.ActivePane is not { Series: { } series } pane) return;
        foreach (var old in _truthAnnotations) pane.Remove(old);
        _truthAnnotations.Clear();
        var z = Enumerable.Range(0, series.FrameCount).Select(i => series.FrameAt(i).Header.Image is { } info ? info.Position is { Length: >= 3 } p ? p[2] : info.SliceLocation : null).ToList();
        var image = series.FrameAt(0).Header.Image;
        if (image?.ColumnSpacingMm is not { } spacing || image.Position is not { Length: >= 2 } origin) return;
        foreach (var roi in rois)
        {
            var slice = z.Select((v, i) => (v, i)).Where(p => p.v is { } location && Math.Abs(location - roi.ZMm) <= Olympus.Simulation.Truth.GroundTruth.ModuleSliceToleranceMm)
                .OrderBy(p => Math.Abs(p.v!.Value - roi.ZMm)).Select(p => (int?)p.i).FirstOrDefault();
            if (slice is not { } index) continue;
            double cx = (roi.XMm - origin[0]) / spacing + PixelCentre, cy = (roi.YMm - origin[1]) / spacing + PixelCentre, r = roi.RadiusMm / spacing;
            var a = new Annotation(AnnotationKind.Ellipse) { Label = roi.Label };
            a.Points.Add(new PixelPoint(cx - r, cy - r));
            a.Points.Add(new PixelPoint(cx + r, cy + r));
            pane.AnnotationsOf(index).Add(a);
            _truthAnnotations.Add(a);
            if (roi.Id == selectedId)
            {
                pane.ShowSlice(index, notify: true);
                pane.Selected = a;
            }
            if (index == pane.SliceIndex) pane.Remeasure(a);
        }
    }

    /// <summary>Image pixel (i) covers [i, i + 1) in annotation coordinates, so its centre is at i + ½.</summary>
    private const double PixelCentre = 0.5;

    private void DisposeReconstructions() => GroundTruth.Dispose();
}
