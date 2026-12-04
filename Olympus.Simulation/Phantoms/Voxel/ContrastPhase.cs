namespace Olympus.Simulation.Phantoms.Voxel;

/// <summary>The contrast phase a voxel body is imaged in (D217, <see cref="ContrastPhases"/>).</summary>
public enum ContrastPhase
{
    /// <summary>No iodine: every enhancing organ and vessel at its unenhanced CT number.</summary>
    NonContrast,

    /// <summary>Late arterial / CTA (about 35 s): aorta and arteries ~360 HU, organs at their arterial-phase enhancement.</summary>
    Arterial,

    /// <summary>Portal venous (about 70 s): the source scan as it was acquired.</summary>
    PortalVenous,

    /// <summary>Delayed / equilibrium (about 3 min): blood pool and organs washing out together.</summary>
    Delayed,
}

/// <summary>
/// The voxel body at one contrast phase: its CT numbers on the voxel anchors' reference beam (tissue + k·iodine; pass both to the CT
/// request as <c>VoxelBase</c> and <c>VoxelIodine</c>) and its iodine.
/// </summary>
public sealed record ContrastPhantom(ContrastPhase Phase, CtVoxelVolume Volume, IodineMap Iodine);

/// <summary>
/// One row of the phase table (<see cref="ContrastPhases.Rows"/>): the label classes it covers (TotalSegmentator names; a trailing '*' is a
/// prefix), their unenhanced CT number at 120 kV, and how their iodine scales at the arterial and delayed phases. <see cref="Absolute"/>:
/// <see cref="Arterial"/> and <see cref="Delayed"/> are target enhancements (HU above unenhanced), so the phantom's own enhancement is scaled
/// to reach them (vessels, whose phase values are well defined); otherwise they are ratios to the portal-venous enhancement, so the patient's
/// own enhancement is kept (organs). <see cref="Source"/> cites every number.
/// </summary>
public sealed record ContrastEnhancementRow(string Name, IReadOnlyList<string> Classes, double UnenhancedHu, bool Absolute, double Arterial,
    double Delayed, string Source)
{
    /// <summary>Another row whose phase scale this row takes instead of its own (e.g. the heart takes the arteries').</summary>
    public string? ScaleAs { get; init; }

    /// <summary>
    /// The fraction of the reference HU per mg/mL (<see cref="IodineMap.SourceHuPerMgPerMl"/>) at which this class's iodine reads in the
    /// simulated body at the source kV (its own and the body's iodine harden the beam it sees more than the anchors' reference; D217,
    /// measured on RATIC 12358 at 120 kV). The decomposition divides the source's enhancement by it, so simulating gives the source back.
    /// </summary>
    public double IodineReading { get; init; } = 1.0;
}
