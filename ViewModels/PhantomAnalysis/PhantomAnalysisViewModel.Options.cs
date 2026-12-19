using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus_2.Models;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>A number the user sets for an analysis (<see cref="QaOption"/>): shown as a box on the QA tab; Apply runs the analysis again.</summary>
public sealed partial class PhantomOptionRow(QaOption option) : ObservableObject
{
    public QaOption Option { get; } = option;
    public string Label => string.IsNullOrEmpty(Option.Unit) ? Option.Label : $"{Option.Label} ({Option.Unit})";
    public decimal Minimum => (decimal)Option.Minimum;
    public decimal Maximum => (decimal)Option.Maximum;
    public decimal Increment => (decimal)Option.Step;
    public string Tip => Option.Tip;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ChoiceIndex))]
    private decimal? _value = (decimal)option.Default;

    /// <summary>The value to analyse with: the box, clamped, else the default.</summary>
    public double Effective => Value is { } v ? Math.Clamp((double)v, Option.Minimum, Option.Maximum) : Option.Default;

    /// <summary>The texts of a choice option (B4.05: bright or dark markers); empty for a number.</summary>
    public IReadOnlyList<string> Choices => Option.Choices ?? [];

    /// <summary>A choice option shows a drop-down, a number a number box.</summary>
    public bool IsChoice => Option.Choices is { Count: > 0 };

    public bool IsNumber => !IsChoice;

    /// <summary>The chosen text's index (the value of a choice option).</summary>
    public int ChoiceIndex
    {
        get => (int)Math.Round(Effective);
        set
        {
            if (value >= 0) Value = value;
        }
    }
}

/// <summary>One map of an analysis (<see cref="QaGridMap"/>) as the shared heat map's content and scale.</summary>
public sealed record PhantomMapView(string Title, HeatMapData Data, HeatMapScale Scale, string Legend)
{
    public static PhantomMapView From(QaGridMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var c = CultureInfo.CurrentCulture;
        var cells = map.Values.Select((row, r) => (IReadOnlyList<HeatMapCell?>)row.Select((v, col) => v is { } value
            ? new HeatMapCell(value, value.ToString("0.0", c), $"x {map.Columns[col]}, y {map.Rows[r]} mm: {value.ToString("0.00", c)} {map.Unit}")
            : null).ToList()).ToList();
        string good = map.GoodUpTo.ToString("0.##", c), warn = map.WarnUpTo.ToString("0.##", c);
        var scale = new HeatMapScale([
            new HeatMapBand(map.GoodUpTo, HeatTone.Ok, $"Up to {good} {map.Unit}"),
            new HeatMapBand(map.WarnUpTo, HeatTone.Warn, $"Up to {warn} {map.Unit}"),
            new HeatMapBand(double.MaxValue, HeatTone.Bad, $"Over {warn} {map.Unit}")]);
        return new PhantomMapView(map.Title, new HeatMapData(map.Rows, map.Columns, cells), scale,
            $"Green up to {good} {map.Unit}, amber up to {warn} {map.Unit}, red above; rows front (top) to back, columns right to left as on an axial image; labels are the grid's nominal x and y in mm.");
    }
}

// Analysis options (the AEC curve's reference WED, the d′ task), the curves an analysis draws (B4.02) and the comparison with the other
// units of the same make and model (B4.02).
public sealed partial class PhantomAnalysisViewModel
{
    private IReadOnlyList<PhantomHistoryPoint>? _peers;

    public ObservableCollection<PhantomOptionRow> OptionRows { get; } = new();
    public bool HasOptions => OptionRows.Count > 0;

    /// <summary>The curves of the analysis shown (the AEC curve), as charts.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCurves))]
    private IReadOnlyList<XyChart> _curves = [];

    public bool HasCurves => Curves.Count > 0;

    /// <summary>The maps of the analysis shown (B4.05: one per axial plane of the grid) and the one on screen.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMaps))]
    private IReadOnlyList<PhantomMapView> _maps = [];

    [ObservableProperty] private PhantomMapView? _selectedMap;

    public bool HasMaps => Maps.Count > 0;

    /// <summary>Shows the maps of a result, the middle one first (the plane through the centre).</summary>
    private void ShowMaps(IReadOnlyList<QaGridMap> maps)
    {
        Maps = maps.Select(PhantomMapView.From).ToList();
        SelectedMap = Maps.Count == 0 ? null : Maps[Maps.Count / 2];
    }

    /// <summary>Reads the newest analysis of each other unit of the same make and model (tests set their own).</summary>
    public Func<ImageSeries, string, IReadOnlyList<PhantomHistoryPoint>> ReadPeers { get; set; } = PhantomAnalysisHistory.SameModel;

    /// <summary>The option values the next analysis runs with.</summary>
    private IReadOnlyDictionary<string, double> OptionValues() => OptionRows.ToDictionary(r => r.Option.Id, r => r.Effective);

    /// <summary>
    /// The option boxes of the analyzer, with the values a kept analysis ran with, else the ones the account last applied with this
    /// analyzer (a phantom's definition, B4.05, is entered once).
    /// </summary>
    private void RebuildOptions(IReadOnlyDictionary<string, double>? kept)
    {
        kept ??= _analyzer is { Options.Count: > 0 } a ? PhantomAnalysisChoicesStore.LoadOptions(a.Id) : null;
        OptionRows.Clear();
        foreach (var option in _analyzer?.Options ?? [])
        {
            var row = new PhantomOptionRow(option);
            if (kept is not null && kept.TryGetValue(option.Id, out var v) && double.IsFinite(v)) row.Value = (decimal)Math.Clamp(v, option.Minimum, option.Maximum);
            OptionRows.Add(row);
        }
        OnPropertyChanged(nameof(HasOptions));
    }

    /// <summary>Apply: the analysis again with the option values in the boxes.</summary>
    [RelayCommand]
    private void ApplyOptions()
    {
        if (_analyzer is not null) PhantomAnalysisChoicesStore.SaveOptions(_analyzer.Id, OptionValues());
        if (CanAnalyse()) Start();
    }

    /// <summary>The measured values of the result shown, by test.</summary>
    private Dictionary<string, double> MeasuredNow() =>
        _result?.Metrics.Where(m => m.Measured is { } v && double.IsFinite(v) && !m.Manual).ToDictionary(m => m.Test, m => m.Measured!.Value)
        ?? new Dictionary<string, double>();

    /// <summary>Reads the same-model units' analyses of the saved series shown, off the UI thread, then shows them on the lines.</summary>
    private async Task LoadPeersAsync(ImportedSeries series, IPhantomAnalyzer analyzer, CancellationToken token)
    {
        _peers = null;
        if (_pane?.SavedSeries is not { } saved) return;
        var peers = await Task.Run(() => ReadPeers(saved, analyzer.Id), token);
        if (token.IsCancellationRequested || !ReferenceEquals(series, _series)) return;
        _peers = peers;
        if (peers.Count > 0) Rejudge();
    }

    /// <summary>The line with the same-model comparison, when Show history is on and another unit of the model has the reading.</summary>
    private PhantomAnalysisLine WithPeers(PhantomAnalysisLine line)
    {
        if (!ShowHistory || _peers is not { Count: > 0 } peers) return line;
        var values = peers.Select(p => p.Values.TryGetValue(line.Test, out var v) ? v : double.NaN).Where(double.IsFinite).OrderBy(v => v).ToList();
        if (values.Count == 0) return line;
        var c = CultureInfo.CurrentCulture;
        double median = values.Count % 2 == 1 ? values[values.Count / 2] : (values[values.Count / 2 - 1] + values[values.Count / 2]) / 2;
        string text = values.Count == 1
            ? $"Same model, 1 other unit: {median.ToString("0.##", c)}"
            : $"Same model, {values.Count} other units: median {median.ToString("0.##", c)} ({values[0].ToString("0.##", c)}–{values[^1].ToString("0.##", c)})";
        return line with { PeerText = text };
    }
}
