namespace Olympus.Simulation.Physics.Radiography;

/// <summary>How the mAs of a radiograph is set: from a technique chart (manual) or by automatic exposure control.</summary>
public enum ExposureMode
{
    /// <summary>A manual technique from a chart built to reach the target exposure index for this patient (Hoerner 2022's method), rounded to the R'10 mAs steps.</summary>
    Manual,

    /// <summary>Automatic exposure control: the exposure stops when the chosen fields reach the receptor kerma of the target exposure index.</summary>
    Aec,
}

/// <summary>
/// One measuring field on the panel (an AEC chamber cell, or the region the exposure index is read from), in mm from the panel centre
/// along the panel's U (columns) and V (rows) axes.
/// </summary>
public sealed record ExposureField(string Name, double CentreUMm, double CentreVMm, double WidthMm, double HeightMm);

/// <summary>
/// Exposure index and exposure control (IEC 62494-1, D11): EI = 100 × receptor air kerma in µGy (RQA5-equivalent) averaged over the
/// fields of interest, DI = 10 log10(EI / EI_T). The AEC is idealised: its cells read the panel's own signal (as a detector-based AEC
/// does), so it stops at the target exactly; an ion chamber's different energy response is not modelled.
/// <para>Field positions are generic, not cited (the manufacturer gives the cell count only, <see cref="DxReference.WallAecFields"/> and
/// <see cref="DxReference.TableAecFields"/>): two upper lateral cells over the lungs for a PA chest, a centre cell for a lateral chest
/// and for the pelvis.</para>
/// </summary>
public static class ExposureControl
{
    /// <summary>The R'10 series (ISO 3: preferred numbers) used for mAs steps.</summary>
    private static readonly double[] R10 = [1.0, 1.25, 1.6, 2.0, 2.5, 3.2, 4.0, 5.0, 6.3, 8.0];

    /// <summary>The two upper lateral cells (over the lungs) of a 3- or 5-cell chamber, generic geometry.</summary>
    public static IReadOnlyList<ExposureField> LungFields { get; } =
    [
        new("Right lung", -80, -40, 60, 60),
        new("Left lung", 80, -40, 60, 60),
    ];

    /// <summary>The centre cell, generic geometry.</summary>
    public static IReadOnlyList<ExposureField> CentreField { get; } = [new("Centre", 0, 0, 60, 60)];

    /// <summary>Mean of <paramref name="image"/> (per pixel) over <paramref name="fields"/> of <paramref name="g"/>.</summary>
    public static double MeanOver(float[] image, ProjectionGeometry g, IReadOnlyList<ExposureField> fields)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(g);
        double sum = 0.0;
        long n = 0;
        foreach (ExposureField f in fields)
        {
            int c0 = Math.Max(0, (int)Math.Round((f.CentreUMm - f.WidthMm / 2) / g.PitchMm + (g.Columns - 1) / 2.0));
            int c1 = Math.Min(g.Columns - 1, (int)Math.Round((f.CentreUMm + f.WidthMm / 2) / g.PitchMm + (g.Columns - 1) / 2.0));
            int r0 = Math.Max(0, (int)Math.Round((f.CentreVMm - f.HeightMm / 2) / g.PitchMm + (g.Rows - 1) / 2.0));
            int r1 = Math.Min(g.Rows - 1, (int)Math.Round((f.CentreVMm + f.HeightMm / 2) / g.PitchMm + (g.Rows - 1) / 2.0));
            for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++) { sum += image[r * g.Columns + c]; n++; }
        }
        if (n == 0) throw new ArgumentException("The fields lie outside the panel.", nameof(fields));
        return sum / n;
    }

    /// <summary>Exposure index of a receptor-kerma image (µGy, RQA5-equivalent) over <paramref name="fields"/>.</summary>
    public static double ExposureIndex(float[] kermaMicroGray, ProjectionGeometry g, IReadOnlyList<ExposureField> fields) =>
        DxReference.EiPerMicroGray.Value * MeanOver(kermaMicroGray, g, fields);

    /// <summary>Deviation index DI = 10 log10(EI / EI_T).</summary>
    public static double DeviationIndex(double ei, double targetEi) => 10.0 * Math.Log10(ei / targetEi);

    /// <summary>
    /// The mAs for <paramref name="mode"/>: <paramref name="kermaPerMas"/> is the expected (noise-free) receptor kerma per mAs, read over
    /// <paramref name="fields"/>. AEC gives the exact mAs to the target; a manual chart gives the nearest R'10 step.
    /// </summary>
    public static double Mas(ExposureMode mode, float[] kermaPerMas, ProjectionGeometry g, IReadOnlyList<ExposureField> fields, double targetEi)
    {
        double eiPerMas = ExposureIndex(kermaPerMas, g, fields);
        if (!(eiPerMas > 0)) throw new InvalidOperationException("No signal reaches the exposure fields.");
        double mas = targetEi / eiPerMas;
        return mode == ExposureMode.Aec ? mas : NearestR10(mas);
    }

    /// <summary>The R'10 value nearest to <paramref name="mas"/> on a log scale.</summary>
    public static double NearestR10(double mas)
    {
        if (!(mas > 0)) throw new ArgumentOutOfRangeException(nameof(mas), mas, "The mAs must be positive.");
        double decade = Math.Pow(10, Math.Floor(Math.Log10(mas)));
        double best = double.NaN, bestErr = double.PositiveInfinity;
        foreach (double d in new[] { decade / 10, decade, decade * 10 })
            foreach (double r in R10)
            {
                double v = r * d, err = Math.Abs(Math.Log(v / mas));
                if (err < bestErr) { bestErr = err; best = v; }
            }
        return best;
    }
}
