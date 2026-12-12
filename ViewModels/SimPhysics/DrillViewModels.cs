using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models.Training;

namespace Olympus_2.ViewModels.SimPhysics;

/// <summary>What every drill hands the page when it finishes: the drill kind (<see cref="DrillKinds"/>), the score 0–100 and pass or not.</summary>
public delegate void DrillFinished(string drill, double score, bool passed);

/// <summary>A value offered in a list with its label (a ComboBox shows the label).</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

/// <summary>The ROI placement drill (SPH.04): place each ROI of a procedure; the drill shows the allowed area and how far off each was.</summary>
public sealed partial class RoiDrillViewModel : ObservableObject
{
    private readonly DrillFinished _finished;
    private readonly List<RoiPlacement> _placed = [];
    private IReadOnlyList<RoiTarget> _targets = [];

    public RoiDrillViewModel(DrillFinished finished)
    {
        _finished = finished;
        Start();
    }

    public static IReadOnlyList<Choice<RoiProcedure>> Procedures { get; } = Enum.GetValues<RoiProcedure>().Select(p => new Choice<RoiProcedure>(p, RoiDrill.Label(p))).ToList();
    public TrainingImage Image { get; } = TrainingImages.Make(ArtifactKind.None, 0, 7);
    public ObservableCollection<string> Results { get; } = new();

    [ObservableProperty] private Choice<RoiProcedure> _procedure = Procedures[0];
    [ObservableProperty] private IReadOnlyList<ImageMark> _marks = [];
    [ObservableProperty] private string _prompt = string.Empty;
    [ObservableProperty] private string? _rule;
    [ObservableProperty] private string? _scoreText;

    public string ProcedureLabel(RoiProcedure p) => RoiDrill.Label(p);

    partial void OnProcedureChanged(Choice<RoiProcedure> value) => Start();

    [RelayCommand]
    private void Start()
    {
        _targets = RoiDrill.Targets(Procedure.Value, Image);
        _placed.Clear();
        Results.Clear();
        ScoreText = null;
        Marks = [];
        Next();
    }

    private void Next()
    {
        if (_placed.Count < _targets.Count)
        {
            var t = _targets[_placed.Count];
            Prompt = $"Click where the {t.Name.ToLowerInvariant()} goes ({_placed.Count + 1} of {_targets.Count}).";
            Rule = t.Rule;
            return;
        }

        var score = RoiDrill.Score(_placed);
        Prompt = "Done. Start again or pick another procedure.";
        ScoreText = string.Create(CultureInfo.CurrentCulture, $"{_placed.Count(p => p.Inside)} of {_placed.Count} inside the allowed area ({score:0} %).");
        _finished(DrillKinds.Roi, score, score >= 80);
    }

    /// <summary>Places the current ROI at a point in image pixels (the image view's click).</summary>
    [RelayCommand]
    private void Place(Point point)
    {
        if (_placed.Count >= _targets.Count) return;
        var target = _targets[_placed.Count];
        var placement = RoiDrill.Place(target, Image, point.X, point.Y);
        _placed.Add(placement);
        Results.Add(placement.Text);
        var marks = Marks.ToList();
        marks.Add(new ImageMark(target.X, target.Y, target.AllowedRadius, "Ok", Dashed: true));
        marks.Add(new ImageMark(point.X, point.Y, target.RoiRadius, placement.Inside ? "ChartSeries1" : "Bad"));
        Marks = marks;
        Next();
    }
}

/// <summary>One step of a drift criterion: the image (when the criterion has one), the value and its verdict.</summary>
public sealed record DriftStepRow(DriftStep Step, TrainingImage? Image)
{
    public string Title => $"{Step.Fraction * 100:0} %";
    public string Verdict => Step.Verdict;
    public string Tone => Step.Fraction < 1 ? "Ok" : Step.Fraction > 1 ? "Bad" : "Warn";
    public bool HasImage => Image is not null;
}

/// <summary>"What drift looks like" (SPH.05): a criterion at 50, 100 and 150 % of its limit, and a weekly series with the week drift is flagged.</summary>
public sealed partial class DriftDrillViewModel : ObservableObject
{
    public DriftDrillViewModel() => Update();

    public static IReadOnlyList<DriftCriterion> Criteria => ToleranceDrift.All;

    [ObservableProperty] private DriftCriterion _criterion = ToleranceDrift.All[0];
    [ObservableProperty] private IReadOnlyList<DriftStepRow> _steps = [];
    [ObservableProperty] private IReadOnlyList<double> _series = [];
    [ObservableProperty] private string _seriesText = string.Empty;

    public string LimitText => $"Limit: {Criterion.LimitText}";

    partial void OnCriterionChanged(DriftCriterion value)
    {
        Update();
        OnPropertyChanged(nameof(LimitText));
    }

    private void Update()
    {
        Steps = ToleranceDrift.Steps(Criterion).Select(s => new DriftStepRow(s,
            Criterion.Artifact is { } kind ? TrainingImages.Make(kind, ToleranceDrift.ImageStrength(Criterion, s), 11) : null)).ToList();
        var series = ToleranceDrift.Series(Criterion);
        Series = series.Values;
        SeriesText = series.Text;
    }
}

/// <summary>The dose calculation drill (SPH.06): a generated question, the typed answer with its unit, and the working.</summary>
public sealed partial class DoseDrillViewModel : ObservableObject
{
    private readonly DrillFinished _finished;
    private readonly Func<int> _seed;

    public DoseDrillViewModel(DrillFinished finished, Func<int> seed)
    {
        _finished = finished;
        _seed = seed;
        NewQuestion();
    }

    public static IReadOnlyList<Choice<DoseDrillKind>> Kinds { get; } = DoseDrills.Kinds.Select(k => new Choice<DoseDrillKind>(k, DoseDrills.Label(k))).ToList();

    [ObservableProperty] private Choice<DoseDrillKind> _kind = Kinds[0];
    [ObservableProperty] private DoseQuestion? _question;
    [ObservableProperty] private string? _typed;
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] private bool _isRight;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck))] private bool _isChecked;

    public bool CanCheck => !IsChecked;

    partial void OnKindChanged(Choice<DoseDrillKind> value) => NewQuestion();

    [RelayCommand]
    private void NewQuestion()
    {
        Question = DoseDrills.Make(Kind.Value, _seed());
        Typed = null;
        ResultText = null;
        IsChecked = false;
    }

    [RelayCommand]
    private void Check()
    {
        if (Question is null || IsChecked) return;
        var check = DoseDrills.Check(Question, Typed);
        if (check.Value is null)
        {
            ResultText = check.Message;
            return;
        }

        IsChecked = true;
        IsRight = check.Right;
        ResultText = check.Message;
        _finished(DrillKinds.Dose, check.Right ? 100 : 0, check.Right);
    }
}

/// <summary>One wall of the barrier drill with the trainee's pick and, once checked, the result.</summary>
public sealed partial class BarrierWallRow(DrillWall wall) : ObservableObject
{
    public DrillWall Wall { get; } = wall;
    public string Name => Wall.Name;
    public string Facts => string.Create(CultureInfo.CurrentCulture,
        $"{Wall.Beyond} · d = {Wall.DistanceM:0.0} m · T = {Wall.Occupancy:0.###} · P = {Wall.DesignGoalMgyPerWeek:0.##} mGy/week");
    public static IReadOnlyList<double> Sizes => BarrierDrill.SheetSizes;
    [ObservableProperty] private double _pick;
    [ObservableProperty] private string? _result;
    [ObservableProperty] private string _tone = "Neutral";
    [ObservableProperty] private bool _isWeakest;
}

/// <summary>The shielding barrier drill (SPH.07): pick a lead thickness per wall; the Shielding engine checks it and names the weakest wall.</summary>
public sealed partial class BarrierDrillViewModel : ObservableObject
{
    private readonly DrillFinished _finished;
    private readonly Func<int> _seed;
    private DrillRoom _room = BarrierDrill.Make(1);

    public BarrierDrillViewModel(DrillFinished finished, Func<int> seed)
    {
        _finished = finished;
        _seed = seed;
        NewRoom();
    }

    public ObservableCollection<BarrierWallRow> Walls { get; } = new();

    [ObservableProperty] private string _roomText = string.Empty;
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck))] private bool _isChecked;

    public bool CanCheck => !IsChecked;

    [RelayCommand]
    private void NewRoom()
    {
        _room = BarrierDrill.Make(_seed());
        RoomText = $"Radiographic room ({_room.Distribution}), {_room.PatientsPerWeek} patients a week, {_room.Kvp} kVp. " +
                   "Secondary barriers (leakage and side-scatter). Pick the lead each wall needs.";
        Walls.Clear();
        foreach (var w in _room.Walls) Walls.Add(new BarrierWallRow(w));
        ResultText = null;
        IsChecked = false;
    }

    [RelayCommand]
    private void Check()
    {
        if (IsChecked) return;
        var result = BarrierDrill.Check(_room, Walls.Select(w => w.Pick).ToList());
        for (var i = 0; i < Walls.Count; i++)
        {
            var c = result.Walls[i];
            var row = Walls[i];
            row.Result = string.Create(CultureInfo.CurrentCulture, $"Needs {c.RequiredMm:0.00} mm; you picked {BarrierDrill.SizeText(c.PickedMm)}.") +
                         (c.Enough ? c.Smallest ? " Right." : " Enough, but a thinner sheet would do." : " Not enough.");
            row.Tone = c.Enough ? c.Smallest ? "Ok" : "Warn" : "Bad";
            row.IsWeakest = ReferenceEquals(c, result.Weakest);
        }

        ResultText = $"Weakest wall: {result.Weakest.Wall.Name} ({result.Weakest.Wall.Beyond}). " +
                     string.Create(CultureInfo.CurrentCulture, $"Score {result.Score:0} %.");
        IsChecked = true;
        _finished(DrillKinds.Barrier, result.Score, result.Passed && result.Score >= 75);
    }
}

/// <summary>The test-equipment mistake gallery (SPH.08): pick the wrong line of the data as entered.</summary>
public sealed partial class MeterDrillViewModel : ObservableObject
{
    private readonly DrillFinished _finished;

    public MeterDrillViewModel(DrillFinished finished)
    {
        _finished = finished;
        _case = MeterMistakes.All[0];
    }

    public static IReadOnlyList<MeterCase> Cases => MeterMistakes.All;

    [ObservableProperty] private MeterCase _case;
    [ObservableProperty] private MeterLine? _selectedLine;
    [ObservableProperty] private string? _resultText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanCheck))] private bool _isChecked;
    [ObservableProperty] private bool _isRight;

    public bool CanCheck => !IsChecked && SelectedLine is not null;

    partial void OnCaseChanged(MeterCase value)
    {
        SelectedLine = null;
        ResultText = null;
        IsChecked = false;
    }

    partial void OnSelectedLineChanged(MeterLine? value) => OnPropertyChanged(nameof(CanCheck));

    [RelayCommand]
    private void Check()
    {
        if (!CanCheck) return;
        IsChecked = true;
        IsRight = MeterMistakes.IsRight(Case, Case.Lines.ToList().IndexOf(SelectedLine!));
        var wrong = Case.Lines[Case.MistakeIndex];
        ResultText = (IsRight ? "Right. " : $"Not this line. The mistake is \"{wrong.Label}\". ") + Case.Explanation;
        _finished(DrillKinds.Meter, IsRight ? 100 : 0, IsRight);
    }

    [RelayCommand]
    private void NextCase()
    {
        var i = MeterMistakes.All.ToList().IndexOf(Case);
        Case = MeterMistakes.All[(i + 1) % MeterMistakes.All.Count];
    }
}

/// <summary>The report-writing drill (SPH.09): draft findings and recommendations; the list of required items fills in as they are covered.</summary>
public sealed partial class ReportDrillViewModel : ObservableObject
{
    private readonly DrillFinished _finished;

    public ReportDrillViewModel(DrillFinished finished)
    {
        _finished = finished;
        _set = ReportDrill.All[0];
        Update();
    }

    public static IReadOnlyList<ReportDrillSet> Sets => ReportDrill.All;

    [ObservableProperty] private ReportDrillSet _set;
    [ObservableProperty] private string? _findings;
    [ObservableProperty] private string? _recommendations;
    [ObservableProperty] private IReadOnlyList<ReportCheckItem> _items = [];
    [ObservableProperty] private string _scoreText = string.Empty;
    [ObservableProperty] private string? _resultText;

    partial void OnSetChanged(ReportDrillSet value)
    {
        Findings = null;
        Recommendations = null;
        ResultText = null;
        Update();
    }

    partial void OnFindingsChanged(string? value) => Update();
    partial void OnRecommendationsChanged(string? value) => Update();

    private void Update()
    {
        Items = ReportDrill.Check(Set, Findings, Recommendations);
        ScoreText = $"{Items.Count(i => i.Done)} of {Items.Count} items covered";
    }

    [RelayCommand]
    private void Submit()
    {
        var score = ReportDrill.Score(Items);
        var passed = score >= 100;
        ResultText = passed ? "Complete: every failed test is named with its value, limit and an action." :
            string.Create(CultureInfo.CurrentCulture, $"{score:0} % covered. The unticked items are still missing.");
        _finished(DrillKinds.Report, score, passed);
    }
}
