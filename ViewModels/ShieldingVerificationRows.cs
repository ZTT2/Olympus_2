using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
///     Calls <c>onChanged</c> on the target whenever the colour theme changes, without keeping the target alive.
///     <see cref="ThemeService.Changed"/> is static, so a strong subscription would keep every editor that was ever
///     opened. When the target has been collected the subscription removes itself at the next change.
///     Brush getters on view models read the theme when a binding evaluates them, so a view model that exposes them
///     re-raises their change on a theme change through this.
/// </summary>
public sealed class WeakThemeSubscription<T> where T : class
{
    private readonly WeakReference<T> _target;
    private readonly Action<T> _onChanged;

    public WeakThemeSubscription(T target, Action<T> onChanged)
    {
        _target = new WeakReference<T>(target);
        _onChanged = onChanged;
        ThemeService.Changed += Handle;
    }

    /// <summary>Stops listening (a view model with a close hook calls this).</summary>
    public void Dispose() => ThemeService.Changed -= Handle;

    private void Handle()
    {
        if (_target.TryGetTarget(out var target)) _onChanged(target);
        else Dispose();
    }
}

/// <summary>Number entry and display for the verification editor (current culture first, then invariant).</summary>
public static class VerificationText
{
    /// <summary>Null for a blank field; <paramref name="valid"/> is false when the text isn't a number.</summary>
    public static double? Parse(string? text, out bool valid)
    {
        valid = true;
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) ||
            double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            return d;
        valid = false;
        return null;
    }

    public static double? Parse(string? text) => Parse(text, out _);

    public static string? Format(double? value) => value?.ToString("0.####", CultureInfo.CurrentCulture);

    /// <summary>A reading or other quantity for display: 3 significant figures, "—" when unknown.</summary>
    public static string Show(double? value, string? unit = null)
    {
        if (value is not { } v) return "—";
        var text = v == 0 ? "0"
            : Math.Abs(v) >= 1000 ? v.ToString("#,0", CultureInfo.CurrentCulture)
            : Math.Abs(v) >= 100 ? v.ToString("0", CultureInfo.CurrentCulture)
            : Math.Abs(v) >= 10 ? v.ToString("0.#", CultureInfo.CurrentCulture)
            : Math.Abs(v) >= 0.01 ? v.ToString("0.###", CultureInfo.CurrentCulture)
            : v.ToString("0.###E+0", CultureInfo.CurrentCulture);
        return string.IsNullOrEmpty(unit) ? text : $"{text} {unit}";
    }

    public static FloorplanMarkerState StateFor(string? result, bool hasReadings) => result switch
    {
        VerificationResults.Pass => FloorplanMarkerState.Pass,
        VerificationResults.Fail => FloorplanMarkerState.Fail,
        _ when !hasReadings => FloorplanMarkerState.Pending,
        VerificationResults.Inconclusive or VerificationResults.Incomplete => FloorplanMarkerState.Warning,
        _ => FloorplanMarkerState.Pending
    };
}

/// <summary>
/// One measurement point in the verification editor: the readings as typed, and the live result worked out by
/// <see cref="ShieldingVerificationCalculator.EvaluatePoint"/> each time anything changes.
/// </summary>
public partial class VerificationPointViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Func<bool> _isReadOnly;
    private bool _loading;

    public VerificationPointViewModel(ShieldingVerificationPoint point, VerificationBarrierViewModel barrier, Action changed,
        Func<bool>? isReadOnly = null)
    {
        Point = point;
        Barrier = barrier;
        _changed = changed;
        _isReadOnly = isReadOnly ?? (() => false);
        _loading = true;
        Label = point.Label;
        SourceDistanceText = VerificationText.Format(point.SourceDistance);
        DetectorDistanceText = VerificationText.Format(point.DetectorDistance);
        OpenDistanceText = VerificationText.Format(point.OpenDistance);
        OpenReadingText = VerificationText.Format(point.OpenReading);
        ShieldedReadingText = VerificationText.Format(point.ShieldedReading);
        PointBackgroundText = VerificationText.Format(point.PointBackground);
        CountTimeText = VerificationText.Format(point.CountTimeSeconds);
        Notes = point.Notes;
        _loading = false;
        Photos = new PhotoListViewModel(barrier.Context, PhotoOwnerKinds.Point, barrier.Key, point.PointKey);
    }

    public ShieldingVerificationPoint Point { get; }
    public VerificationBarrierViewModel Barrier { get; }

    /// <summary>Photos of this point (Phase 8).</summary>
    public PhotoListViewModel Photos { get; }

    /// <summary>The point's number on the floorplan (1, 2 …, across the whole verification).</summary>
    [ObservableProperty] private int _number;

    [ObservableProperty] private string? _label;
    [ObservableProperty] private string? _sourceDistanceText;
    [ObservableProperty] private string? _detectorDistanceText;
    [ObservableProperty] private string? _openDistanceText;
    [ObservableProperty] private string? _openReadingText;
    [ObservableProperty] private string? _shieldedReadingText;
    [ObservableProperty] private string? _pointBackgroundText;
    [ObservableProperty] private string? _countTimeText;
    [ObservableProperty] private string? _notes;

    // Live results
    [ObservableProperty] private string _expectedOpenText = "—";
    [ObservableProperty] private string _transmissionText = "—";
    [ObservableProperty] private string _inferredText = "—";
    [ObservableProperty] private string _specifiedText = "—";
    [ObservableProperty] private string? _result;
    [ObservableProperty] private string? _resultReason;
    [ObservableProperty] private string? _warningsText;
    [ObservableProperty] private FloorplanMarkerState _state;

    public bool HasWarnings => !string.IsNullOrWhiteSpace(WarningsText);

    /// <summary>The editor is locked (signed, or the user can't edit); raised again through <see cref="RefreshAccess"/>.</summary>
    public bool IsReadOnly => _isReadOnly();

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        Photos.RefreshAccess();
    }

    public IBrush ResultBrush => FloorplanMarkerRenderer.BrushFor(State);
    public IBrush ResultForegroundBrush => FloorplanMarkerRenderer.ForegroundFor(State);

    /// <summary>The theme changed: the brushes come from the theme when read, so bindings read them again.</summary>
    public void RefreshThemeBrushes()
    {
        OnPropertyChanged(nameof(ResultBrush));
        OnPropertyChanged(nameof(ResultForegroundBrush));
    }
    partial void OnStateChanged(FloorplanMarkerState value)
    {
        OnPropertyChanged(nameof(ResultBrush));
        OnPropertyChanged(nameof(ResultForegroundBrush));
    }

    public bool IsOnFloorplan => Point.X is not null && Point.Y is not null;
    public bool HasReadings => Point.OpenReading is not null || Point.ShieldedReading is not null;
    public string DisplayName => string.IsNullOrWhiteSpace(Label) ? $"Point {Number.ToString(CultureInfo.CurrentCulture)}" : Label!;
    public string PositionText => IsOnFloorplan ? $"#{Number.ToString(CultureInfo.CurrentCulture)} on the floorplan" : "Not on the floorplan";

    partial void OnNumberChanged(int value)
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(PositionText));
    }

    partial void OnWarningsTextChanged(string? value) => OnPropertyChanged(nameof(HasWarnings));

    partial void OnLabelChanged(string? value) { Point.Label = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Edited(); }
    partial void OnSourceDistanceTextChanged(string? value) { Point.SourceDistance = VerificationText.Parse(value); Edited(); }
    partial void OnDetectorDistanceTextChanged(string? value) { Point.DetectorDistance = VerificationText.Parse(value); Edited(); }
    partial void OnOpenDistanceTextChanged(string? value) { Point.OpenDistance = VerificationText.Parse(value); Edited(); }
    partial void OnOpenReadingTextChanged(string? value) { Point.OpenReading = VerificationText.Parse(value); Edited(); }
    partial void OnShieldedReadingTextChanged(string? value) { Point.ShieldedReading = VerificationText.Parse(value); Edited(); }
    partial void OnPointBackgroundTextChanged(string? value) { Point.PointBackground = VerificationText.Parse(value); Edited(); }
    partial void OnCountTimeTextChanged(string? value) { Point.CountTimeSeconds = VerificationText.Parse(value); Edited(); }
    partial void OnNotesChanged(string? value) { Point.Notes = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); Edited(); }

    private void Edited()
    {
        OnPropertyChanged(nameof(DisplayName));
        if (!_loading) _changed();
    }

    /// <summary>The first field whose text isn't a number, or null.</summary>
    public string? InvalidField()
    {
        foreach (var (name, text) in new[]
                 {
                     ("source → barrier", SourceDistanceText), ("barrier → detector", DetectorDistanceText), ("open distance", OpenDistanceText),
                     ("open reading", OpenReadingText), ("shielded reading", ShieldedReadingText), ("point background", PointBackgroundText),
                     ("count time", CountTimeText)
                 })
        {
            VerificationText.Parse(text, out var valid);
            if (!valid) return $"{Barrier.Label}, {DisplayName}: the {name} \"{text}\" isn't a number.";
        }

        return null;
    }

    /// <summary>Shows a fresh evaluation (expected open reading, transmission, lead equivalents, result).</summary>
    public void Show(PointEvaluation e, string? readingUnit, string? energyLabel)
    {
        ExpectedOpenText = VerificationText.Show(e.ExpectedOpenReading, readingUnit);
        TransmissionText = e.Transmission is { } b ? (e.BelowDetection ? "≤ " : "") + VerificationText.Show(b) : "—";
        InferredText = e.InferredLeadEquivalent is { } inferred ? $"{(e.BelowDetection ? "≥ " : "")}{inferred:0.00} mm Pb" : "—";
        SpecifiedText = e.SpecifiedLeadEquivalent is { } spec ? $"{spec:0.00} mm Pb" : "—";
        if (energyLabel is not null && e.InferredLeadEquivalent is not null) InferredText += $" ({energyLabel})";
        Result = e.Result;
        ResultReason = e.Reason;
        WarningsText = e.Warnings.Count == 0 ? null : string.Join(" ", e.Warnings);
        State = VerificationText.StateFor(e.Result, HasReadings);
        OnPropertyChanged(nameof(IsOnFloorplan));
    }
}

/// <summary>
/// One design barrier on a verification: its specification, planner expectations and result, with a child view model
/// per section — Thickness (<see cref="Points"/>), <see cref="Inspection"/>, <see cref="VoidTest"/> — and Notes.
/// </summary>
public partial class VerificationBarrierViewModel : ObservableObject
{
    private bool _loading;

    public VerificationBarrierViewModel(ShieldingVerificationBarrier barrier, bool onFloorplan, VerificationSectionContext? context = null)
    {
        Barrier = barrier;
        IsOnFloorplan = onFloorplan;
        Context = context ?? VerificationSectionContext.Detached();
        Inspection = new BarrierInspectionViewModel(barrier, Context);
        VoidTest = new BarrierVoidTestViewModel(this, Context);
        _loading = true;
        Notes = barrier.Notes;
        _loading = false;
    }

    public ShieldingVerificationBarrier Barrier { get; }
    public VerificationSectionContext Context { get; }
    public ObservableCollection<VerificationPointViewModel> Points { get; } = new();

    /// <summary>The inspection checklist section.</summary>
    public BarrierInspectionViewModel Inspection { get; }

    /// <summary>The void test section, with the barrier's voids.</summary>
    public BarrierVoidTestViewModel VoidTest { get; }

    public bool IsReadOnly => Context.IsReadOnly;

    /// <summary>One line per section for the Results tab.</summary>
    public string SectionsText =>
        $"Thickness {Barrier.ThicknessResult ?? "—"} · Inspection {Barrier.InspectionResult ?? "—"} · Void test {VoidTest.Result ?? "—"}";

    /// <summary>Drawn as a wall on the floorplan (points are placed by clicking it); otherwise a floor, ceiling or hand-entered row.</summary>
    public bool IsOnFloorplan { get; }

    public string Label => Barrier.Label;
    public string Key => Barrier.BarrierKey;
    public string KindText => IsOnFloorplan ? "Floorplan" : "Listed (floor, ceiling…)";

    public string SpecificationText
    {
        get
        {
            var spec = string.IsNullOrWhiteSpace(Barrier.SpecifiedThickness) ? "No specified thickness" : Barrier.SpecifiedThickness!;
            var material = string.IsNullOrWhiteSpace(Barrier.Material) ? "" : $" {Barrier.Material}";
            var required = Barrier.RequiredLeadEquivalent is { } r ? $" · design required {r:0.00} mm Pb" : "";
            return spec + material + required;
        }
    }

    [ObservableProperty] private string? _result;
    [ObservableProperty] private string? _resultReason;
    [ObservableProperty] private FloorplanMarkerState _state;

    public IBrush ResultBrush => FloorplanMarkerRenderer.BrushFor(State);
    partial void OnStateChanged(FloorplanMarkerState value) => OnPropertyChanged(nameof(ResultBrush));

    /// <summary>The theme changed: bindings read <see cref="ResultBrush"/> again.</summary>
    public void RefreshThemeBrushes()
    {
        OnPropertyChanged(nameof(ResultBrush));
        foreach (var point in Points) point.RefreshThemeBrushes();
        Inspection.RefreshThemeBrushes();
    }

    /// <summary>The survey planner's expectation at this barrier with the chosen check source (one line).</summary>
    [ObservableProperty] private string? _planText;

    [ObservableProperty] private string? _notes;

    partial void OnNotesChanged(string? value)
    {
        Barrier.Notes = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (!_loading) Context.Changed();
    }

    public string PointCountText => Points.Count switch
    {
        0 => "No points",
        1 => "1 point",
        var n => $"{n.ToString(CultureInfo.CurrentCulture)} points"
    };

    public bool HasPlan => !string.IsNullOrWhiteSpace(PlanText);
    partial void OnPlanTextChanged(string? value) => OnPropertyChanged(nameof(HasPlan));

    /// <summary>Copies the barrier's stored result after an evaluation.</summary>
    public void Refresh()
    {
        Result = Barrier.Result;
        ResultReason = Barrier.ResultReason;
        State = VerificationText.StateFor(Barrier.Result, Points.Any(p => p.HasReadings) || Barrier.InspectionResult != VerificationResults.NotTested ||
                                                          VoidTest.Result != VerificationResults.NotTested);
        Inspection.Refresh();
        OnPropertyChanged(nameof(PointCountText));
        OnPropertyChanged(nameof(SectionsText));
    }

    public void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        Inspection.RefreshAccess();
        VoidTest.RefreshAccess();
        foreach (var point in Points) point.RefreshAccess();
    }

    /// <summary>The first unreadable section field (inspection height, void baseline or factor, void numbers), or null.</summary>
    public string? InvalidField() => Inspection.InvalidField() ?? VoidTest.InvalidField();
}

/// <summary>One row of the survey planner table on the Setup tab (guidance only; nothing is stored).</summary>
public sealed record PlannerRow(
    string Barrier,
    string Specified,
    string ExpectedOpen,
    string ExpectedShielded,
    string DetectionLimit,
    string Detectable,
    string MinimumNeeded,
    string MaximumActivity,
    string StrongEnough,
    string? Notes)
{
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public static PlannerRow From(BarrierPlan plan, string readingUnit, IReadOnlyList<BarrierPlan> suitable)
    {
        if (plan.Problem is { } problem && plan.ExpectedOpenReading is null)
            return new PlannerRow(plan.Barrier.Label, "—", "—", "—", "—", "—", "—", "—", "—", problem);

        string Activity(double? mbq) => mbq is { } a ? $"{VerificationText.Show(a / ActivityUnits.MegaBecquerelPerMilliCurie * 1000)} µCi" : "—";
        var minimum = plan.MinimumCountTimeSeconds is { } t ? $"{VerificationText.Show(t)} s counting"
            : plan.MinimumActivityMBq is { } m ? Activity(m) : "—";
        var detectable = plan.Detectable switch { true => plan.OverMaximum ? "Yes · over meter max" : "Yes", false => "No", _ => "—" };
        var notes = string.Join(" ", new[] { plan.Problem }.Concat(plan.Warnings).Where(x => !string.IsNullOrWhiteSpace(x)));
        return new PlannerRow(
            plan.Barrier.Label,
            plan.SpecifiedLeadEquivalent is { } s ? $"{s:0.00} mm Pb" : "—",
            VerificationText.Show(plan.ExpectedOpenReading, readingUnit),
            VerificationText.Show(plan.ExpectedShieldedReading, readingUnit),
            VerificationText.Show(plan.DetectionLimit, readingUnit),
            detectable,
            minimum,
            Activity(plan.MaximumActivityMBq),
            suitable.Count == 0 ? "None in the inventory" : string.Join(", ", suitable.Select(p => p.Source.Name)),
            string.IsNullOrWhiteSpace(notes) ? null : notes);
    }
}
