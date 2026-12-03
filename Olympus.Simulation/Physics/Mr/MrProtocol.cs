namespace Olympus.Simulation.Physics.Mr;

/// <summary>The kind of pulse sequence of an MR series.</summary>
public enum MrSequenceKind
{
    /// <summary>Single spin echo (T1-weighted SE).</summary>
    SpinEcho,

    /// <summary>Turbo (fast) spin echo.</summary>
    TurboSpinEcho,

    /// <summary>Inversion recovery with a turbo spin-echo readout (FLAIR).</summary>
    InversionRecoveryTse,

    /// <summary>Spoiled 2D gradient echo (T2*-weighted).</summary>
    GradientEcho,

    /// <summary>Gradient echo processed into susceptibility-weighted images.</summary>
    SusceptibilityWeighted,

    /// <summary>Single-shot spin-echo EPI with diffusion weighting (trace images per b-value, plus an ADC map).</summary>
    DiffusionEpi,
}

/// <summary>The in-plane axis along which an axial series is phase encoded; the readout runs along the other one.</summary>
public enum PhaseEncodeAxis
{
    /// <summary>Phase encoding anterior–posterior (LPS y).</summary>
    AnteriorPosterior,

    /// <summary>Phase encoding left–right (LPS x).</summary>
    LeftRight,
}

/// <summary>
/// One axial series of an MR study. Times in ms, FOVs and thickness in mm. <see cref="Source"/> names where the parameters come
/// from; <see cref="UnsourcedParameters"/> lists those that are defaults with no source yet.
/// </summary>
public sealed record MrSeries(
    string Name,
    MrSequenceKind Kind,
    double FieldTesla,
    double TrMs,
    double TeMs,
    int ReadoutMatrix,
    int PhaseMatrix,
    double ReadoutFovMm,
    double PhaseFovMm,
    PhaseEncodeAxis PhaseAxis,
    int Slices,
    double SliceThicknessMm,
    string Source)
{
    /// <summary>Inversion time (inversion recovery only).</summary>
    public double TiMs { get; init; }

    /// <summary>Excitation flip angle in degrees (gradient echo only; spin echoes use 90°).</summary>
    public double FlipDeg { get; init; } = 90;

    /// <summary>Echoes per excitation (turbo spin echo, inversion recovery).</summary>
    public int EchoTrainLength { get; init; } = 1;

    /// <summary>Echo spacing: between refocusing pulses for turbo spin echo, between phase-encode lines for EPI.</summary>
    public double EchoSpacingMs { get; init; }

    /// <summary>Gap between slices in mm.</summary>
    public double SliceGapMm { get; init; }

    /// <summary>b-values in s/mm² (diffusion only); the first is the reference (0).</summary>
    public IReadOnlyList<double> BValues { get; init; } = [];

    /// <summary>In-plane parallel-imaging acceleration (shortens the EPI echo train's effective spacing).</summary>
    public int Acceleration { get; init; } = 1;

    /// <summary>Whether fat is suppressed (spectral inversion); the residue is <see cref="MrProtocols.FatSuppressionResidue"/>.</summary>
    public bool FatSuppression { get; init; }

    /// <summary>Signal averages.</summary>
    public int Averages { get; init; } = 1;

    /// <summary>
    /// Whether the series is a 3D acquisition (slices are partitions of one slab): every partition contributes to every image's
    /// signal averaging, so SNR gains √(slices) over a 2D series. Images are still formed slice by slice.
    /// </summary>
    public bool ThreeDimensional { get; init; }

    /// <summary>Parameters that are defaults without a source yet (to replace with cited values).</summary>
    public IReadOnlyList<string> UnsourcedParameters { get; init; } = [];

    /// <summary>Slice-centre spacing in mm.</summary>
    public double SliceSpacingMm => SliceThicknessMm + SliceGapMm;
}

/// <summary>A named set of series (the stroke protocol at one field strength).</summary>
public sealed record MrProtocol(string Name, double FieldTesla, IReadOnlyList<MrSeries> Series);

/// <summary>
/// The stroke protocols. 1.5 T: Vitali et al., Neuroradiology 2022;64(5):905-913, Table 1 (Siemens Symphony 1.5 T, 12-channel
/// head coil; axial DWI, FLAIR, T2 TSE, T2* GRE, 40 × 4 mm slices). That paper gives no T1 SE, echo train, echo spacing, flip
/// angle or b-value; DWI b = 1000 s/mm² and 2× parallel imaging follow Parikh et al., AJNR 2011;32:365-373 (1.5 T Siemens,
/// b = 1000, acceleration 2). FLAIR and DWI fat suppression follow the OHSU stroke protocol (2023). Values with no source are
/// listed in each series' <see cref="MrSeries.UnsourcedParameters"/>.
/// </summary>
public static class MrProtocols
{
    private const string Vitali = "Vitali et al., Neuroradiology 2022;64:905-913, Table 1 (1.5 T Siemens Symphony)";

    /// <summary>
    /// Fraction of fat signal left after spectral fat suppression. Unsourced default (no in-vivo SPAIR efficiency for the head
    /// found yet).
    /// </summary>
    public const double FatSuppressionResidue = 0.05;

    /// <summary>
    /// White-matter SNR of the b = 0 image of the 1.5 T reference DWI: the minimum b = 0 SNR for unbiased diffusion measures
    /// (≥ 20) used as the reference level. Source: "DTI parameter optimisation for acquisition at 1.5T: SNR
    /// analysis and clinical application", Comput Intell Neurosci 2010 (PMC2804108), Introduction. Other series scale from it by
    /// voxel volume, √(phase-encode lines × averages × readout samples) and B0.
    /// </summary>
    public const double ReferenceWhiteMatterSnr = 20;

    /// <summary>The 1.5 T stroke protocol.</summary>
    public static MrProtocol Stroke1p5T { get; } = new("Stroke, 1.5 T", 1.5,
    [
        new MrSeries("DWI", MrSequenceKind.DiffusionEpi, 1.5, 9000, 106, 180, 180, 250, 280, PhaseEncodeAxis.AnteriorPosterior, 40, 4, Vitali + "; b = 1000 and R = 2 from Parikh 2011")
        {
            BValues = [0, 1000], Acceleration = 2, EchoSpacingMs = 0.9, FatSuppression = true,
            UnsourcedParameters = ["echo spacing 0.9 ms", "readout/phase FOV assignment"],
        },
        new MrSeries("FLAIR", MrSequenceKind.InversionRecoveryTse, 1.5, 6530, 108, 320, 272, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4, Vitali + "; fat suppression from the OHSU stroke protocol")
        {
            TiMs = 2127, EchoTrainLength = 16, EchoSpacingMs = 9, FatSuppression = true,
            UnsourcedParameters = ["echo train length 16", "echo spacing 9 ms", "readout/phase FOV assignment"],
        },
        new MrSeries("T2 TSE", MrSequenceKind.TurboSpinEcho, 1.5, 6950, 102, 320, 256, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4, Vitali)
        {
            EchoTrainLength = 15, EchoSpacingMs = 10.2,
            UnsourcedParameters = ["echo train length 15", "echo spacing 10.2 ms", "readout/phase FOV assignment"],
        },
        new MrSeries("T2* GRE", MrSequenceKind.GradientEcho, 1.5, 1260, 25, 512, 384, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4, Vitali)
        {
            FlipDeg = 20,
            UnsourcedParameters = ["flip angle 20°", "readout/phase FOV assignment"],
        },
        new MrSeries("T1 SE", MrSequenceKind.SpinEcho, 1.5, 500, 15, 256, 192, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4, "Unsourced (not in Vitali 2022); slice set matched to it")
        {
            UnsourcedParameters = ["TR 500 ms", "TE 15 ms", "matrix 256 × 192", "readout/phase FOV assignment"],
        },
    ]);

    /// <summary>The 3 T susceptibility-weighted series (a 3D gradient echo, as in Haacke et al. 2004).</summary>
    public static MrSeries Swi3T { get; } = new("SWI", MrSequenceKind.SusceptibilityWeighted, 3.0, 29, 20, 448, 336, 280, 210, PhaseEncodeAxis.LeftRight, 40, 2,
        "Unsourced 3 T SWI defaults (Haacke et al. 2004 method; parameters to cite)")
    {
        FlipDeg = 15, ThreeDimensional = true,
        UnsourcedParameters = ["TR 29 ms", "TE 20 ms", "flip 15°", "matrix 448 × 336", "2 mm slices"],
    };
}
