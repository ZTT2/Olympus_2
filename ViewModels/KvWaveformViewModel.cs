using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One measure of the kV waveform viewer ("Ripple", "3.1 %").</summary>
public sealed record WaveformMeasureRow(string Label, string Value, string Hint);

/// <summary>
/// The kV waveform viewer (B3.26, b2 #13): a meter's waveform export drawn as a curve, with the plateau's mean and peak kV, the ripple,
/// the rise time, the exposure time and the spikes and dropouts (<see cref="KvWaveforms.Measure"/>). Attach to Test saves the file on
/// the chosen test and writes the measures in its notes.
/// </summary>
public sealed partial class KvWaveformViewModel : ViewModelBase
{
    /// <summary>The chart draws at most this many samples (every n-th one); the measures use them all.</summary>
    internal const int MaxChartPoints = 600;

    private readonly DialogManager? _dialog;

    public KvWaveformViewModel(DialogManager? dialog, string fileName, KvWaveform wave, IReadOnlyList<TestEntryViewModel> targets)
    {
        _dialog = dialog;
        FileName = fileName;
        Targets = targets;
        _target = targets.FirstOrDefault(t => LooksLikeKvTest(t.Name)) ?? (targets.Count == 1 ? targets[0] : null);
        _timeUnit = wave.TimeUnit;
        Show(wave);
    }

    public string FileName { get; }
    public KvWaveform Wave { get; private set; } = null!;
    public WaveformMeasures Measures { get; private set; } = null!;
    public string Lead { get; private set; } = string.Empty;
    public IReadOnlyList<WaveformMeasureRow> Rows { get; private set; } = [];

    /// <summary>The unit the file's time column is read in; changing it reads the times again.</summary>
    [ObservableProperty] private string _timeUnit;

    public IReadOnlyList<string> TimeUnits => KvWaveforms.TimeUnits;

    /// <summary>"The file does not say the time unit: read as ms." when it was guessed, else empty.</summary>
    public string TimeUnitNote => Wave.TimeUnitAssumed ? $"The file does not say the time unit: read as {Wave.TimeUnit}. Change it if the times look wrong." : string.Empty;
    public bool HasTimeUnitNote => Wave.TimeUnitAssumed;

    partial void OnTimeUnitChanged(string value)
    {
        if (Wave is not null && value != Wave.TimeUnit && KvWaveforms.TimeUnits.Contains(value)) Show(Wave.WithTimeUnit(value));
    }

    private void Show(KvWaveform wave)
    {
        Wave = wave;
        Measures = KvWaveforms.Measure(wave);
        var duration = wave.Count > 1 ? wave.TimeMs[^1] - wave.TimeMs[0] : 0;
        Lead = $"{FileName} · {wave.Count.ToString("N0", CultureInfo.CurrentCulture)} samples over {duration.ToString("0.#", CultureInfo.CurrentCulture)} ms";
        Rows =
        [
            new("Mean kV", Measures.MeanText, "Over the plateau, spikes left out"),
            new("Peak kV", Measures.PeakText, "Highest plateau sample, spikes left out"),
            new("Ripple", Measures.RippleText, "(max − min) ÷ max over the plateau"),
            new("Rise time", Measures.RiseText, "10 % to 90 % of the mean kV; — when the record starts after the rise"),
            new("Exposure time", Measures.ExposureText, "At " + Measures.ExposureBasis)
        ];
        BuildChart();
        foreach (var name in new[] { nameof(Wave), nameof(Measures), nameof(Lead), nameof(Rows), nameof(Series), nameof(XAxes), nameof(YAxes),
                     nameof(EventsText), nameof(HasEvents), nameof(Summary), nameof(TimeUnitNote), nameof(HasTimeUnitNote), nameof(ChartNote), nameof(HasDoseRate) })
            OnPropertyChanged(name);
    }
    public string EventsText => Measures.EventsText;
    public bool HasEvents => Measures.Events.Count > 0;
    public string WarningsText => string.Join(Environment.NewLine, Wave.Warnings);
    public bool HasWarnings => Wave.Warnings.Count > 0;

    /// <summary>The tests the file can be attached to (the session's editable tests).</summary>
    public IReadOnlyList<TestEntryViewModel> Targets { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanAttach))] [NotifyCanExecuteChangedFor(nameof(AttachCommand))] private TestEntryViewModel? _target;

    public bool CanAttach => Target is not null;

    public string Summary => KvWaveforms.Summary(Measures);

    public ISeries[] Series { get; private set; } = [];
    public Axis[] XAxes { get; private set; } = [];
    public Axis[] YAxes { get; private set; } = [];
    public bool HasDoseRate => Wave.HasDoseRate;
    public string ChartNote => Wave.HasDoseRate
        ? $"kV in the main colour; dose rate{(Wave.DoseRateUnit is { } u ? $" ({u})" : string.Empty)} scaled to the peak kV, in the second colour."
        : "kV against time; the file has no dose rate.";

    private void BuildChart()
    {
        var step = Math.Max(1, (int)Math.Ceiling(Wave.Count / (double)MaxChartPoints));
        var indices = Enumerable.Range(0, Wave.Count).Where(i => i % step == 0).ToList();
        var series = new List<ISeries> { ChartStyle.Line("kV", indices.Select(i => (double?)Wave.Kv[i]), showPoints: false) };
        if (Wave.DoseRate is { } rate && KvWaveforms.RobustTop(rate) is var top && top > 0 && KvWaveforms.RobustTop(Wave.Kv) is var kvTop)
        {
            // drawn on the kV scale so that both share one axis: the shape (and the 50 % crossings) is what matters
            var scale = kvTop / top;
            series.Add(ChartStyle.Line("Dose rate", indices.Select(i => (double?)(rate[i] * scale)), ChartStyle.PaletteColor(1), showPoints: false));
        }
        Series = series.ToArray();
        var times = indices.Select(i => Wave.TimeMs[i]).ToArray();
        XAxes = [ChartStyle.Axis(labeler: v => v >= 0 && v < times.Length ? times[(int)v].ToString("0", CultureInfo.CurrentCulture) + " ms" : string.Empty)];
        YAxes = [ChartStyle.Axis(labeler: v => v.ToString("0", CultureInfo.CurrentCulture) + " kV")];
    }

    /// <summary>A test whose name says it measures the tube voltage or its waveform.</summary>
    internal static bool LooksLikeKvTest(string name) =>
        name.Contains("waveform", StringComparison.OrdinalIgnoreCase) || name.Contains("kV", StringComparison.Ordinal)
        || name.Contains("tube voltage", StringComparison.OrdinalIgnoreCase);

    [RelayCommand(CanExecute = nameof(CanAttach))]
    private void Attach() => _dialog?.Close(this, new CloseDialogOptions { Success = true });

    [RelayCommand]
    private void Cancel() => _dialog?.Close(this, new CloseDialogOptions { Success = false });
}
