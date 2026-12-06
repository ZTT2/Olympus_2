namespace Olympus.Simulation.Geometry.Scanner;

/// <summary>A reconstruction kernel the console offers (D277): generic names, each standing for one of the image engine's kernels.</summary>
public enum CtKernelChoice
{
    /// <summary>Soft tissue (the engine's Standard kernel).</summary>
    SoftTissue,
    /// <summary>Head soft tissue (HeadStandard).</summary>
    Head,
    /// <summary>Lung: sharp, for the lung parenchyma (the engine's Bone kernel, read in a lung window).</summary>
    Lung,
    /// <summary>Bone: sharp (Bone).</summary>
    Bone,
}

/// <summary>
/// The scan technique set on the console's technique card (D277): tube voltage, quality reference mAs (effective mAs = mA × rotation ÷
/// pitch, at the reference patient size), tube current modulation, rotation time, pitch, detector rows × row width, reconstructed slice
/// thickness, kernel, and which CTDI phantom the scan is quoted in (16 cm head, 32 cm body). The dose is a generic 64-row scanner's:
/// normalised CTDIw per 100 mAs at 120 kV of 7.6 mGy (32 cm) and 16.5 mGy (16 cm), times (kV/120)^2.6, with a penumbra of 3 mm that a
/// narrow collimation pays for (overbeaming). Modulation scales the effective mAs with the patient's effective diameter. Pure.
/// </summary>
public sealed record CtTechnique(
    double Kv,
    double RefMas,
    bool Modulation,
    double RotationS,
    double Pitch,
    int Rows,
    double RowMm,
    double SliceMm,
    CtKernelChoice Kernel,
    bool HeadPhantom)
{
    public static readonly IReadOnlyList<double> KvChoices = [70, 80, 100, 120, 140];
    public static readonly IReadOnlyList<double> RotationChoices = [0.28, 0.33, 0.5, 0.75, 1.0];
    public static readonly IReadOnlyList<(int Rows, double RowMm)> CollimationChoices = [(16, 1.2), (32, 0.6), (64, 0.6), (128, 0.6)];
    public static readonly IReadOnlyList<double> SliceChoices = [0.6, 1, 1.5, 3, 5];

    public const double MinPitch = 0.35, MaxPitch = 1.5, MinRefMas = 10, MaxRefMas = 800;

    /// <summary>The tube's highest current, mA: a technique that needs more is held there (and gets noisier than asked).</summary>
    public const double TubeMaxMa = 800;

    /// <summary>The effective diameter modulation holds the reference mAs at: 30 cm for the body (about 75 kg), 17 cm for the head.</summary>
    public double ReferenceDiameterCm => HeadPhantom ? 17 : 30;

    /// <summary>Normalised CTDIw per 100 mAs at 120 kV, mGy.</summary>
    public double CtdiwPer100MasAt120 => HeadPhantom ? 16.5 : 7.6;

    /// <summary>Total collimation at the isocentre, mm.</summary>
    public double CollimationMm => Rows * RowMm;

    /// <summary>"64 × 0.6 mm".</summary>
    public string CollimationText => $"{Rows} × {RowMm:0.0##} mm";

    /// <summary>How much modulation raises or lowers the effective mAs for a patient of <paramref name="diameterCm"/> (1 with it off).</summary>
    public double ModulationFactor(double diameterCm) =>
        !Modulation || diameterCm <= 0 ? 1 : Math.Clamp(Math.Pow(diameterCm / ReferenceDiameterCm, HeadPhantom ? 1 : 2), 0.4, 2.5);

    /// <summary>The mA the tube runs at for this patient (the mean over the scan, with modulation).</summary>
    public double MeanMa(double diameterCm) => Math.Min(TubeMaxMa, RefMas * ModulationFactor(diameterCm) * Pitch / RotationS);

    /// <summary>True when the patient needs more current than the tube has: the scan is held at <see cref="TubeMaxMa"/>.</summary>
    public bool AtTubeLimit(double diameterCm) => RefMas * ModulationFactor(diameterCm) * Pitch / RotationS > TubeMaxMa;

    /// <summary>The effective mAs the scan delivers for this patient (mA × rotation ÷ pitch).</summary>
    public double EffectiveMas(double diameterCm) => MeanMa(diameterCm) * RotationS / Pitch;

    /// <summary>The CTDIvol the console shows for this patient, mGy, in the phantom of <see cref="HeadPhantom"/>.</summary>
    public double CtdiVolMGy(double diameterCm) =>
        CtdiwPer100MasAt120 / 100 * Math.Pow(Kv / 120, 2.6) * EffectiveMas(diameterCm) * Overbeaming;

    /// <summary>Penumbra dose a narrow beam wastes, relative to a 38.4 mm beam.</summary>
    public double Overbeaming => (CollimationMm + 3) / CollimationMm / ((38.4 + 3) / 38.4);

    /// <summary>
    /// Image noise relative to <paramref name="reference"/> for the same patient: quantum noise goes as 1/√(dose reaching the detector ×
    /// slice thickness); a sharp kernel roughly doubles it.
    /// </summary>
    public double NoiseRelativeTo(CtTechnique reference, double diameterCm)
    {
        ArgumentNullException.ThrowIfNull(reference);
        double Signal(CtTechnique t) => t.EffectiveMas(diameterCm) * Math.Pow(t.Kv / 120, 2.6) * t.SliceMm / (KernelNoise(t.Kernel) * KernelNoise(t.Kernel));
        return Math.Sqrt(Signal(reference) / Signal(this));
    }

    private static double KernelNoise(CtKernelChoice k) => k is CtKernelChoice.Lung or CtKernelChoice.Bone ? 2.2 : 1;

    /// <summary>The technique as the range plan uses it (table feed, time, overscan and CTDIvol for this patient).</summary>
    public ScanTechnique ToScanTechnique(double diameterCm) => new(CollimationMm, Pitch, RotationS, SliceMm, CtdiVolMGy(diameterCm));

    /// <summary>What is wrong with the technique, or null: pitch and reference mAs within the scanner's limits.</summary>
    public string? Problem() =>
        Pitch < MinPitch || Pitch > MaxPitch ? $"Pitch must be between {MinPitch} and {MaxPitch}."
        : RefMas < MinRefMas || RefMas > MaxRefMas ? $"Reference mAs must be between {MinRefMas} and {MaxRefMas}."
        : SliceMm < RowMm - 1e-9 ? $"A slice can't be thinner than a detector row ({RowMm} mm)."
        : null;

    /// <summary>Sim Rad's own protocol technique for a body region (generic values close to common adult protocols).</summary>
    public static CtTechnique For(BodyRegion region) => region switch
    {
        BodyRegion.Head => new(120, 340, true, 1.0, 0.55, 32, 0.6, 5, CtKernelChoice.Head, true),
        BodyRegion.Neck => new(120, 150, true, 0.5, 0.8, 64, 0.6, 3, CtKernelChoice.SoftTissue, false),
        BodyRegion.Chest => new(120, 110, true, 0.5, 1.2, 64, 0.6, 1, CtKernelChoice.SoftTissue, false),
        BodyRegion.Legs => new(120, 100, true, 0.5, 0.9, 64, 0.6, 3, CtKernelChoice.SoftTissue, false),
        _ => new(120, 180, true, 0.5, 1.0, 64, 0.6, 5, CtKernelChoice.SoftTissue, false),
    };
}

/// <summary>
/// The topogram a protocol takes (D277): where it starts from the landmark (+ toward the head, mm), how long it is, and its views. A real
/// topogram covers only the range the exam is expected to scan plus a margin (ALARA), not the whole patient.
/// </summary>
public sealed record TopogramPlanSetting(double StartMm, double LengthMm, bool Ap, bool Lateral)
{
    /// <summary>The topogram's dose: a low-mA projection, CTDIvol per view (mGy) and the table speed (mm/s).</summary>
    public const double CtdiVolPerViewMGy = 0.12, SpeedMmPerS = 200;

    public int Views => (Ap ? 1 : 0) + (Lateral ? 1 : 0);

    /// <summary>The topogram's DLP, mGy·cm (every view).</summary>
    public double DlpMGyCm => CtdiVolPerViewMGy * Views * LengthMm / 10;

    /// <summary>The exposure time of all its views, s.</summary>
    public double ExposureS => Views * LengthMm / SpeedMmPerS;

    /// <summary>A protocol's default topogram for a body region, with the landmark where a technologist puts it for that region.</summary>
    public static TopogramPlanSetting For(BodyRegion region) => region switch
    {
        BodyRegion.Head => new(120, 300, false, true),
        BodyRegion.Neck => new(60, 330, true, true),
        BodyRegion.Chest => new(60, 450, true, false),
        BodyRegion.Abdomen or BodyRegion.Pelvis => new(60, 620, true, false),
        BodyRegion.Legs => new(60, 1000, true, false),
        _ => new(60, 500, true, false),
    };
}
