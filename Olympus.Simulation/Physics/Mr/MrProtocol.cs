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
/// b = 1000, acceleration 2). FLAIR and DWI fat suppression follow the OHSU stroke protocol (2023). The EPI echo spacing is the
/// MGH Siemens Avanto 1.5 T diffusion protocol printout's (0.8 ms, nmr.mgh.harvard.edu/~andre/MGH_DTI_1500mT.pdf); the T2* GRE
/// flip angle and the 3 T SWI are Nandigam et al., AJNR 2009;30:338-343, Table 1 (Siemens Avanto 1.5 T and Trio 3 T); the T1 SE
/// TR/TE and matrix (256 × 198 for a 240 × 210 mm FOV) are Srivastava et al., J Med Phys 2008;33:162-170, Methods (Siemens Vision
/// 1.5 T). Turbo factors, echo spacings and phase-encode directions follow the Siemens MAGNETOM Avanto 1.5 T (syngo MR B17) protocol
/// printouts of the UCSF QUEST protocol v1.0 (memory.ucsf.edu, UCSFQuest_Protocol_v1.0.pdf, Siemens 1.5 T section: Ax T2star p. 5,
/// Ax FLAIR pp. 7–8, Ax T2 TSE pp. 9–10, DIFFUSION AX p. 11). Which of a series' two FOVs is the readout: the larger, since a Siemens
/// printout states the phase FoV as a percentage of the read FoV and every one of those printouts has it at 87.5 % or 100 %. Values
/// with no source are listed in each series' <see cref="MrSeries.UnsourcedParameters"/>.
/// </summary>
public static class MrProtocols
{
    private const string Vitali = "Vitali et al., Neuroradiology 2022;64:905-913, Table 1 (1.5 T Siemens Symphony)";

    private const string Avanto = "UCSF QUEST protocol v1.0, Siemens Avanto 1.5 T printouts";

    /// <summary>
    /// Fraction of fat signal left after spectral fat saturation: 0.17–0.20 measured with a vendor fat-saturation pulse in vivo
    /// (Xu et al., Magn Reson Imaging 2020;75:156-161, sec. 3.2 and Fig. 4; breast at 3 T, used as a proxy for the head; no brain
    /// or DWI measurement found). The Siemens 1.5 T DWI protocol below uses spectral fat saturation, not SPAIR.
    /// </summary>
    public const double FatSuppressionResidue = 0.18;

    /// <summary>
    /// White-matter SNR of the b = 0 image of the 1.5 T reference DWI: the minimum b = 0 SNR for unbiased diffusion measures
    /// (≥ 20) used as the reference level. Source: Laganà M et al., "DTI parameter optimisation for acquisition at 1.5T: SNR
    /// analysis and clinical application", 2010, doi:10.1155/2010/254032 (PMC2804108), Introduction — a recommended floor, not a
    /// measurement; no measured white-matter SNR with full scaling parameters was found. Other series scale from it by voxel
    /// volume, √(phase-encode lines × averages × readout samples) and B0.
    /// </summary>
    public const double ReferenceWhiteMatterSnr = 20;

    /// <summary>The 1.5 T stroke protocol.</summary>
    public static MrProtocol Stroke1p5T { get; } = new("Stroke, 1.5 T", 1.5,
    [
        new MrSeries("DWI", MrSequenceKind.DiffusionEpi, 1.5, 9000, 106, 180, 180, 280, 250, PhaseEncodeAxis.AnteriorPosterior, 40, 4,
            Vitali + "; b = 1000 and R = 2 from Parikh 2011; phase A>>P from " + Avanto + " p. 11")
        {
            BValues = [0, 1000], Acceleration = 2, EchoSpacingMs = 0.8, FatSuppression = true,
        },
        new MrSeries("FLAIR", MrSequenceKind.InversionRecoveryTse, 1.5, 6530, 108, 320, 272, 280, 250, PhaseEncodeAxis.AnteriorPosterior, 40, 4,
            Vitali + "; fat suppression from the OHSU stroke protocol; turbo factor 16, echo spacing 13 ms and phase A>>P from " + Avanto + " pp. 7-8")
        {
            TiMs = 2127, EchoTrainLength = 16, EchoSpacingMs = 13, FatSuppression = true,
        },
        new MrSeries("T2 TSE", MrSequenceKind.TurboSpinEcho, 1.5, 6950, 102, 320, 256, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4,
            Vitali + "; turbo factor 16, echo spacing 10.2 ms and phase R>>L from " + Avanto + " pp. 9-10")
        {
            EchoTrainLength = 16, EchoSpacingMs = 10.2,
        },
        new MrSeries("T2* GRE", MrSequenceKind.GradientEcho, 1.5, 1260, 25, 512, 384, 280, 250, PhaseEncodeAxis.LeftRight, 40, 4,
            Vitali + "; flip 30° from Nandigam 2009 Table 1; phase R>>L from " + Avanto + " p. 5")
        {
            FlipDeg = 30,
        },
        new MrSeries("T1 SE", MrSequenceKind.SpinEcho, 1.5, 665, 14, 256, 198, 280, 250, PhaseEncodeAxis.AnteriorPosterior, 40, 4,
            "TR/TE and matrix 256 × 198 from Srivastava 2008 (Siemens Vision 1.5 T); slice set matched to Vitali 2022; phase A>>P, the usual choice for an axial (set on the scanner; the practice's physicist, 2026-12-04)"),
    ]);

    private const string Agostini = "Agostini A, Kircher MF, Do RKG, Borgheresi A, et al., Semin Roentgenol 2016;51(4):317-333, Table 1 (routine liver protocol, 1.5 T values)";

    private const string FrontOncol = "Front Oncol 2021;11:586343, Table 2 (axial T2 FS TSE FOV 380 x 285 mm, Siemens Skyra 3 T)";

    /// <summary>Slices of the abdomen protocol when the caller does not set its own count.</summary>
    public const int AbdomenDefaultSlices = 30;

    /// <summary>
    /// The 1.5 T abdomen (liver) protocol (D253) before contrast, all axial, 7 mm slices with a 1 mm gap: Agostini et al., Semin
    /// Roentgenol 2016;51(4):317-333, Table 1 (routine liver protocol; the 1.5 T values, given in brackets): T2-weighted fat-saturated
    /// FRFSE (TR 2500, TE 102, ETL 13, 3 averages, 320 × 192), T1-weighted 2D SPGR out-of-phase and in-phase (TR 210, TE 2.2 and 4.4,
    /// flip 90°, 256 × 128) and fat-saturated DWI (b 0, 50, 500; TR 4000, 12 averages, 128 × 128). That table gives no FOV: the FOV,
    /// 380 × 285 mm (readout left-right, phase anterior-posterior), is the axial T2 FS TSE's of Front Oncol 2021;11:586343, Table 2.
    /// The DWI's TE is "minimum (&lt; 90)" there; the EPI echo spacing and 2× parallel imaging are the head DWI's (above). Its T2 is
    /// respiratory-triggered and the rest breath-held, so no breathing is simulated. <paramref name="slices"/> slices.
    /// </summary>
    public static MrProtocol Abdomen1p5T(int slices = AbdomenDefaultSlices)
    {
        if (slices < 1) throw new ArgumentOutOfRangeException(nameof(slices), slices, "At least one slice.");
        string geometry = "; FOV 380 x 285 mm from " + FrontOncol;
        return new MrProtocol("Abdomen, 1.5 T", 1.5,
        [
            new MrSeries("T2 FS FSE", MrSequenceKind.TurboSpinEcho, 1.5, 2500, 102, 320, 192, 380, 285, PhaseEncodeAxis.AnteriorPosterior, slices, 7,
                Agostini + geometry)
            {
                EchoTrainLength = 13, EchoSpacingMs = 102.0 / 7, FatSuppression = true, Averages = 3, SliceGapMm = 1,
                UnsourcedParameters = ["echo spacing (TE / 7: the effective echo the 7th of 13)"],
            },
            new MrSeries("T1 out-of-phase", MrSequenceKind.GradientEcho, 1.5, 210, 2.2, 256, 128, 380, 285, PhaseEncodeAxis.AnteriorPosterior, slices, 7,
                Agostini + geometry)
            {
                FlipDeg = 90, SliceGapMm = 1,
            },
            new MrSeries("T1 in-phase", MrSequenceKind.GradientEcho, 1.5, 210, 4.4, 256, 128, 380, 285, PhaseEncodeAxis.AnteriorPosterior, slices, 7,
                Agostini + geometry)
            {
                FlipDeg = 90, SliceGapMm = 1,
            },
            new MrSeries("DWI", MrSequenceKind.DiffusionEpi, 1.5, 4000, 70, 128, 128, 380, 285, PhaseEncodeAxis.AnteriorPosterior, slices, 7,
                Agostini + geometry + "; echo spacing 0.8 ms and R = 2 as the head DWI")
            {
                BValues = [0, 50, 500], Averages = 12, FatSuppression = true, EchoSpacingMs = 0.8, Acceleration = 2, SliceGapMm = 1,
                UnsourcedParameters = ["TE 70 ms (the table: minimum, under 90)"],
            },
        ]);
    }

    private const string Biederer = "Biederer J et al., Insights Imaging 2012;3:355-371, Tables 2-3 (lung MRI protocol suggestions: sequences, planes, slice thickness, pixel size)";

    /// <summary>
    /// The 1.5 T chest protocol before contrast (D268) for <paramref name="coverageMm"/> of chest, all transverse, after the expert panel's
    /// general-question lung protocol (Biederer J et al., Insights Imaging 2012;3:355-371, Table 3, with Table 2's pixel sizes): a breath-held
    /// T1-weighted 3D gradient echo, 4 mm, 1.5 × 1.5 mm pixels; a fat-saturated T2-weighted fast spin echo, 4–6 mm (5 mm), 1.8 × 1.5 mm; and
    /// diffusion. The panel gives no TR or TE: the 3D gradient echo takes Agostini 2016 Table 1's 3D SPGR (TR 4.5, TE 1.4–2 (1.7), flip 12°),
    /// the T2 the abdomen's 1.5 T FRFSE above (TR 2500, TE 102, ETL 13, 3 averages) and the DWI the abdomen's. FOV 400 × 320 mm (Front
    /// Oncol 2021;11:586343, Table 2, VIBE; readout left-right). Its coronal half-Fourier and steady-state series are not made (the engine
    /// has neither) and every series is transverse.
    /// </summary>
    public static MrProtocol Chest1p5T(double coverageMm)
    {
        if (!(coverageMm > 0)) throw new ArgumentOutOfRangeException(nameof(coverageMm), coverageMm, "The chest to cover must be positive.");
        int Slices(double spacing) => Math.Max(1, (int)Math.Ceiling(coverageMm / spacing));
        string fov = "; FOV 400 x 320 mm from Front Oncol 2021;11:586343, Table 2 (VIBE)";
        MrSeries t2 = Abdomen1p5T(1).Series.Single(s => s.Name == "T2 FS FSE");
        MrSeries dwi = Abdomen1p5T(1).Series.Single(s => s.Kind == MrSequenceKind.DiffusionEpi);
        return new MrProtocol("Chest, 1.5 T", 1.5,
        [
            new MrSeries("T1 3D GRE", MrSequenceKind.GradientEcho, 1.5, 4.5, 1.7, 256, 208, 400, 320, PhaseEncodeAxis.AnteriorPosterior, Slices(4), 4,
                Biederer + "; TR 4.5, TE 1.4-2 and flip 12 from " + Agostini + " (3D SPGR)" + fov)
            {
                FlipDeg = 12, ThreeDimensional = true,
                UnsourcedParameters = ["TE 1.7 ms (the middle of the 1.4-2 ms given)", "matrix 256 x 208 (from the 1.5 x 1.5 mm pixel)"],
            },
            t2 with
            {
                ReadoutMatrix = 256, PhaseMatrix = 208, ReadoutFovMm = 400, PhaseFovMm = 320, Slices = Slices(6), SliceThicknessMm = 5, SliceGapMm = 1,
                Source = Biederer + "; TR, TE, ETL and averages of the abdomen's T2 FS FSE (" + Agostini + ")" + fov,
                UnsourcedParameters = [.. t2.UnsourcedParameters, "matrix 256 x 208 (near the 1.8 x 1.5 mm pixel)"],
            },
            dwi with
            {
                ReadoutFovMm = 400, PhaseFovMm = 320, Slices = Slices(6), SliceThicknessMm = 5, SliceGapMm = 1,
                Source = Biederer + "; parameters of the abdomen's DWI (" + Agostini + ")" + fov,
            },
        ]);
    }

    /// <summary>
    /// The 3 T susceptibility-weighted series, a 3D gradient echo (Haacke et al. 2004): Nandigam et al., AJNR 2009;30:338-343,
    /// Table 1 (Siemens Trio 3 T: TR 27 ms, TE 21 ms, flip 15°, 448 × 299, 1.2 mm, FOV 224 × 150 mm), within Haacke et al.,
    /// AJNR 2009;30:19-30, Table 2 (3 T: TR 25–35, TE 20, flip 12–17°). Partitions: computed from the same table's acquisition time,
    /// 9 min ÷ (TR 27 ms × 299 phase lines × 1 average) = 66.9, so 67 (80 mm of slab; 63–71 if the 9 min is rounded to the minute), with
    /// no parallel imaging or partial Fourier, which the table does not state. Readout along the larger FOV (224 mm), as above. Phase
    /// left-right, inferred from the same FOV: a head is shorter across than front to back, so a 150 mm phase FOV folds it over least
    /// running across (BrainWeb 04's brain slices, scalp included: 181 mm across, 217 mm front to back; explicit
    /// <c>MrProtocolSourcesTests</c>).
    /// </summary>
    public static MrSeries Swi3T { get; } = new("SWI", MrSequenceKind.SusceptibilityWeighted, 3.0, 27, 21, 448, 299, 224, 150, PhaseEncodeAxis.LeftRight, 67, 1.2,
        "Nandigam et al., AJNR 2009, Table 1 (Siemens Trio 3 T); 67 partitions computed from its 9 min acquisition time; phase R>>L inferred from its 150 mm phase FOV")
    {
        FlipDeg = 15, ThreeDimensional = true,
    };
}
