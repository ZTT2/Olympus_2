using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Training;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>One test of the QC bench: the trainee's reading and verdict, and the score once checked.</summary>
public sealed partial class BenchItemRow(BenchItem item) : ObservableObject
{
    public BenchItem Item { get; } = item;
    public string Test => Item.Test;
    public string Limit => Item.LimitText;
    public static IReadOnlyList<string> Verdicts { get; } = ["Pass", "Fail"];
    [ObservableProperty] private string? _reading;
    [ObservableProperty] private string? _verdict;
    [ObservableProperty] private string? _result;
    [ObservableProperty] private string _tone = "Neutral";

    public double? ReadingValue =>
        double.TryParse(Reading?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}

/// <summary>
/// The virtual QC bench (SPH.02): a daily CT test on a simulated CT with a hidden fault. Each click on the image places an ROI and lists its
/// mean and SD; the trainee types the three readings, calls each test pass or fail, and Score me compares them with the truth.
/// </summary>
public sealed partial class BenchViewModel : ObservableObject
{
    private readonly DrillFinished _finished;
    private readonly Func<int> _seed;
    private QcBench _bench = QcBench.Make(1);

    public BenchViewModel(DrillFinished finished, Func<int> seed)
    {
        _finished = finished;
        _seed = seed;
        NewUnit();
    }

    public ObservableCollection<BenchItemRow> Items { get; } = new();
    public ObservableCollection<string> Measurements { get; } = new();

    [ObservableProperty] private TrainingImage? _image;
    [ObservableProperty] private IReadOnlyList<ImageMark> _marks = [];
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] private string? _faultText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanScore))] private bool _isScored;

    public bool CanScore => !IsScored;

    /// <summary>The ROI radius a click places, in image pixels (the uniformity procedure's ROI).</summary>
    public double RoiRadius => _bench.Image.PhantomRadius * 0.1;

    [RelayCommand]
    private void NewUnit()
    {
        _bench = QcBench.Make(_seed());
        Image = _bench.Image;
        Marks = [];
        Measurements.Clear();
        Items.Clear();
        foreach (var item in _bench.Items) Items.Add(new BenchItemRow(item));
        ResultText = null;
        FaultText = null;
        PracticeProblem = null;
        IsScored = false;
    }

    /// <summary>Places an ROI at a point in image pixels and lists its reading.</summary>
    [RelayCommand]
    private void Measure(Point point)
    {
        var r = TrainingImages.Measure(_bench.Image, point.X, point.Y, RoiRadius);
        Measurements.Add(string.Create(CultureInfo.CurrentCulture, $"ROI {Measurements.Count + 1}: mean {r.Mean:0.0} HU, SD {r.Sd:0.0} HU"));
        Marks = [.. Marks, new ImageMark(point.X, point.Y, RoiRadius, "ChartSeries1")];
    }

    [RelayCommand]
    private void ClearRois()
    {
        Marks = [];
        Measurements.Clear();
    }

    [RelayCommand]
    private void Score()
    {
        if (IsScored) return;
        var scores = _bench.Score(Items.Select(i => i.ReadingValue).ToList(),
            Items.Select(i => i.Verdict is null ? (bool?)null : i.Verdict == "Pass").ToList());
        for (var i = 0; i < Items.Count; i++)
        {
            Items[i].Result = scores[i].Text;
            Items[i].Tone = scores[i].ReadingRight && scores[i].VerdictRight ? "Ok" : scores[i].ReadingRight || scores[i].VerdictRight ? "Warn" : "Bad";
        }

        var total = QcBench.Total(scores);
        ResultText = string.Create(CultureInfo.CurrentCulture, $"Score {total:0} %.");
        FaultText = "What the unit had: " + _bench.FaultText;
        IsScored = true;
        _finished(DrillKinds.Bench, total, total >= 80);
    }

    /// <summary>Opens a practice test in the real testing dialog and returns why it could not open (null: it opened). The page sets it.</summary>
    public Func<PracticeCheck, string?>? OpenPractice { get; init; }

    [ObservableProperty] private string? _practiceProblem;

    /// <summary>
    /// Practice in Testing Dialog (SPH.02): the same simulated unit in the real testing dialog on the CT suite, as a trial run (nothing
    /// is saved). Score Me there scores the dialog's results against this bench's truth and records the drill once, as Score me here does.
    /// </summary>
    [RelayCommand]
    private void PracticeInTestingDialog()
    {
        if (IsScored || OpenPractice is null) return;
        var bench = _bench;
        var check = new PracticeCheck
        {
            Title = "Practice test · simulated CT with a hidden fault (or none)",
            Truths = PracticeTests.TruthsFor(bench),
            Reveal = bench.FaultText,
            Notes = Measurements.ToList(),
            Scored = total => PracticeScored(bench, total)
        };
        PracticeProblem = OpenPractice(check);
    }

    private void PracticeScored(QcBench bench, double total)
    {
        if (IsScored || !ReferenceEquals(bench, _bench)) return;
        ResultText = string.Create(CultureInfo.CurrentCulture, $"Score {total:0} % in the testing dialog.");
        FaultText = "What the unit had: " + bench.FaultText;
        IsScored = true;
        _finished(DrillKinds.Bench, total, total >= PracticeTests.PassMark);
    }
}

/// <summary>A wall of the survey room in the design comparison shown after Mark leak.</summary>
public sealed record SurveyWallRow(SurveyWall Wall)
{
    public string Name => $"{Wall.Name} ({Wall.Beyond})";
    public string Design => Wall.DesignMm.ToString("0.0", CultureInfo.CurrentCulture) + " mm";
    public string Actual => Wall.ActualMm.ToString("0.0", CultureInfo.CurrentCulture) + " mm";
    public string Tone => Wall.IsWeak ? "Bad" : "Ok";
    public string State => Wall.IsWeak ? "Less lead than designed" : "As designed";
}

/// <summary>
/// The virtual room survey walk-through (SPH.19): the room on the Shielding page's floor plan canvas; each click outside takes a survey
/// meter reading, readings above the limit show red; Mark leak names the weak wall, then the walls are compared with the design.
/// </summary>
public sealed partial class SurveyViewModel : ObservableObject
{
    private readonly DrillFinished _finished;
    private readonly Func<int> _seed;
    private RoomSurvey _survey = RoomSurvey.Make(1);

    public SurveyViewModel(DrillFinished finished, Func<int> seed)
    {
        _finished = finished;
        _seed = seed;
        NewRoom();
    }

    public ObservableCollection<SurveyReading> Readings { get; } = new();
    public ObservableCollection<SurveyWallRow> Comparison { get; } = new();

    [ObservableProperty] private FloorplanModel _plan = new();
    [ObservableProperty] private IReadOnlyList<FloorplanMarker> _markers = [];
    [ObservableProperty] private IReadOnlyList<string> _wallNames = [];
    [ObservableProperty] private string? _selectedWall;
    [ObservableProperty] private string? _lastReadingText;
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanMark))] private bool _isMarked;

    public string LimitText => string.Create(CultureInfo.CurrentCulture,
        $"Beam on, phantom in the beam. Action level {_survey.LimitMicroSvPerHour:0.0} µSv/h. Click outside the room to take a reading.");

    public bool CanMark => !IsMarked;

    [RelayCommand]
    private void NewRoom()
    {
        _survey = RoomSurvey.Make(_seed());
        Plan = _survey.ToFloorplan();
        WallNames = _survey.Walls.Select(w => w.Name).ToList();
        SelectedWall = null;
        Readings.Clear();
        Comparison.Clear();
        Markers = [];
        LastReadingText = null;
        ResultText = null;
        IsMarked = false;
        OnPropertyChanged(nameof(LimitText));
    }

    /// <summary>Takes a reading where the floor plan was clicked (metres).</summary>
    [RelayCommand]
    private void Pick(FloorplanPick? pick)
    {
        if (pick is null) return;
        var reading = _survey.Read(Readings.Count + 1, pick.World.X, pick.World.Y);
        Readings.Add(reading);
        LastReadingText = "Last reading " + reading.Text[(reading.Text.IndexOf(' ', StringComparison.Ordinal) + 1)..];
        Markers = [.. Markers, new FloorplanMarker(reading.X, reading.Y, reading.Number.ToString(CultureInfo.CurrentCulture),
            reading.AboveLimit ? FloorplanMarkerState.Fail : FloorplanMarkerState.Pass)];
        if (reading.WallName is not null && SelectedWall is null && reading.AboveLimit) SelectedWall = reading.WallName;
    }

    [RelayCommand]
    private void MarkLeak()
    {
        if (IsMarked || SelectedWall is null) return;
        var right = _survey.IsLeak(SelectedWall);
        IsMarked = true;
        foreach (var w in _survey.Walls) Comparison.Add(new SurveyWallRow(w));
        var weak = _survey.WeakWall;
        ResultText = (right ? "Right: " : $"Not the {SelectedWall.ToLowerInvariant()}. ") +
                     string.Create(CultureInfo.CurrentCulture, $"The {weak.Name.ToLowerInvariant()} has {weak.ActualMm:0.0} mm of lead; the design asks for {weak.DesignMm:0.0} mm.") +
                     $" You took {Readings.Count} reading{(Readings.Count == 1 ? "" : "s")}.";
        _finished(DrillKinds.Survey, right ? 100 : 0, right);
    }
}
