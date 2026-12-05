namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>
/// The fixed geometry of a CT gantry and its patient table, for positioning a patient in the scanner room (D248). Room frame (mm):
/// longitudinal z along the table, + into the gantry, 0 at the scan plane; heights above the floor. Generic values, not one vendor's.
/// </summary>
/// <param name="IsocentreHeightMm">Height of the isocentre above the floor.</param>
/// <param name="BoreRadiusMm">Radius of the gantry opening.</param>
/// <param name="GantryFrontMm">Distance from the scan plane to the gantry's front face (the table enters the gantry past −this).</param>
/// <param name="ExternalLaserOffsetMm">Distance from the external (offset) laser to the scan plane; the laser sits at z = −this.</param>
/// <param name="MinHeightMm">Lowest table top (for transfer).</param>
/// <param name="MaxHeightMm">Highest table top.</param>
/// <param name="MinEntryHeightMm">Lowest table top that may move into the gantry.</param>
/// <param name="HomeMm">Table head end's z when unloaded (fully out).</param>
/// <param name="MaxTravelMm">Table head end's largest z (furthest into and through the gantry).</param>
/// <param name="MaxLoadKg">Largest patient weight the table moves.</param>
/// <param name="BoreClearanceMm">Gap kept between the patient's top surface and the bore.</param>
/// <param name="ScanPlaneLaserErrorMm">How far the true scan plane lies beyond where the lasers say (+ into the gantry); 0 on a working scanner (laser QA fault).</param>
public sealed record CtTableSpec(
    double IsocentreHeightMm,
    double BoreRadiusMm,
    double GantryFrontMm,
    double ExternalLaserOffsetMm,
    double MinHeightMm,
    double MaxHeightMm,
    double MinEntryHeightMm,
    double HomeMm,
    double MaxTravelMm,
    double MaxLoadKg,
    double BoreClearanceMm = 40,
    double ScanPlaneLaserErrorMm = 0)
{
    /// <summary>A generic 70 cm bore scanner: isocentre 1000 mm up, external laser 500 mm from the scan plane (150 mm in front of the gantry), 227 kg table.</summary>
    public static CtTableSpec Generic { get; } = new(
        IsocentreHeightMm: 1000, BoreRadiusMm: 350, GantryFrontMm: 350, ExternalLaserOffsetMm: 500,
        MinHeightMm: 520, MaxHeightMm: 1080, MinEntryHeightMm: 760, HomeMm: -1800, MaxTravelMm: 1500, MaxLoadKg: 227);
}

/// <summary>The patient on the table, as far as positioning needs it.</summary>
/// <param name="CentreAboveTableMm">Height of the body's centre (at the anatomy being scanned) above the table top.</param>
/// <param name="ThicknessMm">Anterior–posterior thickness of the body there.</param>
/// <param name="WeightKg">Patient weight.</param>
public sealed record CtTablePatient(double CentreAboveTableMm, double ThicknessMm, double WeightKg);

/// <summary>
/// Where the table is: top height above the floor, the head end's longitudinal position (room frame, <see cref="CtTableSpec"/>), the
/// head end's position when Zero was pressed (null before), and the lasers.
/// </summary>
public sealed record CtTableState(double HeightMm, double HeadMm, double? ZeroHeadMm, bool LasersOn)
{
    /// <summary>Unloaded: lowest, fully out, no zero, lasers off.</summary>
    public static CtTableState Home(CtTableSpec spec) => new(spec.MinHeightMm, spec.HomeMm, null, false);
}

/// <summary>Why a table move stopped short.</summary>
public enum CtTableStop
{
    /// <summary>The move ran in full.</summary>
    None,
    /// <summary>The table is below <see cref="CtTableSpec.MinEntryHeightMm"/> and may not go into, or go lower inside, the gantry.</summary>
    BelowEntryHeight,
    /// <summary>The patient would come closer to the bore than <see cref="CtTableSpec.BoreClearanceMm"/>.</summary>
    BoreClearance,
    /// <summary>The table reached the end of its height or travel range.</summary>
    TravelLimit,
    /// <summary>The patient is heavier than the table's load limit; nothing moves.</summary>
    Overload,
    /// <summary>Move to scan plane needs Zero first.</summary>
    NoZero,
}

/// <summary>The result of a table command: the new state and why it stopped short (<see cref="CtTableStop.None"/> when it did not).</summary>
public sealed record CtTableMove(CtTableState State, CtTableStop Stop);

/// <summary>
/// The CT table's behaviour (D248): moving with its limits, the lasers, Zero, Move to scan plane, auto-centre and the readouts. Pure;
/// the scanner console calls it for every button press and key repeat.
/// </summary>
public static class CtTable
{
    /// <summary>
    /// Moves the table by <paramref name="dHeightMm"/> (+ up) and <paramref name="dLongitudinalMm"/> (+ into the gantry), stopping at the
    /// first limit: load, height and travel range, entry height (no going in, or lower while in, below it) and bore clearance (no going
    /// higher while the patient is in the gantry than the bore allows). Height moves are applied before longitudinal ones.
    /// </summary>
    public static CtTableMove Move(CtTableSpec spec, CtTablePatient patient, CtTableState state, double dHeightMm, double dLongitudinalMm)
    {
        if (patient.WeightKg > spec.MaxLoadKg)
            return new(state, CtTableStop.Overload);
        CtTableStop stop = CtTableStop.None;

        double h = state.HeightMm + dHeightMm;
        if (h < spec.MinHeightMm || h > spec.MaxHeightMm) { h = Math.Clamp(h, spec.MinHeightMm, spec.MaxHeightMm); stop = CtTableStop.TravelLimit; }
        bool inside = IsInGantry(spec, state.HeadMm);
        if (inside && dHeightMm < 0 && h < spec.MinEntryHeightMm) { h = Math.Max(Math.Min(state.HeightMm, spec.MinEntryHeightMm), h); stop = CtTableStop.BelowEntryHeight; }
        double top = MaxHeightInBore(spec, patient);
        if (inside && dHeightMm > 0 && h > top) { h = Math.Max(state.HeightMm, top); stop = CtTableStop.BoreClearance; }

        double z = state.HeadMm + dLongitudinalMm;
        if (z < spec.HomeMm || z > spec.MaxTravelMm) { z = Math.Clamp(z, spec.HomeMm, spec.MaxTravelMm); stop = CtTableStop.TravelLimit; }
        if (dLongitudinalMm > 0 && IsInGantry(spec, z) && !inside)
        {
            if (h < spec.MinEntryHeightMm) { z = Math.Min(z, -spec.GantryFrontMm); stop = CtTableStop.BelowEntryHeight; }
            else if (h > top) { z = Math.Min(z, -spec.GantryFrontMm); stop = CtTableStop.BoreClearance; }
        }
        return new(state with { HeightMm = h, HeadMm = z }, stop);
    }

    /// <summary>Turns the lasers on or off.</summary>
    public static CtTableState SetLasers(CtTableState state, bool on) => state with { LasersOn = on };

    /// <summary>Zero: the anatomy under the external laser becomes the landmark; its position is kept as the table's reference.</summary>
    public static CtTableState Zero(CtTableState state) => state with { ZeroHeadMm = state.HeadMm };

    /// <summary>
    /// Move to scan plane: drives the table so the landmark set by <see cref="Zero"/> lies in the scan plane the lasers show. Refused
    /// (<see cref="CtTableStop.NoZero"/>) before Zero; otherwise a <see cref="Move"/> with all its limits.
    /// </summary>
    public static CtTableMove MoveToScanPlane(CtTableSpec spec, CtTablePatient patient, CtTableState state)
    {
        if (state.ZeroHeadMm is not { } zero)
            return new(state, CtTableStop.NoZero);
        double target = zero + spec.ExternalLaserOffsetMm;
        return Move(spec, patient, state, 0, target - state.HeadMm);
    }

    /// <summary>
    /// The table height that puts the patient's centre at the isocentre, kept inside the height range and the bore clearance.
    /// </summary>
    public static double AutoCentreHeightMm(CtTableSpec spec, CtTablePatient patient) =>
        Math.Clamp(spec.IsocentreHeightMm - patient.CentreAboveTableMm, spec.MinHeightMm, Math.Min(spec.MaxHeightMm, MaxHeightInBore(spec, patient)));

    /// <summary>The patient's centre minus the isocentre height, mm (+ = patient too high, anterior).</summary>
    public static double CentringErrorMm(CtTableSpec spec, CtTablePatient patient, CtTableState state) =>
        state.HeightMm + patient.CentreAboveTableMm - spec.IsocentreHeightMm;

    /// <summary>
    /// The vertical centring error as a phantom offset in the scanner frame (DICOM LPS, +y posterior): a patient that lies too high is
    /// shifted anterior, so the offset is the error's negative. Feed it to <c>PhantomPlacement.OffsetYMm</c>.
    /// </summary>
    public static double PlacementOffsetYMm(CtTableSpec spec, CtTablePatient patient, CtTableState state) =>
        -CentringErrorMm(spec, patient, state);

    /// <summary>
    /// Where the landmark is relative to the scan plane the lasers show, mm (+ = past it, into the gantry); null before Zero. At the
    /// external laser after Zero it reads −<see cref="CtTableSpec.ExternalLaserOffsetMm"/>; after Move to scan plane it reads 0.
    /// </summary>
    public static double? LandmarkToScanPlaneMm(CtTableSpec spec, CtTableState state) =>
        state.ZeroHeadMm is { } zero ? state.HeadMm - zero - spec.ExternalLaserOffsetMm : null;

    /// <summary>
    /// How far the true scan plane lies from the landmark, mm: <see cref="LandmarkToScanPlaneMm"/> less the scan-plane laser error, so a
    /// scanner whose lasers are off by e.g. 2 mm images 2 mm away from the marked landmark. Null before Zero.
    /// </summary>
    public static double? LandmarkToTrueScanPlaneMm(CtTableSpec spec, CtTableState state) =>
        LandmarkToScanPlaneMm(spec, state) is { } d ? d - spec.ScanPlaneLaserErrorMm : null;

    /// <summary>The distance from the table's head end at which a room plane at <paramref name="planeZMm"/> crosses the table (+ toward the feet).</summary>
    public static double TableDistanceAtPlaneMm(CtTableState state, double planeZMm) => state.HeadMm - planeZMm;

    /// <summary>True when the table's head end is past the gantry's front face.</summary>
    public static bool IsInGantry(CtTableSpec spec, double headMm) => headMm > -spec.GantryFrontMm;

    /// <summary>The highest table top that keeps the patient's top surface the bore clearance below the bore.</summary>
    public static double MaxHeightInBore(CtTableSpec spec, CtTablePatient patient) =>
        spec.IsocentreHeightMm + spec.BoreRadiusMm - spec.BoreClearanceMm - patient.ThicknessMm;
}
