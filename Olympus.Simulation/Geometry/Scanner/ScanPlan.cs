namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>
/// The technique a planned spiral runs with (D260): detector collimation (total, at isocentre), pitch, rotation time, reconstructed slice
/// thickness, and the CTDIvol of the protocol at its reference size.
/// </summary>
public sealed record ScanTechnique(double CollimationMm, double Pitch, double RotationS, double SliceMm, double CtdiVolMGy)
{
    /// <summary>A routine adult body spiral: 38.4 mm collimation, pitch 1.0, 0.5 s, 1 mm slices, 9.5 mGy (32 cm phantom).</summary>
    public static ScanTechnique RoutineBody { get; } = new(38.4, 1.0, 0.5, 1.0, 9.5);
}

/// <summary>
/// A planned scan range on the topogram (D260), in mm from the landmark along the patient (+ toward the head), and what it costs: the
/// images (rounded up so the range is covered, backlog ADD-016), the time, the overscan beyond each end and the DLP including it.
/// </summary>
public sealed record ScanPlan(double StartMm, double EndMm, ScanTechnique Technique)
{
    /// <summary>The planned length, mm (start and end may be given either way round).</summary>
    public double LengthMm => Math.Abs(StartMm - EndMm);

    /// <summary>The number of reconstructed slices that cover the range, rounded up.</summary>
    public int Images => Math.Max(1, (int)Math.Ceiling(LengthMm / Technique.SliceMm - 1e-9));

    /// <summary>
    /// Helical overranging beyond each end, mm: half a table feed per rotation, the extra half-turn the reconstruction needs at each end
    /// (a simple model of z-overscan; real scanners with adaptive collimators cut part of it).
    /// </summary>
    public double OverscanEachEndMm => Technique.CollimationMm * Technique.Pitch / 2;

    /// <summary>The table feed per second, mm/s.</summary>
    public double FeedMmPerS => Technique.CollimationMm * Technique.Pitch / Technique.RotationS;

    /// <summary>Exposure time, s: the range plus the overscan at the table's feed.</summary>
    public double ScanTimeS => (LengthMm + 2 * OverscanEachEndMm) / FeedMmPerS;

    /// <summary>CTDIvol, mGy: the protocol's value (it already carries the pitch).</summary>
    public double CtdiVolMGy => Technique.CtdiVolMGy;

    /// <summary>DLP, mGy·cm: CTDIvol times the irradiated length, overscan included.</summary>
    public double DlpMGyCm => CtdiVolMGy * (LengthMm + 2 * OverscanEachEndMm) / 10;
}
