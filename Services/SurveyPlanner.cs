using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>A check source the survey planner considers: from the inventory or from a verification's snapshot.</summary>
public sealed record PlannerSource(string Name, string? Nuclide, double? ActivityMBq, DateTime? ReferenceDate, int? InstrumentId = null,
    TimeSpan? ReferenceTime = null)
{
    public static PlannerSource From(TestInstrument source) =>
        new(source.Label, source.Nuclide, source.ActivityMBq, source.ActivityReferenceDate, source.Id, source.ActivityReferenceTime);

    public static PlannerSource From(ShieldingVerification v) =>
        new(v.SourceName ?? v.SourceNuclide ?? "Check source", v.SourceNuclide, v.SourceActivityMBq, v.SourceReferenceDate, v.SourceInstrumentId, v.SourceReferenceTime);

    /// <summary><see cref="ReferenceDate"/> with <see cref="ReferenceTime"/>; null without a date.</summary>
    public DateTime? ReferenceMoment => ReferenceDate is { } d ? ReferenceTimes.Combine(d, ReferenceTime) : null;

    /// <summary>Activity at <paramref name="at"/>, MBq (decay-corrected when there is a reference date); null when unknown.</summary>
    public double? ActivityMBqOn(DateTime at, bool hasSurveyTime = true)
    {
        if (ActivityMBq is not { } a) return null;
        if (ReferenceMoment is not { } reference || ReferenceDate is not { } day) return a;
        if (RadionuclideDataService.Get(Nuclide) is not { } n) return null;
        return ReferenceTime is null || !hasSurveyTime ? n.ActivityAtDay(a, day, at.Date) : n.ActivityAt(a, reference, at);
    }
}

/// <summary>The survey conditions the planner assumes. Readings and limits are in <see cref="ReadingUnit"/>.</summary>
public sealed class PlannerSettings
{
    public DateTime Date { get; init; } = DateTime.Today;

    /// <summary>The local time of day of the survey; null = not recorded.</summary>
    public TimeSpan? SurveyTime { get; init; }

    /// <summary><see cref="Date"/> with <see cref="SurveyTime"/>.</summary>
    public DateTime SurveyMoment => ReferenceTimes.Combine(Date, SurveyTime);

    /// <summary>See <see cref="ReadingUnits"/> (rate units or cpm; the planner is for check sources).</summary>
    public string ReadingUnit { get; init; } = ReadingUnits.MicroSievertPerHour;

    public double? Background { get; init; }

    /// <summary>Counting time per reading, seconds (count mode).</summary>
    public double? CountTimeSeconds { get; init; }

    /// <summary>The user's own detection limit (net reading); replaces the default when set.</summary>
    public double? DetectionLimit { get; init; }

    public double? MeterMaxReading { get; init; }

    /// <summary>The meter's response in count mode, cpm per µSv/h; counts can't be predicted without it.</summary>
    public double? CountsPerMicroSievertPerHour { get; init; }

    /// <summary>Source to barrier, metres.</summary>
    public double SourceDistance { get; init; } = SurveyPlanner.DefaultSourceDistance;

    /// <summary>Barrier to detector, metres.</summary>
    public double DetectorDistance { get; init; } = SurveyPlanner.DefaultDetectorDistance;

    public bool IsCount => ReadingUnits.IsCount(ReadingUnit);

    /// <summary>The settings a verification implies (its date, unit, background and meter maximum).</summary>
    public static PlannerSettings From(ShieldingVerification v, double? countTimeSeconds = null, double? detectionLimit = null,
        double? countsPerMicroSievertPerHour = null,
        double sourceDistance = SurveyPlanner.DefaultSourceDistance, double detectorDistance = SurveyPlanner.DefaultDetectorDistance) => new()
    {
        Date = v.Date, SurveyTime = v.SurveyTime, ReadingUnit = v.ReadingUnit, Background = v.Background, MeterMaxReading = v.MeterMaxReading,
        CountTimeSeconds = countTimeSeconds, DetectionLimit = detectionLimit, CountsPerMicroSievertPerHour = countsPerMicroSievertPerHour,
        SourceDistance = sourceDistance, DetectorDistance = detectorDistance
    };
}

/// <summary>What the planner expects for one barrier with one check source. Readings are net of background.</summary>
public sealed class BarrierPlan
{
    public required ShieldingVerificationBarrier Barrier { get; init; }
    public required PlannerSource Source { get; init; }

    /// <summary>The check energy (the nuclide), quoted with the lead equivalent.</summary>
    public string? EnergyLabel { get; init; }

    public double? SpecifiedLeadEquivalent { get; init; }

    /// <summary>Transmission of the specified barrier at the check energy.</summary>
    public double? Transmission { get; init; }

    /// <summary>Source activity on the survey date, MBq.</summary>
    public double? ActivityMBq { get; init; }

    public double? ExpectedOpenReading { get; init; }
    public double? ExpectedShieldedReading { get; init; }

    /// <summary>The smallest net reading taken as detected (Currie L_D in count mode, the background otherwise, or the user's value).</summary>
    public double? DetectionLimit { get; init; }

    /// <summary>Where <see cref="DetectionLimit"/> comes from, for the screen.</summary>
    public string? DetectionLimitBasis { get; init; }

    /// <summary>True when the expected shielded reading reaches the detection limit; null when either is unknown.</summary>
    public bool? Detectable { get; init; }

    /// <summary>Activity on the survey date needed for the shielded reading to reach the detection limit, MBq.</summary>
    public double? MinimumActivityMBq { get; init; }

    /// <summary>Count mode: counting time needed for the expected shielded rate to reach L_D, seconds.</summary>
    public double? MinimumCountTimeSeconds { get; init; }

    /// <summary>Largest activity on the survey date whose open reading (plus background) stays within the meter maximum, MBq.</summary>
    public double? MaximumActivityMBq { get; init; }

    /// <summary>The expected open reading plus background is above the meter's maximum.</summary>
    public bool OverMaximum { get; init; }

    /// <summary>What stops the plan (no nuclide data, no specification…); null when the plan is complete.</summary>
    public string? Problem { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>Detectable without exceeding the meter maximum.</summary>
    public bool IsSuitable => Detectable == true && !OverMaximum;
}

/// <summary>
/// Survey planner for check-source shielding verifications (pure; guidance only, nothing is stored). For each
/// barrier, at the check source's energy:
///
///   open      = Γ·A(t) / d²                (d = source→barrier + barrier→detector; air kerma, in the reading unit)
///   B         = transmission of the specified thickness of the barrier's material
///   shielded  = open · B
///   detected  when shielded ≥ L_D: Currie 2.71 + 4.65·√(background counts) in count mode, the background itself in
///             rate mode (a reading twice background), or the user's value
///   A_min     = A · L_D / shielded          A_max = A · (meter max − background) / open
///
/// Counts need the meter's response (cpm per µSv/h). Air kerma is taken as µSv for µSv/h meters, as in
/// <see cref="ShieldingVerificationCalculator"/>.
/// </summary>
public static class SurveyPlanner
{
    public const double DefaultSourceDistance = 0.3;
    public const double DefaultDetectorDistance = 0.3;

    /// <summary>Plans every barrier with one check source (<paramref name="design"/> gives each barrier's <see cref="DesignEnergy"/>).</summary>
    public static List<BarrierPlan> PlanAll(IEnumerable<ShieldingVerificationBarrier> barriers, PlannerSource source, PlannerSettings settings,
        ShieldingDesign? design = null) =>
        barriers.Select(b => Plan(b, source, settings, DesignEnergy.For(design, b))).ToList();

    /// <summary>The inventory sources strong enough for a barrier without exceeding the meter maximum, weakest first.</summary>
    public static List<BarrierPlan> StrongEnough(ShieldingVerificationBarrier barrier, IEnumerable<PlannerSource> candidates, PlannerSettings settings,
        IReadOnlyList<VerificationEnergy>? designEnergies = null) =>
        candidates.Select(c => Plan(barrier, c, settings, designEnergies))
            .Where(p => p.IsSuitable)
            .OrderBy(p => p.ActivityMBq ?? double.MaxValue)
            .ToList();

    /// <summary>The inventory's check sources as planner sources.</summary>
    public static List<PlannerSource> FromInventory(IEnumerable<TestInstrument> instruments) =>
        instruments.Where(i => i.IsCheckSource && !i.IsRetired).Select(PlannerSource.From).ToList();

    /// <summary>
    /// One barrier with one check source. <paramref name="designEnergies"/> (<see cref="DesignEnergy.For"/>) convert a lead
    /// specification on a non-lead barrier (<see cref="LeadSpecification"/>).
    /// </summary>
    public static BarrierPlan Plan(ShieldingVerificationBarrier barrier, PlannerSource source, PlannerSettings settings,
        IReadOnlyList<VerificationEnergy>? designEnergies = null)
    {
        BarrierPlan Stop(string problem, string? energy = null) => new() { Barrier = barrier, Source = source, EnergyLabel = energy, Problem = problem };

        if (string.IsNullOrWhiteSpace(source.Nuclide)) return Stop("Choose the check source's nuclide.");
        if (RadionuclideDataService.Get(source.Nuclide) is not { } nuclide)
            return Stop(RadionuclideDataService.BlockedMessage ?? $"There is no data for {source.Nuclide}.");
        var energy = VerificationEnergy.ForNuclide(nuclide);
        if (source.ActivityMBqOn(settings.SurveyMoment, settings.SurveyTime is not null) is not { } activity || activity <= 0)
            return Stop("Enter the check source's activity.", energy.Label);

        var distance = settings.SourceDistance + settings.DetectorDistance;
        if (settings.SourceDistance < 0 || settings.DetectorDistance < 0 || distance <= 0)
            return Stop("Enter the source and detector distances.", energy.Label);
        if (nuclide.AirKermaRate(activity, distance) is not { } kerma)
            return Stop($"There is no exposure-rate constant for {nuclide.Name}.", energy.Label);

        double? open;
        if (settings.IsCount)
        {
            if (settings.CountsPerMicroSievertPerHour is not { } response || response <= 0)
                return Stop("Enter the meter's response (cpm per µSv/h) to predict counts.", energy.Label);
            open = kerma * response;
        }
        else
        {
            open = ReadingUnits.FromMicroGray(kerma, settings.ReadingUnit);
            if (open is null) return Stop($"The planner can't predict readings in {settings.ReadingUnit}.", energy.Label);
        }

        var background = Math.Max(settings.Background ?? 0, 0);
        var warnings = new List<string>();
        var overMaximum = settings.MeterMaxReading is { } max && max > 0 && open.Value + background > max;
        double? maxActivity = settings.MeterMaxReading is { } m && m > background ? activity * (m - background) / open.Value : null;
        if (overMaximum)
            warnings.Add($"The expected open reading ({Fmt(open.Value + background)} {settings.ReadingUnit}) is above the meter's maximum ({Fmt(settings.MeterMaxReading!.Value)})");

        if (ReferenceTimes.DayOnlyProblem(source.Nuclide, source.ReferenceDate, source.ReferenceTime, settings.SurveyTime) is { } dayOnly)
            warnings.Add(dayOnly);

        // The specification at the check energy.
        var specification = barrier.SpecifiedThickness;
        string? specProblem = null;
        double? b = null, specifiedPb = null;
        if (string.IsNullOrWhiteSpace(specification))
            specProblem = "The design gives no specified thickness to plan for.";
        else if (!ThicknessParser.TryParse(specification, out var mm, out var isLead, out var readProblem))
            specProblem = $"The specified thickness \"{specification}\" can't be read: {readProblem}.";
        else if (LeadSpecification.Resolve(barrier.Material, mm, isLead, designEnergies, out var conversionProblem) is not { } spec)
            specProblem = conversionProblem;
        else
        {
            var material = spec.Material;
            b = energy.Transmission(material, spec.Millimetres);
            specifiedPb = energy.LeadEquivalentOf(material, spec.Millimetres);
            if (b is null)
                specProblem = $"There is no {material ?? "material"} transmission data at {energy.Label}.";
        }

        // Detection limit.
        double? limit = settings.DetectionLimit is > 0 ? settings.DetectionLimit : null;
        string? basis = limit is null ? null : "your detection limit";
        if (limit is null && settings.IsCount && settings.CountTimeSeconds is { } t && t > 0)
        {
            limit = ShieldingVerificationCalculator.CurrieDetectionLimit(background, t);
            basis = $"Currie L_D for {Fmt(t)} s counts";
        }
        else if (limit is null && !settings.IsCount && background > 0)
        {
            limit = background;
            basis = "a reading twice background";
        }

        if (b is not { } transmission)
            return new BarrierPlan
            {
                Barrier = barrier, Source = source, EnergyLabel = energy.Label, ActivityMBq = activity, ExpectedOpenReading = open,
                DetectionLimit = limit, DetectionLimitBasis = basis, MaximumActivityMBq = maxActivity, OverMaximum = overMaximum,
                Problem = specProblem, Warnings = warnings
            };

        var shielded = open.Value * transmission;
        bool? detectable = limit is { } ld ? shielded >= ld : null;
        double? minActivity = limit is { } l && shielded > 0 ? activity * l / shielded : null;
        double? minCountTime = settings.IsCount ? MinimumCountTimeSeconds(shielded, background) : null;

        if (detectable == false)
            warnings.Add($"The expected shielded reading ({Fmt(shielded)} {settings.ReadingUnit}) is below detection ({Fmt(limit!.Value)})");
        if (limit is null && !settings.IsCount)
            warnings.Add("Enter the background (or a detection limit) to judge detection");

        return new BarrierPlan
        {
            Barrier = barrier, Source = source, EnergyLabel = energy.Label, SpecifiedLeadEquivalent = specifiedPb, Transmission = transmission,
            ActivityMBq = activity, ExpectedOpenReading = open, ExpectedShieldedReading = shielded, DetectionLimit = limit,
            DetectionLimitBasis = basis, Detectable = detectable, MinimumActivityMBq = minActivity, MinimumCountTimeSeconds = minCountTime,
            MaximumActivityMBq = maxActivity, OverMaximum = overMaximum, Problem = specProblem, Warnings = warnings
        };
    }

    /// <summary>
    /// Counting time (seconds) for a net rate <paramref name="netCpm"/> to reach Currie's L_D over a background of
    /// <paramref name="backgroundCpm"/>: solves S·t = 2.71 + 4.65·√(B·t) for t (minutes). Null for a rate ≤ 0.
    /// </summary>
    public static double? MinimumCountTimeSeconds(double netCpm, double backgroundCpm)
    {
        if (netCpm <= 0 || backgroundCpm < 0) return null;
        var root = 4.65 * Math.Sqrt(backgroundCpm);
        var u = (root + Math.Sqrt(root * root + 4 * netCpm * 2.71)) / (2 * netCpm);   // u = √t
        return u * u * 60;
    }

    private static string Fmt(double d) => d.ToString(Math.Abs(d) >= 100 ? "#,0" : "G3", CultureInfo.CurrentCulture);
}
