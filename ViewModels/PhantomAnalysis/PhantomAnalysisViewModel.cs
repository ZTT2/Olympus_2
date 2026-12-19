using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus.Simulation.Criteria;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>One station of the tab (Module 1–4): where the analysis put it and the "use the slice on screen" button.</summary>
public sealed partial class StationRow(StationInfo station, PhantomAnalysisViewModel owner) : ObservableObject
{
    public StationInfo Station { get; } = station;
    public string Label => Station.Label;

    [ObservableProperty] private string _stateText = "—";
    [ObservableProperty] private int? _viewerIndex;
    [ObservableProperty] private bool _isPinned;

    public bool HasSlice => ViewerIndex is not null;

    partial void OnViewerIndexChanged(int? value) => OnPropertyChanged(nameof(HasSlice));

    /// <summary>"Use the slice on screen as Module 2".</summary>
    public string UseTip => $"Use the slice on screen as {Label}";

    [RelayCommand]
    private void UseThisSlice() => owner.Pin(this);

    [RelayCommand]
    private void ClearPin() => owner.Unpin(this);

    [RelayCommand]
    private void GoTo() => owner.GoTo(this);
}

/// <summary>
/// The DICOM Viewer's Phantom analysis tab (glossary: Phantom analysis; ADD-015): for the active pane's series, finds the QA phantom
/// with the matching analyzer (<see cref="PhantomAnalyzers"/>), draws its ROIs as unsaved annotations, and judges the results against
/// the chosen criteria table and the unit's baseline. The work starts only when the tab is shown.
/// </summary>
public sealed partial class PhantomAnalysisViewModel : ViewModelBase, IDisposable
{
    public const string NoSeriesText = "Open a series of a QA phantom (the ACR CT phantom) to analyse it.";
    public const string NoAnalyzerText = "There is no phantom analysis for this kind of series yet (CT: the ACR CT phantom or a water phantom; MR: the ACR large or medium phantom; fluoroscopy: a test pattern image; ultrasound: a general-purpose phantom).";
    public const string NoCriteriaText = "No criteria table for this phantom: the test pages judge these values.";
    public const string ReadingText = "Reading the images…";
    public const string LocatingText = "Finding the phantom and measuring it…";
    public const string BaselineText = "Analysing the baseline series…";
    public const string FailedPrefix = "The analysis did not finish: ";
    public const string UnsavedBaselineText = "Save the series to a unit to compare it with that unit's baseline.";
    public const string IsBaselineText = "This series is the baseline for its scan setting.";
    public const string NoBaselineText = "No baseline is marked for this scan setting.";
    public const string BaselineNotASeriesFolderText = "The baseline is not compared: its stored folder is not the series' own folder in the Olympus data folder.";

    private ViewerPaneViewModel? _pane;
    private ImportedSeries? _series;
    private QaSeries? _input;
    private IPhantomAnalyzer? _analyzer;
    private PhantomAnalysisResult? _result;
    private CancellationTokenSource? _work;
    private readonly Dictionary<string, int> _pins = new();
    private readonly Dictionary<string, double> _confirmed = new();
    private Dictionary<string, double>? _baseline;
    private readonly List<(int Slice, Annotation Annotation, string RoiId)> _rois = [];
    private bool _isActive, _loadingSettings, _kept;

    /// <summary>True when results may be kept with a saved series (not a client's read-only viewer).</summary>
    public Func<bool> CanStore { get; set; } = () => true;

    /// <summary>Marks a pane's slices for saving (Keep ROIs); set by the viewer.</summary>
    public Action<ViewerPaneViewModel, IEnumerable<int>>? SaveSlices { get; set; }

    /// <summary>Builds the analysis input of a series (tests set their own).</summary>
    public Func<ImportedSeries, CancellationToken, QaSeries> ReadSeries { get; set; } = (s, ct) => PhantomQaSeries.From(s, cancellationToken: ct);

    /// <summary>Picks the file Export CSV… writes (tests set their own).</summary>
    public Func<string, Task<string?>> ChooseCsvFile { get; set; } = PickCsvAsync;

    public PhantomAnalysisViewModel()
    {
        _tables = CriteriaTables.ForModality("CT");
        _families = ProtocolFamilyChoice.All;
        _selectedTable = _tables.FirstOrDefault(t => t.KeyAtVersion == CriteriaTables.AcrCt2017) ?? _tables[0];
        _selectedFamily = ProtocolFamilyChoice.All[1];
        LoadSettings();
    }

    /// <summary>The criteria tables of the analyzer's modality.</summary>
    [ObservableProperty] private IReadOnlyList<CriteriaTable> _tables;

    /// <summary>The protocol families the analyzer's tables judge by.</summary>
    [ObservableProperty] private IReadOnlyList<ProtocolFamilyChoice> _families;

    /// <summary>Finds the other series of the viewer (the MRI analysis takes the study's sagittal localizer); set by the viewer.</summary>
    public Func<IEnumerable<ImportedSeries>> OtherSeries { get; set; } = () => [];

    [ObservableProperty] private CriteriaTable _selectedTable;
    [ObservableProperty] private ProtocolFamilyChoice _selectedFamily;
    [ObservableProperty] private IReadOnlyList<QaRoiPreset> _presets = [];
    [ObservableProperty] private QaRoiPreset? _selectedPreset;
    [ObservableProperty] private IReadOnlyList<QaWindow> _windows = [];
    [ObservableProperty] private string _analyzerName = string.Empty;

    /// <summary>The analyzers for the series' modality (CT: the ACR phantom and the water phantom); a choice shows when there are several.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanChooseAnalyzer))] private IReadOnlyList<IPhantomAnalyzer> _analyzers = [];

    /// <summary>The phantom analysed; picking another analyses the series again as that phantom.</summary>
    [ObservableProperty] private IPhantomAnalyzer? _selectedAnalyzer;

    public bool CanChooseAnalyzer => Analyzers.Count > 1;

    // The analyzer the user picked, and the series it was picked for (a new series chooses again).
    private string? _pickedAnalyzerId;
    private ImportedSeries? _pickedFor;
    private bool _settingAnalyzer;

    partial void OnSelectedAnalyzerChanged(IPhantomAnalyzer? value)
    {
        if (_settingAnalyzer || value is null || ReferenceEquals(value, _analyzer)) return;
        _pickedFor = _series;
        _pickedAnalyzerId = value.Id;
        _result = null;   // not the same-series rerun: start over with the other phantom
        Reset();
    }

    /// <summary>Baseline tolerances (the tests without an ACR limit), remembered per user.</summary>
    [ObservableProperty] private decimal _noiseTolerancePercent = (decimal)BaselineTolerances.Default.NoisePercent;
    [ObservableProperty] private decimal _resolutionToleranceLpPerCm = (decimal)BaselineTolerances.Default.ResolutionLpPerCm;

    public ObservableCollection<StationRow> Stations { get; } = new();
    public ObservableCollection<ManualRow> ManualRows { get; } = new();

    /// <summary>The numbers the analysis asks for (a detector analysis's air kerma, delay or threshold).</summary>
    public ObservableCollection<ParameterRow> ParameterRows { get; } = new();
    public bool HasParameterRows => ParameterRows.Count > 0;
    public ObservableCollection<PhantomAnalysisGroup> Groups { get; } = new();
    public ObservableCollection<PhantomAnalysisLine> Lines { get; } = new();

    [ObservableProperty] private PhantomAnalysisLine? _selectedLine;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCsvCommand), nameof(KeepRoisCommand), nameof(ApplyWindowPresetCommand), nameof(FillTestReadingsCommand))]
    [NotifyPropertyChangedFor(nameof(HasEmptyText))]
    private bool _hasResults;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _statusText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyText))]
    private string _emptyText = NoSeriesText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private string? _errorText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand), nameof(AnalyseCommand), nameof(FillTestReadingsCommand))]
    private bool _isWorking;

    /// <summary>How the phantom was found (rotation, reversed, the locator's notes).</summary>
    [ObservableProperty] private string _fitText = string.Empty;

    [ObservableProperty] private string _baselineStatusText = string.Empty;

    public bool HasStatus => StatusText.Length > 0;
    public bool HasError => ErrorText is not null;
    public bool HasEmptyText => !HasResults && EmptyText.Length > 0;
    public bool HasAnalyzer => _analyzer is not null;
    public bool HasManualRows => ManualRows.Count > 0;
    public string CriteriaText => HasCriteria ? $"Criteria: {SelectedTable.Name} · {SelectedFamily.Label}" : NoCriteriaText;

    /// <summary>A criteria table judges this analyzer's results (CT, MR); fluoroscopy and ultrasound have none, so the pickers hide.</summary>
    public bool HasCriteria => _analyzer is null || _analyzer.Families.Count > 0;

    /// <summary>The current analysis (tests await it).</summary>
    public Task WorkTask { get; private set; } = Task.CompletedTask;

    /// <summary>The tab is (or has been) on screen: the work starts only then. Once active it stays active.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (!value || _isActive) return;
            _isActive = true;
            Start();
        }
    }

    // ------------------------------------------------------------------ the pane

    /// <summary>Follows <paramref name="pane"/> (the viewer's active pane): a new series starts a new analysis.</summary>
    public void Attach(ViewerPaneViewModel? pane)
    {
        if (ReferenceEquals(pane, _pane)) return;
        if (_pane is not null) _pane.PropertyChanged -= OnPanePropertyChanged;
        RemoveRois();
        _pane = pane;
        if (_pane is not null) _pane.PropertyChanged += OnPanePropertyChanged;
        Reset();
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ViewerPaneViewModel.Series) or nameof(ViewerPaneViewModel.SavedSeries)) Reset();
    }

    private void Reset()
    {
        _work?.Cancel();
        OnPropertyChanged(nameof(CanFillTestReadings));
        FillTestReadingsCommand.NotifyCanExecuteChanged();
        if (_pane?.Series is { } shown && ReferenceEquals(shown, _series) && _result is not null)
        {
            // Same series (another pane, or it was just saved or marked as baseline): run again from the cached input, so the
            // ROIs are drawn on this pane and the result and baseline follow the saved series.
            _kept = false;
            Start();
            return;
        }
        _kept = false;
        _rois.Clear(); // the pane cleared them with its annotations
        _series = _pane?.Series;
        _input = null;
        _result = null;
        _baseline = null;
        _history = null;
        _pins.Clear();
        _confirmed.Clear();
        Groups.Clear();
        Lines.Clear();
        ManualRows.Clear();
        OnPropertyChanged(nameof(HasManualRows));
        ParameterRows.Clear();
        OnPropertyChanged(nameof(HasParameterRows));
        HasResults = false;
        ErrorText = null;
        StatusText = FitText = BaselineStatusText = string.Empty;
        var kept = _pane?.SavedSeries is { } savedSeries ? PhantomAnalysisStore.Load(savedSeries) : null;
        var candidates = PhantomAnalyzers.ForModality(_series?.Modality);
        _analyzer = _series is null ? null
            : (ReferenceEquals(_pickedFor, _series) ? candidates.FirstOrDefault(a => a.Id == _pickedAnalyzerId) : null)
              ?? PhantomAnalyzers.Choose(_series.Modality, _series.Description + " " + _pane?.SavedSeries?.ScanSetting, kept?.AnalyzerId,
                  _pane?.SavedSeries?.QcRecordId is not null);
        _settingAnalyzer = true;
        try
        {
            Analyzers = _series is null ? [] : candidates;
            SelectedAnalyzer = _analyzer;
        }
        finally
        {
            _settingAnalyzer = false;
        }
        OnPropertyChanged(nameof(HasAnalyzer));
        OnPropertyChanged(nameof(HasCriteria));
        RefreshWorksheet();   // the accepted series of this phantom's worksheet (PhantomAnalysisViewModel.Worksheet.cs)
        AnalyzerName = _analyzer?.Name ?? string.Empty;
        Presets = _analyzer?.RoiPresets ?? [];
        SelectedPreset = Presets.FirstOrDefault();
        Windows = _analyzer?.Windows ?? [];
        _loadingSettings = true;
        try
        {
            Tables = CriteriaTables.ForModality(_analyzer?.Modality ?? "CT");
            Families = _analyzer is null || _analyzer.Families.Count == 0 ? ProtocolFamilyChoice.All : _analyzer.Families.Select(ProtocolFamilyChoice.Of).ToList();
            var savedKey = _analyzer?.Modality == "CT" ? PhantomAnalysisChoicesStore.Load().CriteriaKey : null;
            SelectedTable = Tables.FirstOrDefault(t => t.KeyAtVersion == savedKey) ?? Tables.FirstOrDefault(t => t.KeyAtVersion == CriteriaTables.AcrCt2017)
                            ?? Tables.FirstOrDefault(t => t.KeyAtVersion == CriteriaTables.AcrMri2005) ?? Tables.FirstOrDefault() ?? SelectedTable;
            SelectedFamily = Families[0];
        }
        finally
        {
            _loadingSettings = false;
        }
        Stations.Clear();
        foreach (var s in _analyzer?.Stations ?? []) Stations.Add(new StationRow(s, this));
        EmptyText = _series is null ? NoSeriesText : _analyzer is null ? NoAnalyzerText : string.Empty;
        if (_series is not null && _analyzer?.Modality == "CT"
            && Families.FirstOrDefault(f => f.Family == PhantomAnalysisLines.GuessFamily(_series.Description + " " + _pane?.SavedSeries?.ScanSetting).Family) is { } guessed)
            SelectedFamily = guessed;
        if (_pane?.SavedSeries is { } saved && PhantomAnalysisStore.Load(saved) is { } stored && stored.AnalyzerId == _analyzer?.Id)
        {
            foreach (var (k, v) in stored.Pins) _pins[k] = v;
            foreach (var (k, v) in stored.Confirmed) _confirmed[k] = v;
            if (Presets.FirstOrDefault(p => p.Id == stored.RoiPresetId) is { } preset) SelectedPreset = preset;
            if (Enum.TryParse<ProtocolFamily>(stored.Family, out var family) && Families.FirstOrDefault(f => f.Family == family) is { } choice)
            {
                _loadingSettings = true;
                try { SelectedFamily = choice; }
                finally { _loadingSettings = false; }
            }
        }
        Start();
    }

    private void Start()
    {
        if (!_isActive || _series is null || _analyzer is null) return;
        WorkTask = RunAsync();
    }

    // ------------------------------------------------------------------ analysis

    [RelayCommand(CanExecute = nameof(CanAnalyse))]
    private void Analyse() => Start();

    private bool CanAnalyse() => !IsWorking && HasAnalyzer;

    [RelayCommand(CanExecute = nameof(IsWorking))]
    private void Cancel() => _work?.Cancel();

    [RelayCommand(CanExecute = nameof(HasError))]
    private void Retry()
    {
        ErrorText = null;
        Start();
    }

    private async Task RunAsync()
    {
        _work?.Cancel();
        var cts = _work = new CancellationTokenSource();
        var token = cts.Token;
        var (series, analyzer) = (_series!, _analyzer!);
        var settings = new PhantomAnalysisSettings(SelectedPreset?.Id ?? string.Empty, new Dictionary<string, int>(_pins))
        {
            Parameters = PhantomAnalysisRunner.ParametersOf(_confirmed),
            PreviousExtras = analyzer.Parameters.Count > 0 && _pane?.SavedSeries is { } savedSeries
                ? PhantomAnalysisRunner.PreviousExtras(savedSeries, analyzer, BaselineSeries(savedSeries)) : new Dictionary<string, string>(),
        };
        ErrorText = null;
        IsWorking = true;
        try
        {
            if (await AttemptAsync(async () =>
                {
                    try
                    {
                        if (_input is null)
                        {
                            StatusText = ReadingText;
                            var input = await Task.Run(() => ReadSeries(series, token), token);
                            if (token.IsCancellationRequested) return;
                            _input = input;
                            if (analyzer.Modality != "CT" && analyzer.Families.Count > 0) SelectedFamily = ProtocolFamilyChoice.Of(analyzer.GuessFamily(input));
                        }
                        if (analyzer.CanAnalyse(_input) is { } reason)
                        {
                            EmptyText = reason;
                            StatusText = string.Empty;
                            return;
                        }
                        StatusText = LocatingText;
                        var inputs = await InputsAsync(series, analyzer, _input, token);
                        var result = await Task.Run(() => analyzer.Analyse(inputs, settings, token), token);
                        if (token.IsCancellationRequested || !ReferenceEquals(series, _series)) return;
                        Show(result);
                        Keep();
                        StatusText = string.Empty;
                        if (await AttemptAsync(() => LoadBaselineAsync(series, analyzer, token), "the details are in the log.") is { } why
                            && !token.IsCancellationRequested)
                        {
                            StatusText = string.Empty;
                            BaselineStatusText = "The baseline series could not be analysed: " + why;
                        }
                        if (!token.IsCancellationRequested)
                            await AttemptAsync(() => LoadHistoryAsync(series, analyzer, token), "the details are in the log.");
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        if (ReferenceEquals(cts, _work)) StatusText = string.Empty; // Cancel, or the page closed
                    }
                }, "the details are in the log.") is { } message && ReferenceEquals(cts, _work))
            {
                StatusText = string.Empty;
                ErrorText = FailedPrefix + message;
            }
        }
        finally
        {
            if (ReferenceEquals(cts, _work)) IsWorking = false;
        }
    }

    /// <summary>
    /// The analysis inputs: the shown series in the first role, and an optional one the analyzer wants (the MRI localizer) when the viewer
    /// holds a series of the same study that fits it.
    /// </summary>
    private async Task<PhantomAnalysisInputs> InputsAsync(ImportedSeries series, IPhantomAnalyzer analyzer, QaSeries input, CancellationToken token)
    {
        var all = new Dictionary<string, QaSeries> { [analyzer.Inputs[0].Id] = input };
        if (analyzer.Wants(Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.LocalizerRole))
        {
            string study = series.FrameCount > 0 ? series.FrameAt(0).Header.StudyUid : string.Empty;
            var candidates = OtherSeries().Where(s => !ReferenceEquals(s, series) && s.FrameCount > 0).ToList();
            // reading the candidates' frame geometry opens their files: off the UI thread
            var localizer = await Task.Run(() => candidates.FirstOrDefault(s => s.FrameAt(0).Header.StudyUid == study && PhantomQaSeries.IsSagittalLocalizer(s)), token);
            if (localizer is not null)
                all[Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.LocalizerRole] = await Task.Run(() => ReadSeries(localizer, token), token);
        }
        if (analyzer.Wants(Olympus.PhantomQa.Nm.RegistrationAnalyzer.CtRole))
        {
            // the registration compares the emission volume with the CT of the same study: the longest CT series the viewer holds
            string study = series.FrameCount > 0 ? series.FrameAt(0).Header.StudyUid : string.Empty;
            var ct = await Task.Run(() => OtherSeries().Where(s => !ReferenceEquals(s, series) && s.FrameCount >= 3 && string.Equals(s.Modality, "CT", StringComparison.OrdinalIgnoreCase)
                && s.FrameAt(0).Header.StudyUid == study).OrderByDescending(s => s.FrameCount).FirstOrDefault(), token);
            if (ct is not null) all[Olympus.PhantomQa.Nm.RegistrationAnalyzer.CtRole] = await Task.Run(() => ReadSeries(ct, token), token);
        }
        if (analyzer.Wants(QaRoles.Second))
        {
            // a second acquisition of the same images (a repeat of the coil check, the door-open noise scan): another series of the study with the same matrix and
            // image count, the nearest by series number after this one, else before it
            string study = series.FrameCount > 0 ? series.FrameAt(0).Header.StudyUid : string.Empty;
            var second = await Task.Run(() =>
            {
                var own = series.FrameCount > 0 ? series.FrameAt(0).Header : null;
                int ownNumber = own?.SeriesNumber ?? 0;
                return OtherSeries().Where(s => !ReferenceEquals(s, series) && s.FrameCount == series.FrameCount && s.FrameCount > 0
                        && string.Equals(s.Modality, series.Modality, StringComparison.OrdinalIgnoreCase)
                        && s.FrameAt(0).Header is { } h && h.StudyUid == study && h.Image is { } i && own?.Image is { } o && i.Rows == o.Rows && i.Columns == o.Columns)
                    .OrderBy(s => Math.Abs((s.FrameAt(0).Header.SeriesNumber ?? 0) - ownNumber) + ((s.FrameAt(0).Header.SeriesNumber ?? 0) < ownNumber ? 0.5 : 0)).FirstOrDefault();
            }, token);
            if (second is not null) all[QaRoles.Second] = await Task.Run(() => ReadSeries(second, token), token);
        }
        return new PhantomAnalysisInputs(all);
    }

    private void Show(PhantomAnalysisResult result)
    {
        _result = result;
        // the ACR MRI analysis found the large or the medium phantom: judge it by that phantom's table
        if (result.Readings.TryGetValue(Olympus.PhantomQa.Mr.AcrMriLargeAnalyzer.PhantomDiameterReading, out var nominal)
            && CriteriaTables.ForPhantomDiameter(nominal) is { } key && SelectedTable?.KeyAtVersion != key
            && Tables.FirstOrDefault(t => t.KeyAtVersion == key) is { } table)
            SelectedTable = table;
        if (result.Windows.Count > 0) Windows = result.Windows;
        foreach (var row in Stations)
        {
            var fit = result.Fit.Stations.FirstOrDefault(s => s.Station == row.Station.Id);
            row.ViewerIndex = fit?.ViewerIndex;
            row.IsPinned = fit?.State == StationState.Pinned;
            row.StateText = fit is null ? "—" : fit.State switch
            {
                StationState.Found => $"Found · image {fit.ViewerIndex + 1}",
                StationState.Placed => $"Placed by spacing · image {fit.ViewerIndex + 1}",
                StationState.Pinned => $"Your choice · image {fit.ViewerIndex + 1}",
                _ => fit.Note ?? "Not in this series",
            };
        }
        // The slice strip marks the stations found (DCM.12).
        if (_pane is not null)
            _pane.StationSlices = Stations.Where(s => s.ViewerIndex is not null)
                .GroupBy(s => s.ViewerIndex!.Value).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(s => s.Label)));
        var notes = new List<string>();
        // a rotation means something for a phantom in a volume (CT, MRI), not on a projection image
        if (_analyzer?.Modality is "CT" or "MR" && result.Fit.Stations.Any(s => s.State != StationState.Missing))
            notes.Add(string.Create(CultureInfo.CurrentCulture, $"Rotation {result.Fit.RotationDeg:+0.0;−0.0;0.0}°"));
        notes.AddRange(result.Fit.Notes);
        FitText = string.Join(" · ", notes);
        ManualRows.Clear();
        foreach (var m in result.Metrics.Where(m => m.Manual && m.Missing is null))
            ManualRows.Add(new ManualRow(m.Test, m.Label, m.Unit, _confirmed.TryGetValue(m.Test, out var c) ? c : m.Measured, this)
                { IsConfirmed = _confirmed.ContainsKey(m.Test) });
        OnPropertyChanged(nameof(HasManualRows));
        ParameterRows.Clear();
        foreach (var p in _analyzer?.Parameters ?? [])
        {
            bool typed = _confirmed.TryGetValue(PhantomAnalysisRunner.ParameterPrefix + p.Id, out var typedValue);
            ParameterRows.Add(new ParameterRow(p, typed ? typedValue : p.Default, typed, this));
        }
        OnPropertyChanged(nameof(HasParameterRows));
        EmptyText = result.Metrics.Count == 0 ? result.Fit.Notes.LastOrDefault() ?? NoAnalyzerText : string.Empty;
        HasResults = result.Metrics.Count > 0;
        Rejudge();
        DrawRois();
    }

    private void Rejudge()
    {
        OnPropertyChanged(nameof(CriteriaText));
        if (_result is null) return;
        string? selected = SelectedLine?.Test;
        Groups.Clear();
        Lines.Clear();
        var tolerances = new BaselineTolerances((double)NoiseTolerancePercent, (double)ResolutionToleranceLpPerCm);
        foreach (var group in PhantomAnalysisLines.Build(_result.Metrics, _baseline, _confirmed, HasCriteria ? SelectedTable : null, SelectedFamily.Family, tolerances))
        {
            var shown = group with { Lines = group.Lines.Select(WithHistory).ToList() };
            Groups.Add(shown);
            foreach (var line in shown.Lines) Lines.Add(line);
        }
        SelectedLine = selected is null ? null : Lines.FirstOrDefault(l => l.Test == selected);
    }

    partial void OnSelectedTableChanged(CriteriaTable value)
    {
        Rejudge();
        SaveSettings();
    }

    partial void OnSelectedFamilyChanged(ProtocolFamilyChoice value)
    {
        Rejudge();
        if (!_loadingSettings && !IsWorking) Keep();   // the family decides which test row the readings fill
    }

    partial void OnNoiseTolerancePercentChanged(decimal value)
    {
        Rejudge();
        SaveSettings();
    }

    partial void OnResolutionToleranceLpPerCmChanged(decimal value)
    {
        Rejudge();
        SaveSettings();
    }

    partial void OnSelectedPresetChanged(QaRoiPreset? value)
    {
        if (_result is not null && value is not null) Start();
    }

    partial void OnSelectedLineChanged(PhantomAnalysisLine? value)
    {
        if (value is null || _pane is null) return;
        _pane.SetWindow(new WindowLevel(value.Window.Level, value.Window.Width), notify: true);
        var roi = _result?.Rois.FirstOrDefault(r => r.Id == value.RoiId);
        var station = roi is null ? null : _result!.Fit.Stations.FirstOrDefault(s => s.Station == roi.Station);
        if (station?.ViewerIndex is { } index) _pane.ShowSlice(index, notify: true);
        if (_rois.FirstOrDefault(r => r.RoiId == value.RoiId).Annotation is { } drawn) _pane.Selected = drawn;
    }

    internal void Pin(StationRow row)
    {
        if (_pane is null) return;
        _pins[row.Station.Id] = _pane.SliceIndex;
        Start();
    }

    internal void Unpin(StationRow row)
    {
        if (_pins.Remove(row.Station.Id)) Start();
    }

    internal void GoTo(StationRow row)
    {
        if (row.ViewerIndex is { } index) _pane?.ShowSlice(index, notify: true);
    }

    /// <summary>Keeps (or, with null, clears) a typed number of the analysis and measures again with it.</summary>
    internal void SetParameter(string id, double? value)
    {
        string key = PhantomAnalysisRunner.ParameterPrefix + id;
        if (value is { } v) _confirmed[key] = v;
        else _confirmed.Remove(key);
        Start();
    }

    internal void Confirm(string test, double value)
    {
        _confirmed[test] = value;
        Rejudge();
        Keep();
    }

    // ------------------------------------------------------------------ ROIs

    private void DrawRois()
    {
        RemoveRois();
        if (_pane?.Series is not { } series || _result is null || _kept) return;
        foreach (var roi in _result.Rois)
        {
            if (_result.Fit.Stations.FirstOrDefault(s => s.Station == roi.Station)?.ViewerIndex is not { } index) continue;
            if (RoiAnnotation(series, index, roi) is not { } a) continue;
            _pane.AnnotationsOf(index).Add(a);
            _rois.Add((index, a, roi.Id));
            if (index == _pane.SliceIndex) _pane.Remeasure(a);
        }
    }

    private void RemoveRois()
    {
        if (_pane is not null)
            foreach (var (_, a, _) in _rois.Where(r => r.Annotation.IsTransient)) _pane.Remove(a);
        _rois.Clear();
    }

    /// <summary>The ROI's pixel-centre convention: pixel (0, 0)'s centre is at (0.5, 0.5) on the canvas.</summary>
    private const double PixelCentre = 0.5;

    /// <summary>Keep ROIs: the analysis ROIs become ordinary measurements, saved with a saved series.</summary>
    [RelayCommand(CanExecute = nameof(HasResults))]
    private void KeepRois()
    {
        if (_pane is null || _rois.Count == 0) return;
        foreach (var (_, a, _) in _rois) a.IsTransient = false;
        SaveSlices?.Invoke(_pane, _rois.Select(r => r.Slice).Distinct().ToList());
        _rois.Clear();
        _kept = true;
        NotifyUser("Keep ROIs", "The ROIs are now measurements of this series.");
    }

    // ------------------------------------------------------------------ keeping and the baseline

    private void Keep()
    {
        if (_pane?.SavedSeries is not { } saved || _result is null || _analyzer is null || !CanStore() || _pane.HasShiftedSlices) return;
        var stored = Stored(_analyzer.Id, SelectedPreset?.Id, _pins, _result, _confirmed) with { Family = HasCriteria ? SelectedFamily.Family.ToString() : null };
        if (stored.Measured.Count == 0) return;
        if (PhantomAnalysisStore.CanKeepWith(saved)) PhantomAnalysisStore.Save(saved, stored);
        else ErrorText = PhantomAnalysisStore.NotASeriesFolderMessage;   // a stored folder from a restored database that isn't the series' own
    }

    private static StoredPhantomAnalysis Stored(string analyzerId, string? presetId, IReadOnlyDictionary<string, int> pins, PhantomAnalysisResult result,
        IReadOnlyDictionary<string, double> confirmed) => PhantomAnalysisRunner.ToStored(analyzerId, presetId, pins, result, confirmed);

    private async Task LoadBaselineAsync(ImportedSeries series, IPhantomAnalyzer analyzer, CancellationToken token)
    {
        if (_pane?.SavedSeries is not { } saved)
        {
            BaselineStatusText = UnsavedBaselineText;
            return;
        }
        var baseline = BaselineSeries(saved);
        if (baseline is null || baseline.Id == saved.Id)
        {
            BaselineStatusText = baseline is null ? NoBaselineText : IsBaselineText;
            return;
        }
        var stored = PhantomAnalysisStore.Load(baseline);
        if (stored?.AnalyzerId != analyzer.Id)
        {
            if (ImageSeriesManager.SeriesFolder(baseline) is not { } folder)   // a stored folder from a restored database is read only when it is the series' own
            {
                BaselineStatusText = BaselineNotASeriesFolderText;
                return;
            }
            StatusText = BaselineText;
            var scan = await DicomSeriesLoader.ScanAsync([folder], null, token);
            // the largest series of that modality (as opening a saved series does): never a topogram
            var other = scan.Series.Where(s => string.Equals(s.Modality, series.Modality, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => s.FrameCount).FirstOrDefault();
            StatusText = string.Empty;
            if (other is null)
            {
                BaselineStatusText = "The baseline's images are not on this computer.";
                return;
            }
            var preset = SelectedPreset?.Id ?? string.Empty;
            var result = await Task.Run(() => analyzer.Analyse(PhantomAnalysisInputs.Of(analyzer.Inputs[0].Id, ReadSeries(other, token)),
                PhantomAnalysisSettings.For(preset), token), token);
            stored = Stored(analyzer.Id, preset, new Dictionary<string, int>(), result, new Dictionary<string, double>());
            if (stored.Measured.Count == 0)
            {
                BaselineStatusText = "The phantom was not found in the baseline series; open it and analyse it there.";
                return;
            }
            if (CanStore()) PhantomAnalysisStore.Save(baseline, stored);
        }
        if (token.IsCancellationRequested || !ReferenceEquals(series, _series)) return;
        _baseline = stored.Measured.Concat(stored.Confirmed).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Last().Value);
        BaselineStatusText = string.Create(CultureInfo.CurrentCulture, $"Baseline: {baseline.AcquisitionDate:d} ({baseline.ScanSetting})");
        Rejudge();
    }

    // ------------------------------------------------------------------ filling the test's readings

    /// <summary>
    /// Set when the viewer was opened from a testing dialog: fills that test session's readings from a saved series' analysis (glossary:
    /// Phantom reading fill). Null on the DICOM Viewer page, where there is no test to fill.
    /// </summary>
    public Func<ImageSeries, Task>? FillTestReadings
    {
        get => _fillTestReadings;
        set
        {
            _fillTestReadings = value;
            OnPropertyChanged(nameof(CanFillTestReadings));
            FillTestReadingsCommand.NotifyCanExecuteChanged();
        }
    }

    private Func<ImageSeries, Task>? _fillTestReadings;

    /// <summary>The Fill test readings button shows: the viewer belongs to a test and the series is saved.</summary>
    public bool CanFillTestReadings => FillTestReadings is not null && _pane?.SavedSeries is not null;

    private bool CanFill() => CanFillTestReadings && HasResults && !IsWorking;

    [RelayCommand(CanExecute = nameof(CanFill))]
    private Task FillTestReadingsAsync() => TryAsync("Fill test readings", async () =>
    {
        if (_pane?.SavedSeries is not { } saved || FillTestReadings is not { } fill) return;
        Keep();   // the fill reads what is kept beside the series: the family and confirmed values as shown here
        await fill(saved);
    });

    /// <summary>The unit's baseline for a series' scan setting (tests set their own).</summary>
    public Func<ImageSeries, ImageSeries?> BaselineSeries { get; set; } = s => ImageSeriesManager.BaselineFor(s.UnitId, s.ScanSetting);

    // ------------------------------------------------------------------ window presets, CSV

    [RelayCommand(CanExecute = nameof(HasResults))]
    private void ApplyWindowPreset(QaWindow? window)
    {
        if (window is not null) _pane?.SetWindow(new WindowLevel(window.Level, window.Width), notify: true);
    }

    [RelayCommand(CanExecute = nameof(HasResults))]
    private Task ExportCsv() => TryAsync("Export CSV", async () =>
    {
        if (await ChooseCsvFile("phantom-analysis.csv") is not { } file) return;
        await File.WriteAllTextAsync(file, Csv(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        NotifyUser("Export CSV", $"Saved to {file}");
    }, failure: "The CSV file could not be written.");

    /// <summary>The CSV text Export CSV… writes: every line, every station, every ROI and the choices.</summary>
    public string Csv()
    {
        var c = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("Section,Group,Item,Measured,Limit,Baseline,Result,Detail");
        foreach (var line in Lines)
            sb.AppendLine(string.Join(",", Q("Result"), Q(line.Group), Q(line.Label), Q(line.MeasuredText), Q(line.LimitText), Q(line.BaselineText),
                Q(line.Verdict?.Label ?? string.Empty), Q(line.Detail)));
        sb.AppendLine();
        sb.AppendLine("Station,State,Image");
        foreach (var s in Stations) sb.AppendLine(string.Join(",", Q(s.Label), Q(s.StateText), s.ViewerIndex is { } i ? (i + 1).ToString(c) : string.Empty));
        sb.AppendLine();
        sb.AppendLine("ROI,Station,Z (mm),X (mm),Y (mm),Radius (mm),Area (mm2)");
        foreach (var r in _result?.Rois ?? [])
            sb.AppendLine(string.Join(",", Q(r.Label), Q(r.Station), F(r.ZMm), F(r.XMm), F(r.YMm), F(r.RadiusMm), F(Math.PI * r.RadiusMm * r.RadiusMm)));
        sb.AppendLine();
        sb.AppendLine(string.Join(",", Q("Analysis"), Q(AnalyzerName), Q("Criteria"), Q(SelectedTable.KeyAtVersion), Q(SelectedFamily.Label),
            Q("ROI sizes"), Q(SelectedPreset?.Label ?? string.Empty), Q("Fit"), Q(FitText)));
        return sb.ToString();

        static string Q(string s) => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        string F(double v) => double.IsFinite(v) ? v.ToString("0.###", c) : string.Empty;
    }

    private static async Task<string?> PickCsvAsync(string suggested)
    {
        if (ImageSeriesPicker.MainTopLevel() is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export the phantom analysis as CSV", SuggestedFileName = suggested, DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
        });
        return file?.TryGetLocalPath();
    }

    // ------------------------------------------------------------------ per-user settings

    private void LoadSettings()
    {
        _loadingSettings = true;
        var choices = PhantomAnalysisChoicesStore.Load();
        if (choices.CriteriaKey is { } key && Tables.FirstOrDefault(t => t.KeyAtVersion == key) is { } table) SelectedTable = table;
        if (choices.NoiseTolerancePercent is { } noise) NoiseTolerancePercent = noise;
        if (choices.ResolutionToleranceLpPerCm is { } res) ResolutionToleranceLpPerCm = res;
        _loadingSettings = false;
    }

    private void SaveSettings()
    {
        if (!_loadingSettings && (_analyzer is null || _analyzer.Modality == "CT"))
            PhantomAnalysisChoicesStore.Save(new PhantomAnalysisChoices(SelectedTable.KeyAtVersion, NoiseTolerancePercent, ResolutionToleranceLpPerCm));
    }

    public void Dispose()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = null;
        if (_pane is not null) _pane.PropertyChanged -= OnPanePropertyChanged;
    }
}
