using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Models.Shielding;

/// <summary>How a shielding verification measures transmission.</summary>
public static class VerificationMethods
{
    /// <summary>A sealed check source (Cs-137, Tc-99m, F-18 …) is held against the barrier.</summary>
    public const string CheckSource = "Check source";

    /// <summary>The unit's own x-ray beam is pointed at the barrier.</summary>
    public const string XRayBeam = "X-ray beam";

    public static readonly IReadOnlyList<string> All = new[] { CheckSource, XRayBeam };
}

/// <summary>Draft while readings are entered, Complete when done, Signed when locked.</summary>
public static class VerificationStatuses
{
    public const string Draft = "Draft";
    public const string Complete = "Complete";
    public const string Signed = "Signed";

    public static readonly IReadOnlyList<string> All = new[] { Draft, Complete, Signed };
}

/// <summary>Result of a point, a barrier or a whole verification; ordered worst first in <see cref="Rank"/>.</summary>
public static class VerificationResults
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";

    /// <summary>The shielded reading was below detection and the lower bound doesn't reach the specification.</summary>
    public const string Inconclusive = "Inconclusive";

    /// <summary>Readings or a specification are missing.</summary>
    public const string Incomplete = "Incomplete";

    /// <summary>A barrier with no points.</summary>
    public const string NotTested = "Not tested";

    public static readonly IReadOnlyList<string> All = new[] { Pass, Fail, Inconclusive, Incomplete, NotTested };

    /// <summary>Lower is worse: Fail 0, Inconclusive 1, Incomplete 2, Not tested 3, Pass 4.</summary>
    public static int Rank(string? result) => result switch
    {
        Fail => 0,
        Inconclusive => 1,
        Incomplete => 2,
        NotTested => 3,
        Pass => 4,
        _ => 2
    };

    /// <summary>The worst of several results; null when there are none.</summary>
    public static string? Worst(IEnumerable<string?> results)
    {
        string? worst = null;
        foreach (var r in results)
            if (r is not null && (worst is null || Rank(r) < Rank(worst))) worst = r;
        return worst;
    }
}

/// <summary>Rate, integrate (a dose over one exposure) or count.</summary>
public static class DetectionModes
{
    public const string Rate = "Rate";
    public const string Integrate = "Integrate";
    public const string Count = "Count";

    public static readonly IReadOnlyList<string> All = new[] { Rate, Integrate, Count };
}

/// <summary>Units a survey meter reads in, with conversions to and from air kerma.</summary>
public static class ReadingUnits
{
    public const string MicroSievertPerHour = "µSv/h";
    public const string MicroGrayPerHour = "µGy/h";
    public const string MilliRoentgenPerHour = "mR/h";
    public const string MicroRoentgenPerHour = "µR/h";
    public const string CountsPerMinute = "cpm";
    public const string MicroSievert = "µSv";
    public const string MicroGray = "µGy";
    public const string MilliRoentgen = "mR";
    public const string MicroRoentgen = "µR";

    /// <summary>Rate units for a check source.</summary>
    public static readonly IReadOnlyList<string> RateUnits =
        new[] { MicroSievertPerHour, MicroGrayPerHour, MilliRoentgenPerHour, MicroRoentgenPerHour, CountsPerMinute };

    /// <summary>Integrated units for one x-ray exposure.</summary>
    public static readonly IReadOnlyList<string> IntegrateUnits = new[] { MicroSievert, MicroGray, MilliRoentgen, MicroRoentgen };

    public static readonly IReadOnlyList<string> All = RateUnits.Concat(IntegrateUnits).ToList();

    /// <summary>1 R of exposure is 8.76 mGy of air kerma.</summary>
    public const double MilliGrayPerRoentgen = Services.Radionuclide.RoentgenToMilligray;

    /// <summary>True for counts, which have no fixed relation to air kerma.</summary>
    public static bool IsCount(string? unit) => unit == CountsPerMinute;

    public static bool IsIntegrate(string? unit) => unit is not null && IntegrateUnits.Contains(unit);

    /// <summary>The detection mode a unit implies.</summary>
    public static string ModeFor(string? unit) =>
        IsCount(unit) ? DetectionModes.Count : IsIntegrate(unit) ? DetectionModes.Integrate : DetectionModes.Rate;

    /// <summary>Shown in the verification editor and printed on its report when the reading unit is µSv or µSv/h (A04-22).</summary>
    public const string SievertComparedAsGrayNote = "µSv readings are compared as µGy (no H*(10)/Ka conversion applied).";

    /// <summary>True for µSv and µSv/h.</summary>
    public static bool IsSievert(string? unit) => unit is MicroSievertPerHour or MicroSievert;

    /// <summary><see cref="SievertComparedAsGrayNote"/> for a µSv unit, else null. Information only: the comparison is unchanged.</summary>
    public static string? ComparisonNote(string? unit) => IsSievert(unit) ? SievertComparedAsGrayNote : null;

    /// <summary>Converts µGy (or µGy/h) of air kerma to the reading unit; null for counts or an unknown unit.</summary>
    public static double? FromMicroGray(double microGray, string? unit) => unit switch
    {
        MicroSievertPerHour or MicroGrayPerHour or MicroSievert or MicroGray => microGray,
        MilliRoentgenPerHour or MilliRoentgen => microGray / (MilliGrayPerRoentgen * 1000) * 1000, // µGy → mGy → R → mR
        MicroRoentgenPerHour or MicroRoentgen => microGray / (MilliGrayPerRoentgen * 1000) * 1e6,
        _ => null
    };

    /// <summary>Converts a reading in the unit to µGy (or µGy/h) of air kerma; null for counts or an unknown unit.</summary>
    public static double? ToMicroGray(double reading, string? unit) => unit switch
    {
        MicroSievertPerHour or MicroGrayPerHour or MicroSievert or MicroGray => reading,
        MilliRoentgenPerHour or MilliRoentgen => reading / 1000 * MilliGrayPerRoentgen * 1000,
        MicroRoentgenPerHour or MicroRoentgen => reading / 1e6 * MilliGrayPerRoentgen * 1000,
        _ => null
    };
}

/// <summary>Units a check source's activity is recorded in.</summary>
public static class ActivityUnits
{
    public const string MegaBecquerel = "MBq";
    public const string GigaBecquerel = "GBq";
    public const string MicroCurie = "µCi";
    public const string MilliCurie = "mCi";

    public static readonly IReadOnlyList<string> All = new[] { MicroCurie, MilliCurie, MegaBecquerel, GigaBecquerel };

    public const double MegaBecquerelPerMilliCurie = 37.0;

    public static double? ToMegaBecquerel(double? activity, string? unit) => activity is not { } a ? null : unit switch
    {
        MegaBecquerel => a,
        GigaBecquerel => a * 1000,
        MicroCurie => a / 1000 * MegaBecquerelPerMilliCurie,
        MilliCurie => a * MegaBecquerelPerMilliCurie,
        _ => null
    };
}

/// <summary>
/// A shielding verification: a survey of an installed room against its shielding design, measuring the
/// transmission of each barrier with a check source or the x-ray beam and inferring its lead equivalent.
/// Draft → Complete → Signed; a signed verification is locked and changes become amendments.
/// </summary>
public sealed class ShieldingVerification
{
    public int? Id { get; set; }
    public int DesignId { get; set; }
    public int UnitId { get; set; }

    public DateTime Date { get; set; } = DateTime.Today;
    public string? Surveyor { get; set; }

    /// <summary>The local time of day of the survey; null = not recorded (decay is then corrected to the start of <see cref="Date"/>).</summary>
    public TimeSpan? SurveyTime { get; set; }

    /// <summary><see cref="Date"/> with <see cref="SurveyTime"/>: the moment the check source is decayed to.</summary>
    public DateTime SurveyMoment => ReferenceTimes.Combine(Date, SurveyTime);

    /// <summary>See <see cref="VerificationMethods"/>.</summary>
    public string Method { get; set; } = VerificationMethods.CheckSource;

    /// <summary>See <see cref="VerificationStatuses"/>.</summary>
    public string Status { get; set; } = VerificationStatuses.Draft;

    /// <summary>Overall result (see <see cref="VerificationResults"/>); filled by the calculator.</summary>
    public string? Result { get; set; }

    /// <summary>Why the overall result is what it is (the governing barrier).</summary>
    public string? ResultReason { get; set; }

    public string? Notes { get; set; }

    // ---- Check source, as it was when used (a snapshot; the inventory may change later)
    public int? SourceInstrumentId { get; set; }
    public string? SourceName { get; set; }
    public string? SourceNuclide { get; set; }
    public double? SourceActivity { get; set; }

    /// <summary>See <see cref="ActivityUnits"/>.</summary>
    public string? SourceActivityUnit { get; set; }

    /// <summary>When <see cref="SourceActivity"/> was true (decay is corrected to <see cref="Date"/>).</summary>
    public DateTime? SourceReferenceDate { get; set; }

    /// <summary>The local time of day of <see cref="SourceReferenceDate"/> (snapshot of the inventory's reference time); null = not recorded.</summary>
    public TimeSpan? SourceReferenceTime { get; set; }

    /// <summary><see cref="SourceReferenceDate"/> with <see cref="SourceReferenceTime"/>; null without a date.</summary>
    public DateTime? SourceReferenceMoment => SourceReferenceDate is { } d ? ReferenceTimes.Combine(d, SourceReferenceTime) : null;

    /// <summary>The check source's calibration (certificate or leak test) due date when used.</summary>
    public DateTime? SourceCalibrationDue { get; set; }

    // ---- Meter, as it was when used
    public int? MeterInstrumentId { get; set; }
    public string? MeterName { get; set; }
    public string? MeterSerialNumber { get; set; }
    public DateTime? MeterCalibrationDue { get; set; }

    /// <summary>The meter's full-scale reading in <see cref="ReadingUnit"/>; readings above it are flagged.</summary>
    public double? MeterMaxReading { get; set; }

    /// <summary>See <see cref="ReadingUnits"/>.</summary>
    public string ReadingUnit { get; set; } = ReadingUnits.MicroSievertPerHour;

    /// <summary>See <see cref="DetectionModes"/>; follows the unit by default.</summary>
    public string DetectionMode { get; set; } = DetectionModes.Rate;

    /// <summary>Background in <see cref="ReadingUnit"/>, subtracted from every reading without its own.</summary>
    public double? Background { get; set; }

    /// <summary>Open readings further than this from Γ·A/d² (or the tube output) are flagged; 0 = off.</summary>
    public double ReferenceTolerancePercent { get; set; } = 20;

    /// <summary>A barrier passes when its inferred lead equivalent is at least this fraction of the specified one.</summary>
    public double PassFraction { get; set; } = 0.9;

    // ---- X-ray beam method
    public int? XrayKvp { get; set; }
    public double? XrayMas { get; set; }
    public string? XrayFiltration { get; set; }

    // ---- Signing and amendments
    public int Version { get; set; } = 1;
    public string? SignedBy { get; set; }
    public string? SignedCredentials { get; set; }
    public DateTime? SignedDate { get; set; }

    /// <summary>Required to save a signed verification; written to the audit trail, never stored on the row.</summary>
    public string? AmendmentReason { get; set; }

    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    public string? FloorplanSnapshot { get; set; }

    public List<ShieldingVerificationBarrier> Barriers { get; set; } = new();
    public List<ShieldingVerificationPoint> Points { get; set; } = new();

    /// <summary>Answered inspection items of every barrier (Phase 8).</summary>
    public List<ShieldingInspectionItem> InspectionItems { get; set; } = new();

    /// <summary>Voids found in every barrier (Phase 8).</summary>
    public List<ShieldingVoid> Voids { get; set; } = new();

    /// <summary>Photos of the verification, its points, inspection items and voids (Phase 8).</summary>
    public List<ShieldingVerificationPhoto> Photos { get; set; } = new();

    public bool IsCheckSource => Method == VerificationMethods.CheckSource;
    public bool IsXRay => Method == VerificationMethods.XRayBeam;
    public bool IsSigned => SignedDate is not null;
    public bool IsComplete => Status is VerificationStatuses.Complete or VerificationStatuses.Signed;

    /// <summary>Check-source activity in MBq on <see cref="SourceReferenceDate"/>.</summary>
    public double? SourceActivityMBq => ActivityUnits.ToMegaBecquerel(SourceActivity, SourceActivityUnit);

    public string DateDisplay => Date.ToString("d", CultureInfo.CurrentCulture);
    public string VersionDisplay => Version > 1 ? $"v{Version.ToString(CultureInfo.CurrentCulture)}" : "";

    /// <summary>Copies a check source from the inventory onto the verification (a snapshot; null clears it).</summary>
    public void UseCheckSource(TestInstrument? source)
    {
        SourceInstrumentId = source?.Id;
        SourceName = source?.Label;
        SourceNuclide = source?.Nuclide;
        SourceActivity = source?.Activity;
        SourceActivityUnit = source?.ActivityUnit;
        SourceReferenceDate = source?.ActivityReferenceDate;
        SourceReferenceTime = source?.ActivityReferenceTime;
        SourceCalibrationDue = source?.CalibrationDue;
    }

    /// <summary>Copies a meter from the inventory onto the verification (a snapshot; null clears it).</summary>
    public void UseMeter(TestInstrument? meter)
    {
        MeterInstrumentId = meter?.Id;
        MeterName = meter?.Name;
        MeterSerialNumber = meter?.SerialNumber;
        MeterCalibrationDue = meter?.CalibrationDue;
        MeterMaxReading = meter?.MaxReading is { } max && (meter.ReadingUnit is null || meter.ReadingUnit == ReadingUnit) ? max : null;
    }

    /// <summary>
    /// The meter and (check-source method) the check source as recorded, for the calibration check
    /// (<see cref="InstrumentManager.CalibrationProblem"/>).
    /// </summary>
    public IEnumerable<SessionInstrument> UsedInstruments
    {
        get
        {
            if (MeterInstrumentId is not null || !string.IsNullOrWhiteSpace(MeterName))
                yield return new SessionInstrument(MeterInstrumentId ?? 0, MeterName ?? "Meter", null, MeterSerialNumber, MeterCalibrationDue);
            if (IsCheckSource && (SourceInstrumentId is not null || !string.IsNullOrWhiteSpace(SourceName)))
                yield return new SessionInstrument(SourceInstrumentId ?? 0, SourceName ?? "Check source", null, null, SourceCalibrationDue);
        }
    }

    /// <summary>Points belonging to one barrier, in order.</summary>
    public IEnumerable<ShieldingVerificationPoint> PointsFor(ShieldingVerificationBarrier barrier) =>
        Points.Where(p => p.BarrierKey == barrier.BarrierKey).OrderBy(p => p.SortOrder).ThenBy(p => p.Id ?? int.MaxValue);

    /// <summary>A barrier's answered inspection items, in checklist order.</summary>
    public IEnumerable<ShieldingInspectionItem> InspectionFor(ShieldingVerificationBarrier barrier) =>
        InspectionItems.Where(i => i.BarrierKey == barrier.BarrierKey).OrderBy(i => i.SortOrder);

    /// <summary>A barrier's voids, in order.</summary>
    public IEnumerable<ShieldingVoid> VoidsFor(ShieldingVerificationBarrier barrier) =>
        Voids.Where(x => x.BarrierKey == barrier.BarrierKey).OrderBy(x => x.SortOrder).ThenBy(x => x.Id ?? int.MaxValue);

    /// <summary>Photos of one owner, in order.</summary>
    public IEnumerable<ShieldingVerificationPhoto> PhotosFor(string kind, string? barrierKey = null, string? ownerKey = null) =>
        Photos.Where(p => p.BelongsTo(kind, barrierKey, ownerKey)).OrderBy(p => p.SortOrder);
}

/// <summary>
/// One design barrier as seen by a verification. Design barriers have no stable ID (they are replaced on every
/// design save), so a verification keys them by floorplan wall id or, for hand-entered rows, by name, and keeps a
/// snapshot of what the design said.
/// </summary>
public sealed class ShieldingVerificationBarrier
{
    public int? Id { get; set; }
    public int VerificationId { get; set; }

    /// <summary>The design barrier's <see cref="ShieldingBarrier.WallId"/>, or its name when it has none.</summary>
    public string BarrierKey { get; set; } = string.Empty;

    public string? BarrierName { get; set; }
    public string? Material { get; set; }

    /// <summary>The design's specified (or, failing that, existing) shielding text at the time of the survey.</summary>
    public string? SpecifiedThickness { get; set; }

    /// <summary>The design's calculated lead-equivalent requirement, mm Pb, at the time of the survey.</summary>
    public double? RequiredLeadEquivalent { get; set; }

    /// <summary>Worst point result (see <see cref="VerificationResults"/>); filled by the calculator.</summary>
    public string? Result { get; set; }

    public string? ResultReason { get; set; }
    public string? Notes { get; set; }

    // ---- Sections (Phase 8). The barrier result is the worst of its tested sections.
    /// <summary>Worst point result (the Thickness section); filled by the calculator.</summary>
    public string? ThicknessResult { get; set; }

    /// <summary>See <see cref="InspectionStages"/>.</summary>
    public string? InspectionStage { get; set; }

    /// <summary>Height the shielding must reach, metres (2.1 m for x-ray and CT by default); ignored when <see cref="InspectionFullHeight"/>.</summary>
    public double? InspectionHeight { get; set; }

    /// <summary>The shielding must run floor to deck (the default for nuclear medicine and PET).</summary>
    public bool InspectionFullHeight { get; set; }

    /// <summary>The inspection checklist's result; filled by the calculator (Not tested when nothing is answered).</summary>
    public string? InspectionResult { get; set; }

    /// <summary>See <see cref="VoidTestResults"/>, as entered. Any recorded void makes the void test Fail whatever this says.</summary>
    public string? VoidTestResult { get; set; }

    /// <summary>See <see cref="VoidTestMethods"/>.</summary>
    public string? VoidTestMethod { get; set; }

    /// <summary>See <see cref="VoidTestCoverages"/>.</summary>
    public string? VoidTestCoverage { get; set; }

    /// <summary>The intact-barrier reading the void scan is compared with; null = the median shielded reading of the points.</summary>
    public double? VoidBaseline { get; set; }

    /// <summary>Multiple of the baseline above which a reading suggests a void; null = 2.</summary>
    public double? VoidThresholdFactor { get; set; }

    /// <summary>The threshold in use (the lower of factor × baseline and the expected reading for the specification + 10 %); filled by the calculator.</summary>
    public double? VoidThreshold { get; set; }

    /// <summary>The void test's scan lane as JSON (<see cref="Olympus_2.Models.Shielding.ScanLane"/>, SHD.12); null when none.</summary>
    public string? ScanLane { get; set; }

    /// <summary>Default inspection height for x-ray and CT rooms, metres (7 ft).</summary>
    public const double DefaultInspectionHeight = 2.1;

    /// <summary>The inspection height as text: "2.1 m" or "full height (floor to deck)".</summary>
    public string InspectionHeightText => InspectionFullHeight
        ? "full height (floor to deck)"
        : (InspectionHeight ?? DefaultInspectionHeight).ToString("0.##", CultureInfo.CurrentCulture) + " m";

    /// <summary>Sets the default inspection height for the design's room: full height for nuclear medicine, else 2.1 m.</summary>
    public void UseDefaultInspectionHeight(bool nuclearMedicine)
    {
        InspectionFullHeight = nuclearMedicine;
        InspectionHeight = nuclearMedicine ? null : DefaultInspectionHeight;
    }

    /// <summary>The key a design barrier is stored under.</summary>
    public static string KeyFor(ShieldingBarrier barrier) =>
        !string.IsNullOrWhiteSpace(barrier.WallId) ? barrier.WallId! : barrier.Name?.Trim() ?? string.Empty;

    /// <summary>A verification barrier seeded from a design barrier.</summary>
    public static ShieldingVerificationBarrier From(ShieldingBarrier barrier) => new()
    {
        BarrierKey = KeyFor(barrier),
        BarrierName = barrier.Name,
        Material = barrier.Material,
        SpecifiedThickness = string.IsNullOrWhiteSpace(barrier.SpecifiedThickness) ? barrier.Thickness : barrier.SpecifiedThickness,
        RequiredLeadEquivalent = barrier.RequiredLeadEquivalent ??
                                 (ShieldingMaterials.IsLead(barrier.Material) ? barrier.RequiredThickness : null)
    };

    public string Label => string.IsNullOrWhiteSpace(BarrierName) ? BarrierKey : BarrierName!;
}

/// <summary>One measurement point on a barrier: open and shielded readings and the distances they were taken at.</summary>
public sealed class ShieldingVerificationPoint
{
    public int? Id { get; set; }
    public int VerificationId { get; set; }
    public string BarrierKey { get; set; } = string.Empty;

    /// <summary>Stable across saves (rows are replaced): the point's photos refer to it.</summary>
    public string PointKey { get; set; } = ShieldingVoid.NewKey();

    public string? Label { get; set; }

    /// <summary>Floorplan position of the marker, metres (null when not placed).</summary>
    public double? X { get; set; }
    public double? Y { get; set; }

    /// <summary>Source to barrier, metres.</summary>
    public double? SourceDistance { get; set; }

    /// <summary>Barrier to detector, metres.</summary>
    public double? DetectorDistance { get; set; }

    /// <summary>Source to detector when the open reading was taken, metres; null = the same geometry as the shielded reading.</summary>
    public double? OpenDistance { get; set; }

    public double? OpenReading { get; set; }
    public double? ShieldedReading { get; set; }

    /// <summary>Background at this point, in the verification's unit; null = the verification's background.</summary>
    public double? PointBackground { get; set; }

    /// <summary>Counting time per reading, seconds (count mode).</summary>
    public double? CountTimeSeconds { get; set; }

    public string? Notes { get; set; }
    public int SortOrder { get; set; }

    // ---- Results, filled by the calculator and stored so reports and signed records don't change
    /// <summary>B = net shielded / net open, corrected to the same distance.</summary>
    public double? Transmission { get; set; }

    /// <summary>Lead equivalent inferred from <see cref="Transmission"/> at the check energy, mm Pb (a lower bound when <see cref="BelowDetection"/>).</summary>
    public double? InferredLeadEquivalent { get; set; }

    /// <summary>The specification's lead equivalent at the same energy, mm Pb.</summary>
    public double? SpecifiedLeadEquivalent { get; set; }

    /// <summary>The shielded reading was at or below detection, so the inferred value is a lower bound ("≥ X mm Pb").</summary>
    public bool BelowDetection { get; set; }

    /// <summary>True when the inferred lead equivalent meets the design's calculated requirement (null = no requirement).</summary>
    public bool? MeetsRequired { get; set; }

    /// <summary>See <see cref="VerificationResults"/>.</summary>
    public string? Result { get; set; }

    public string? ResultReason { get; set; }

    /// <summary>Source to detector for the shielded reading, metres.</summary>
    public double? ShieldedDistance =>
        SourceDistance is { } s && DetectorDistance is { } d ? s + d : SourceDistance ?? DetectorDistance;

    public string InferredDisplay =>
        InferredLeadEquivalent is { } pb ? (BelowDetection ? "≥ " : "") + pb.ToString("0.00", CultureInfo.CurrentCulture) + " mm Pb" : "—";
}
