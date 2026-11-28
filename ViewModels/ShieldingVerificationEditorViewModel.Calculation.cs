using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingVerificationEditorViewModel
{
    // ------------------------------------------------------------------ live calculation

    private void Changed(bool setup = false)
    {
        if (_loading) return;
        IsDirty = true;
        Recalculate();
        if (setup) UpdatePlanner();
    }

    private UntouchedNumbers? _untouched;

    /// <summary>The Setup number boxes whose text is untouched since Load: their stored numbers are kept (A19-09).</summary>
    private UntouchedNumbers Numbers => _untouched ??= new UntouchedNumbers();

    /// <summary>Copies the Setup fields onto the verification (blank or unreadable numbers count as missing).</summary>
    private void ApplySetup()
    {
        _v.Date = (Date ?? DateTime.Today).Date;
        _v.Surveyor = Surveyor.NullIfBlank();
        _v.Method = Method;
        _v.ReadingUnit = ReadingUnit;
        _v.DetectionMode = DetectionMode;
        // A number box whose text is untouched since Load keeps the stored number, bit for bit (A19-09); an edited one is parsed as typed.
        // A number box that reads the text Load showed keeps the stored number, bit for bit (also after an edit undone); any other
        // text is parsed as typed (A19-09).
        _v.Background = Numbers.Value(nameof(BackgroundText), BackgroundText, VerificationText.Parse);
        if (Numbers.IsUntouched(nameof(TolerancePercentText), TolerancePercentText, out var storedTolerance)) _v.ReferenceTolerancePercent = storedTolerance ?? 0;
        else if (VerificationText.Parse(TolerancePercentText) is { } tol and >= 0) _v.ReferenceTolerancePercent = tol;
        else if (string.IsNullOrWhiteSpace(TolerancePercentText)) _v.ReferenceTolerancePercent = 0;
        if (Numbers.IsUntouched(nameof(PassPercentText), PassPercentText, out var storedPass) && storedPass is { } fraction) _v.PassFraction = fraction;
        else if (VerificationText.Parse(PassPercentText) is { } pass and > 0 and <= 100) _v.PassFraction = pass / 100;
        _v.XrayKvp = VerificationText.Parse(XrayKvpText) is { } kvp ? (int)Math.Round(kvp) : null;
        _v.XrayMas = Numbers.Value(nameof(XrayMasText), XrayMasText, VerificationText.Parse);
        _v.XrayFiltration = XrayFiltration.NullIfBlank();
        _v.Notes = Notes.NullIfBlank();

        var order = 0;
        var number = 0;
        _v.Points = new List<ShieldingVerificationPoint>();
        foreach (var barrier in Barriers)
        foreach (var point in barrier.Points)
        {
            point.Point.SortOrder = order++;
            point.Point.BarrierKey = barrier.Key;
            point.Number = ++number;
            _v.Points.Add(point.Point);
        }

        // Inspection items with an answer or a note, and every void, from the barrier sections.
        _v.InspectionItems = Barriers.SelectMany(b => b.Inspection.StoredItems).ToList();
        _v.Voids = new List<ShieldingVoid>();
        foreach (var barrier in Barriers)
        foreach (var gap in barrier.VoidTest.Voids)
        {
            gap.Void.BarrierKey = barrier.Key;
            _v.Voids.Add(gap.Void);
        }
    }

    /// <summary>Re-evaluates every point, barrier and the verification, and redraws the markers.</summary>
    public void Recalculate() => Recalculate(evaluate: true);

    /// <summary>
    /// Shows the results and redraws the markers. <paramref name="evaluate"/> false (a Complete or Signed verification as
    /// opened): the stored results are shown, never re-evaluated; the first change re-evaluates as usual.
    /// </summary>
    private void Recalculate(bool evaluate)
    {
        if (_loading) return;
        ApplySetup();
        if (evaluate) ShieldingVerificationCalculator.Evaluate(_v, _design);

        var energy = ShieldingVerificationCalculator.EnergyFor(_v, out var problem);
        EnergyText = energy is not null ? $"Lead equivalents at {energy.Label}." : problem;
        foreach (var barrier in Barriers)
        {
            var designEnergies = DesignEnergy.For(_design, barrier.Barrier);
            foreach (var point in barrier.Points)
            {
                var evaluation = evaluate
                    ? ShieldingVerificationCalculator.EvaluatePoint(_v, barrier.Barrier, point.Point, energy, problem, _design.TubeOutput, designEnergies)
                    : StoredEvaluation(point.Point);
                // Show the expected open reading as soon as the distances are in, before any reading is typed.
                var openDistance = point.Point.OpenDistance ?? point.Point.ShieldedDistance;
                var expected = evaluation.ExpectedOpenReading ??
                               (openDistance is { } d && d > 0 ? ShieldingVerificationCalculator.ExpectedOpenReading(_v, d, _design.TubeOutput) : null);
                point.Show(evaluation with { ExpectedOpenReading = expected }, _v.ReadingUnit, energy?.Label);
            }

            var points = barrier.Points.Select(p => p.Point).ToList();
            var voidTest = ShieldingVerificationSections.EvaluateVoidTest(_v, barrier.Barrier, points,
                barrier.VoidTest.Voids.Select(x => x.Void).ToList(), energy, _design.TubeOutput,
                (VerificationText.Parse(PlannerSourceDistanceText) ?? SurveyPlanner.DefaultSourceDistance) +
                (VerificationText.Parse(PlannerDetectorDistanceText) ?? SurveyPlanner.DefaultDetectorDistance), designEnergies);
            if (!evaluate) voidTest = StoredVoidTest(voidTest, barrier.Barrier, points);
            barrier.VoidTest.Show(voidTest, _v.ReadingUnit, barrier.Points);
            barrier.Refresh();
        }

        OverallResult = _v.Result;
        OverallReason = _v.ResultReason;
        OverallState = VerificationText.StateFor(_v.Result, Barriers.Any(b => b.Points.Any(p => p.HasReadings)));
        Markers = Barriers.SelectMany(b => b.Points)
            .Where(p => p.Point.X is not null && p.Point.Y is not null)
            .Select(p => new FloorplanMarker(p.Point.X!.Value, p.Point.Y!.Value, p.Number.ToString(CultureInfo.CurrentCulture), p.State, p))
            .Concat(Barriers.SelectMany(b => b.VoidTest.Voids)
                .Where(x => x.IsOnFloorplan)
                .Select(x => new FloorplanMarker(x.Void.X!.Value, x.Void.Y!.Value, x.DisplayName, FloorplanMarkerState.Void, x)))
            .ToList();
    }

    private void UpdateInstrumentTexts()
    {
        var day = (Date ?? DateTime.Today).Date;
        if (string.IsNullOrWhiteSpace(_v.SourceNuclide) && _v.SourceActivity is null)
            CheckSourceText = "No check source chosen.";
        else
        {
            var activity = _v.SourceActivity is { } a ? TestInstrument.FormatActivity(a, _v.SourceActivityUnit) : "activity not recorded";
            var reference = _v.SourceReferenceDate is { } r ? $" on {r:d}" : "";
            var today = "";
            if (_v.SourceActivity is { } original && _v.SourceReferenceDate is { } refDate &&
                RadionuclideDataService.Get(_v.SourceNuclide) is { } n)
                today = $" → {TestInstrument.FormatActivity(n.ActivityAt(original, refDate, day), _v.SourceActivityUnit)} on {day:d}";
            CheckSourceText = $"{_v.SourceName ?? "Check source"} · {_v.SourceNuclide} · {activity}{reference}{today}";
        }

        MeterText = _v.MeterName is null
            ? "No meter chosen."
            : $"{_v.MeterName}{(string.IsNullOrWhiteSpace(_v.MeterSerialNumber) ? "" : $" (S/N {_v.MeterSerialNumber})")} · calibration due " +
              $"{_v.MeterCalibrationDue?.ToString("d", CultureInfo.CurrentCulture) ?? "not recorded"}" +
              (_v.MeterMaxReading is { } max ? $" · max {VerificationText.Show(max, _v.ReadingUnit)}" : "");

        var problems = new List<string>();
        if (_v.MeterCalibrationDue is { } meterDue && TestInstrument.StateOf(meterDue, day) == CalibrationState.Expired)
            problems.Add($"The meter's calibration expired on {meterDue:d}.");
        if (IsCheckSourceMethod && _v.SourceCalibrationDue is { } sourceDue && TestInstrument.StateOf(sourceDue, day) == CalibrationState.Expired)
            problems.Add($"The check source's certificate or leak test was due on {sourceDue:d}.");
        if (IsCheckSourceMethod && RadionuclideDataService.BlockedMessage is { } blocked) problems.Add(blocked);
        InstrumentWarning = problems.Count == 0 ? null : string.Join(" ", problems) + " The verification can be saved as a draft but not completed.";
    }

    private void UpdatePlanner()
    {
        if (_loading) return;
        var plannerRows = new List<PlannerRow>();
        foreach (var barrier in Barriers) barrier.PlanText = null;
        if (!IsCheckSourceMethod)
        {
            PlannerRows.ReplaceAll(plannerRows);
            PlannerMessage = null;
            return;
        }

        ApplySetup();
        if (string.IsNullOrWhiteSpace(_v.SourceNuclide))
        {
            PlannerRows.ReplaceAll(plannerRows);
            PlannerMessage = "Choose a check source to see the expected readings and which sources are strong enough.";
            return;
        }

        var settings = PlannerSettings.From(_v, VerificationText.Parse(PlannerCountTimeText), VerificationText.Parse(PlannerDetectionLimitText),
            VerificationText.Parse(PlannerCountsPerUnitText),
            VerificationText.Parse(PlannerSourceDistanceText) is { } sd and > 0 ? sd : SurveyPlanner.DefaultSourceDistance,
            VerificationText.Parse(PlannerDetectorDistanceText) is { } dd and >= 0 ? dd : SurveyPlanner.DefaultDetectorDistance);
        var candidates = SurveyPlanner.FromInventory(_inventory);
        var source = PlannerSource.From(_v);
        foreach (var barrier in Barriers)
        {
            var designEnergies = DesignEnergy.For(_design, barrier.Barrier);
            var plan = SurveyPlanner.Plan(barrier.Barrier, source, settings, designEnergies);
            plannerRows.Add(PlannerRow.From(plan, _v.ReadingUnit, SurveyPlanner.StrongEnough(barrier.Barrier, candidates, settings, designEnergies)));
            barrier.PlanText = plan.ExpectedOpenReading is null
                ? plan.Problem
                : $"Planner ({source.Name}, {VerificationText.Show(settings.SourceDistance)} m + {VerificationText.Show(settings.DetectorDistance)} m): " +
                  $"open {VerificationText.Show(plan.ExpectedOpenReading, _v.ReadingUnit)}, shielded {VerificationText.Show(plan.ExpectedShieldedReading, _v.ReadingUnit)}" +
                  (plan.Detectable == false ? " — below the detection limit" : "") + (plan.OverMaximum ? " — over the meter maximum" : "");
        }

        PlannerRows.ReplaceAll(plannerRows);
        PlannerMessage = settings.IsCount && settings.CountsPerMicroSievertPerHour is null
            ? "In count mode the planner needs the meter's response (cpm per µSv/h) to predict readings."
            : null;
    }
}
