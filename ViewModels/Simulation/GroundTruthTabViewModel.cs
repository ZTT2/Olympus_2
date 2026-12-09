using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Views;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// What the Ground truth tab measures: the reconstruction's folder, the request that made it, its phantom and the scan preset's name; the
/// study's Uid and name name the reference image's simulation job.
/// </summary>
public sealed record GroundTruthSource(string Folder, CtAcquisitionRequest Request, PhantomDefinition Phantom, string? PresetName,
    string StudyUid = "", string StudyName = "");

/// <summary>
/// The Ground truth tab (steps 6.7b, 6.7c): the reconstruction on screen read back from its DICOM files, the expected value of every ROI
/// (the noise-free reference reconstruction of the same request, Phase 5's definition, made in the background; the spectrum estimate until
/// then), the ACR-style metrics with their true values, judged against the selected criteria table and protocol family; the ROIs drawn
/// on the image as unsaved annotations; one-click window presets per test; Export CSV….
/// </summary>
public sealed partial class GroundTruthTabViewModel : ViewModelBase, IDisposable
{
    public const string NotAcquiredText = "The true values appear here once the study is acquired.";
    public const string NotAcrText = "Ground truth needs the ACR-style CT phantom's inserts, rods and uniformity module.";
    public const string NoFilesText = "The reconstruction's files are not on this computer.";
    public const string ReadingText = "Reading the images…";
    public const string ReferenceText = "Working out the true values… Until then the values marked \"estimate\" come from the spectrum.";
    public const string CancelledText = "The true values were not worked out: the work was cancelled.";
    public const string FailedPrefix = "The true values could not be worked out: ";

    private readonly Action<string, string, bool>? _notify;
    private CancellationTokenSource? _work;
    private GroundTruthSource? _source;
    private CtImageVolume? _measured, _reference;
    private IReadOnlyList<TruthRow> _rows = [];
    private IReadOnlyList<AcrMetric> _metrics = [];
    private IReadOnlyList<TruthRoi> _rois = [];

    public GroundTruthTabViewModel(Action<string, string, bool>? notify = null)
    {
        _notify = notify;
        _selectedTable = Tables[0];
        _selectedFamily = ProtocolFamilyChoice.All[1];
        _selectedPreset = RoiPresetChoice.All[0];
        Lines.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CheckCount));
            OnPropertyChanged(nameof(FailedCount));
            OnPropertyChanged(nameof(HasFailures));
            OnPropertyChanged(nameof(FailedText));
        };
    }

    /// <summary>The lines judged against a limit (the tab's count, SRD-07).</summary>
    public int CheckCount => Lines.Count(l => l.HasVerdict);

    /// <summary>The lines that fail their limit: a Bad pill on the tab, so a failure shows before the tab is opened (SRD-07).</summary>
    public int FailedCount => Lines.Count(l => l.Verdict?.IsFail == true);

    public bool HasFailures => FailedCount > 0;

    public string FailedText => string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{FailedCount} failed");

    /// <summary>Makes the noise-free reference volume of a reference request (the pipeline over the disk stage cache by default; tests set their own).</summary>
    public Func<CtAcquisitionRequest, IProgress<PipelineProgress>?, CancellationToken, CtImageVolume> RunReference { get; set; } = DefaultRunReference;

    /// <summary>Reads a reconstruction's DICOM folder (tests set their own).</summary>
    public Func<string, CancellationToken, CtImageVolume> ReadVolume { get; set; } = SimulationVolumeReader.Read;

    /// <summary>Picks the file Export CSV… writes (a save picker by default; tests set their own).</summary>
    public Func<string, Task<string?>> ChooseCsvFile { get; set; } = PickCsvAsync;

    /// <summary>Draws the ROIs on the image (all of them, the selected one selected); set by the study screen.</summary>
    public Action<IReadOnlyList<TruthRoi>, string?>? ShowRois { get; set; }

    /// <summary>Applies a window preset to the image; set by the study screen.</summary>
    public Action<AcrWindow>? ApplyWindow { get; set; }

    public IReadOnlyList<CriteriaTable> Tables { get; } = CriteriaTables.ForModality("CT");

    public IReadOnlyList<ProtocolFamilyChoice> Families => ProtocolFamilyChoice.All;

    public IReadOnlyList<RoiPresetChoice> Presets => RoiPresetChoice.All;

    public IReadOnlyList<AcrWindow> Windows => AcrWindows.All;

    [ObservableProperty] private CriteriaTable _selectedTable;
    [ObservableProperty] private ProtocolFamilyChoice _selectedFamily;
    [ObservableProperty] private RoiPresetChoice _selectedPreset;

    /// <summary>The groups of lines (CT number, Uniformity, Noise, Low contrast, Resolution, Slice width).</summary>
    public BulkObservableCollection<GroundTruthGroup> Groups { get; } = new();

    /// <summary>Every line of every group, in order (the list; a group's first line shows the group's name).</summary>
    public BulkObservableCollection<GroundTruthLine> Lines { get; } = new();

    [ObservableProperty] private GroundTruthLine? _selectedLine;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand), nameof(ApplyWindowPresetCommand))]
    private bool _hasResults;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _statusText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyText))]
    private string _emptyText = NotAcquiredText;

    public bool HasStatus => StatusText.Length > 0;

    public bool HasEmptyText => !HasResults && EmptyText.Length > 0;

    partial void OnHasResultsChanged(bool value) => OnPropertyChanged(nameof(HasEmptyText));

    /// <summary>"Criteria: ACR CT 2017 · Adult Abdomen" (named at the top of the tab).</summary>
    public string CriteriaText => $"Criteria: {SelectedTable.Name} · {SelectedFamily.Label}";

    /// <summary>The current read and reference run (tests await it).</summary>
    public Task WorkTask { get; private set; } = Task.CompletedTask;

    partial void OnSelectedTableChanged(CriteriaTable value) => Rejudge();

    partial void OnSelectedFamilyChanged(ProtocolFamilyChoice value) => Rejudge();

    partial void OnSelectedPresetChanged(RoiPresetChoice value)
    {
        if (_measured is not null && _source is not null) WorkTask = Guarded(MeasureAsync(_source, _measured, _reference, CurrentToken()));
    }

    /// <summary>The reference image is being made: the tab shows "Working out the true values…" with its progress and Cancel.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelReferenceCommand))]
    private bool _isWorkingOutTruth;

    /// <summary>"42 %" while the reference image is made.</summary>
    [ObservableProperty] private string _referenceProgressText = string.Empty;

    /// <summary>Why the true values are missing (a failure or a cancel), shown with Retry; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private string? _errorText;

    public bool HasError => ErrorText is not null;

    private CancellationTokenSource? _referenceCancel;

    /// <summary>The ROI preset of the results shown and whether they used the reference image; null before the first.</summary>
    private (RoiPreset Preset, bool WithReference)? _shown;
    private int _measureVersion, _lastPercent = -1;

    /// <summary>Tests: runs before a measurement's results are shown (to hold an older one back).</summary>
    internal Func<RoiPreset, Task>? BeforeMeasurementShown { get; set; }

    /// <summary>Cancel (beside "Working out the true values…"): the reference image's job stops; Retry starts it again.</summary>
    [RelayCommand(CanExecute = nameof(IsWorkingOutTruth))]
    private void CancelReference() => _referenceCancel?.Cancel();

    /// <summary>Retry (beside a failure or a cancel): the work starts again from what is still missing.</summary>
    [RelayCommand(CanExecute = nameof(HasError))]
    private void Retry()
    {
        if (_source is not { } source) return;
        ErrorText = null;
        WorkTask = LoadAsync(source, CurrentToken());
    }

    partial void OnSelectedLineChanged(GroundTruthLine? value)
    {
        if (value is null) return;
        ApplyWindow?.Invoke(value.Window);
        ShowRois?.Invoke(_rois, value.RoiId);
    }

    private bool _isActive, _pending;

    /// <summary>
    /// The tab is (or has been) on screen: the work starts only then, so a study opened for its image never pays for the noise-free
    /// reference. Once active it stays active for the screen.
    /// </summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (!value || _isActive) return;
            _isActive = true;
            if (_pending && _source is { } source) WorkTask = LoadAsync(source, CurrentToken());
            _pending = false;
        }
    }

    /// <summary>Shows <paramref name="source"/>'s ground truth, or <paramref name="emptyText"/> when there is none to show (the work waits for <see cref="IsActive"/>).</summary>
    public Task Load(GroundTruthSource? source, string emptyText = NotAcquiredText)
    {
        _pending = false;
        _work?.Cancel();
        _work = new CancellationTokenSource();
        _source = source;
        _measured = _reference = null;
        _shown = null;
        _rows = [];
        _metrics = [];
        _rois = [];
        Groups.ReplaceAll([]);
        Lines.ReplaceAll([]);
        HasResults = false;
        StatusText = string.Empty;
        ErrorText = null;
        IsWorkingOutTruth = false;
        if (source is null)
        {
            EmptyText = emptyText;
            return WorkTask = Task.CompletedTask;
        }
        if (!TruthRois.IsAcrStyle(source.Phantom))
        {
            EmptyText = NotAcrText;
            return WorkTask = Task.CompletedTask;
        }
        EmptyText = string.Empty;
        SelectedFamily = ProtocolFamilyChoice.ForPreset(source.PresetName);
        if (!IsActive)
        {
            _pending = true;
            StatusText = "The true values are worked out when this tab is shown.";
            return WorkTask = Task.CompletedTask;
        }
        return WorkTask = LoadAsync(source, _work.Token);
    }

    private CancellationToken CurrentToken() => (_work ??= new CancellationTokenSource()).Token;

    /// <summary>
    /// Reads the reconstruction and measures it (estimates first), then has the reference image made as a "Reference image" simulation
    /// job and measures again with the true values. What is already known is kept (Retry starts from what is missing). Every failure is
    /// logged and shown with Retry; this task never faults.
    /// </summary>
    private async Task LoadAsync(GroundTruthSource source, CancellationToken token)
    {
        // Reading DICOM, the pipeline and the measures can fail in many ways; whatever it is, it is logged and the tab offers Retry.
        if (await AttemptAsync(() => LoadCoreAsync(source, token), FailedFallback) is { } message) Fail(message);
    }

    private async Task LoadCoreAsync(GroundTruthSource source, CancellationToken token)
    {
        try
        {
            if (_measured is not { } measured)
            {
                StatusText = ReadingText;
                measured = await Task.Run(() => ReadVolume(source.Folder, token), token);
                if (token.IsCancellationRequested) return;
                _measured = measured;
                await MeasureAsync(source, measured, null, token);
            }
            if (_reference is null && !await MakeReferenceAsync(source, measured, token)) return;
            // Both volumes known but the shown results are not of them (a measurement failed): Retry measures again (A24-04).
            if (_shown != (SelectedPreset.Preset, _reference is not null)) await MeasureAsync(source, measured, _reference, token);
            StatusText = string.Empty;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // a newer reconstruction, or the screen closed
        }
    }

    /// <summary>What the tab says after its prefix when a failure has no plainer message.</summary>
    private const string FailedFallback = "the details are in the log.";

    /// <summary>The reference image as a background job, with its progress and Cancel; false when it was cancelled (Retry offered).</summary>
    private async Task<bool> MakeReferenceAsync(GroundTruthSource source, CtImageVolume measured, CancellationToken token)
    {
        StatusText = ReferenceText;
        ReferenceProgressText = string.Empty;
        _lastPercent = -1;
        IsWorkingOutTruth = true;
        _referenceCancel?.Dispose();
        _referenceCancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var request = GroundTruth.ReferenceRequest(source.Request);
            var reference = await SimulationJobs.RunBackground<CtImageVolume>(SimulationJobKind.ReferenceImage, source.StudyUid, source.StudyName,
                (progress, t) => RunReference(request, new CallbackProgress<PipelineProgress>(p =>
                {
                    progress.Report(p);
                    ShowProgress(p);
                }), t), _referenceCancel.Token);
            if (token.IsCancellationRequested) return false;
            if (reference is null)
            {
                StatusText = string.Empty;
                ErrorText = CancelledText;
                return false;
            }
            _reference = reference;
            await MeasureAsync(source, measured, reference, token);
            return true;
        }
        finally
        {
            IsWorkingOutTruth = false;
        }
    }

    /// <summary>The reference job's progress, posted to the UI thread when its whole percent changes.</summary>
    private void ShowProgress(PipelineProgress p)
    {
        var percent = (int)Math.Round(100.0 * (p.StageIndex + p.Fraction) / Math.Max(1, p.StageCount));
        if (Interlocked.Exchange(ref _lastPercent, percent) == percent) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (IsWorkingOutTruth) ReferenceProgressText = string.Create(CultureInfo.CurrentCulture, $"{percent} %");
        });
    }

    /// <summary>A measurement that is not part of a load (another ROI preset): a failure is shown with Retry, never left unobserved.</summary>
    private async Task Guarded(Task work)
    {
        if (await AttemptAsync(() => IgnoringCancel(work), FailedFallback) is { } message) Fail(message);
    }

    private static async Task IgnoringCancel(Task work)
    {
        try
        {
            await work;
        }
        catch (OperationCanceledException)
        {
            // a newer reconstruction, or the screen closed
        }
    }

    /// <summary>A failure (already logged by <see cref="ViewModelBase.AttemptAsync"/>): the tab says what went wrong and offers Retry.</summary>
    private void Fail(string message)
    {
        StatusText = string.Empty;
        ErrorText = FailedPrefix + message;
    }

    private async Task MeasureAsync(GroundTruthSource source, CtImageVolume measured, CtImageVolume? reference, CancellationToken token)
    {
        var version = ++_measureVersion;
        var preset = SelectedPreset.Preset;
        var request = source.Request;
        var (rois, rows, metrics) = await Task.Run(() =>
        {
            var r = TruthRois.For(source.Phantom, request.Placement, preset);
            var t = GroundTruth.Measure(r, measured, reference, roi => roi.RegionId is { } region
                ? GroundTruth.SpectrumEstimateHu(source.Phantom, request.Materials, region, request.Kv) : null);
            var m = AcrCtMetrics.Compute(new AcrMetricInputs(source.Phantom, request.Placement, measured, reference,
                request.SliceThicknessMm ?? measured.SliceThicknessMm, preset, CtAcquisitionPipeline.EffectiveSliceProfileSamples(request) > 1, request.Recipe.QuantumNoise));
            return (r, t, m);
        }, token);
        if (BeforeMeasurementShown is { } hold) await hold(preset);
        // Only the latest measurement lands: an older one (another ROI preset chosen meanwhile) is dropped.
        if (token.IsCancellationRequested || version != _measureVersion) return;
        (_rois, _rows, _metrics) = (rois, rows, metrics);
        _shown = (preset, reference is not null);
        Rejudge();
        HasResults = true;
        ShowRois?.Invoke(_rois, SelectedLine?.RoiId);
    }

    private void Rejudge()
    {
        OnPropertyChanged(nameof(CriteriaText));
        if (_metrics.Count == 0) return;
        var selected = SelectedLine?.Label;
        var built = GroundTruthLines.Build(_metrics, _rows, SelectedTable, SelectedFamily.Family);
        Groups.ReplaceAll(built);
        Lines.ReplaceAll(built.SelectMany(g => g.Lines));
        SelectedLine = selected is null ? null : Lines.FirstOrDefault(l => l.Label == selected);
    }

    /// <summary>One click on a window preset (400/0, 100/100, 100/0, 100/1100, 1000/0): the image takes that window.</summary>
    [RelayCommand(CanExecute = nameof(HasResults))]
    private void ApplyWindowPreset(AcrWindow? window)
    {
        if (window is not null) ApplyWindow?.Invoke(window);
    }

    /// <summary>Export CSV…: every line (test, measured, true, difference, limit, result) and every ROI (position, size, mean, SD, expected).</summary>
    [RelayCommand(CanExecute = nameof(HasResults))]
    private Task ExportCsv() => TryAsync("Export CSV", async () =>
    {
        if (await ChooseCsvFile("ground-truth.csv") is not { } file) return;
        await File.WriteAllTextAsync(file, Csv(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        NotifyUser("Export CSV", $"Saved to {file}");
    }, failure: "The CSV file could not be written.");

    /// <summary>The CSV text Export CSV… writes: quoted text; the ROI section holds invariant numbers, the Result section the text the table shows (current culture, with units).</summary>
    public string Csv()
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("Section,Group,Item,Measured,True,Difference,Limit,Result,Detail");
        foreach (var group in Groups)
            foreach (var line in group.Lines)
                sb.AppendLine(string.Join(",", Q("Result"), Q(group.Name), Q(line.Label), Q(line.MeasuredText), Q(line.TrueText), Q(line.DifferenceText),
                    Q(line.LimitText), Q(line.Verdict?.Label ?? string.Empty), Q(line.Detail)));
        sb.AppendLine();
        sb.AppendLine("ROI,Test,Z (mm),X (mm),Y (mm),Radius (mm),Area (mm2),Pixels,Mean (HU),SD (HU),Expected (HU),Expected from,Difference (HU)");
        foreach (var row in _rows)
        {
            var r = row.Roi;
            sb.AppendLine(string.Join(",", Q(r.Label), Q(r.Test.ToString()), F(r.ZMm), F(r.XMm), F(r.YMm), F(r.RadiusMm), F(Math.PI * r.RadiusMm * r.RadiusMm),
                (row.Measured?.Pixels ?? 0).ToString(c), F(row.Measured?.MeanHu), F(row.Measured?.SdHu), F(row.ExpectedHu),
                Q(row.ExpectedHu is null ? string.Empty : row.ExpectedFromReference ? "noise-free reconstruction" : "spectrum estimate"), F(row.DifferenceHu)));
        }
        sb.AppendLine();
        sb.AppendLine(string.Join(",", Q("Criteria"), Q(SelectedTable.KeyAtVersion), Q(SelectedFamily.Label), Q("ROI preset"), Q(SelectedPreset.Label)));
        return sb.ToString();

        static string Q(string s) => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        string F(double? v) => v is { } x && double.IsFinite(x) ? x.ToString("0.###", c) : string.Empty;
    }

    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (_notify is not null) _notify(title, message, success);
        else base.NotifyUser(title, message, success);
    }

    private static CtImageVolume DefaultRunReference(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress, CancellationToken token)
    {
        using var runner = new PipelineSimulationRunner(ComputeOptions.Default, DiskStageCache.For(SimulationStore.Default).Hold());
        return runner.Run(request, progress, token).Volume;
    }

    private static async Task<string?> PickCsvAsync(string suggested)
    {
        if (ImageSeriesPicker.MainTopLevel() is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export the ground truth as CSV", SuggestedFileName = suggested, DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        return file?.TryGetLocalPath();
    }

    public void Dispose()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = null;
        _referenceCancel?.Dispose();
        _referenceCancel = null;
    }
}
