namespace Olympus.Simulation.Physics.Mr;

/// <summary>
/// A patient breathing freely during a series (D267): the body moves front to back as a sine of period <see cref="PeriodS"/>, the
/// anterior abdominal wall by <see cref="AnteriorAmplitudeMm"/> and the back by <see cref="PosteriorAmplitudeMm"/>, linearly between them
/// across the body. Each phase-encode line sees the body where it is at that line's time, so the periodic shift puts ghosts of the moving
/// (bright, fatty) anterior wall along the phase-encode axis (Wood and Henkelman, Med Phys 1985;12:143-151). Through-plane (head-foot) motion
/// and the readout's share of the motion are not modelled; single-shot EPI (DWI) is taken as frozen.
/// </summary>
public sealed record MrBreathing(double PeriodS, double AnteriorAmplitudeMm, double PosteriorAmplitudeMm)
{
    /// <summary>
    /// A patient breathing quietly: 16 breaths a minute, the middle of a resting adult's 12–20 (StatPearls, Physiology, Respiratory Rate,
    /// NCBI Bookshelf NBK537306). The anterior abdominal wall moves 26 mm at end-inhalation in controlled deep breathing (Jourdan et al., Proc
    /// ISMRM 2021, abstract 3183, Results); scaled to quiet breathing by the diaphragm's quiet-to-deep excursion, 0.9 / 3.7 cm (women's lower
    /// limits of normal, Boussuges et al., Chest 2009;135:391-400, abstract), that is 6.3 mm, an amplitude of 3.2 mm. The back lies on the table
    /// and does not move (0 mm).
    /// </summary>
    public static MrBreathing QuietFreeBreathing { get; } = new(60.0 / 16, 26.0 * 0.9 / 3.7 / 2, 0);

    /// <summary>The anterior wall's shift at <paramref name="seconds"/> into the series, mm, for a breath that starts at <paramref name="phase"/> rad.</summary>
    public double ShiftMm(double seconds, double phase) => AnteriorAmplitudeMm * Math.Sin(2 * Math.PI * seconds / PeriodS + phase);

    /// <summary>
    /// When each phase-encode line of <paramref name="s"/> is acquired, s from the series' start: one line per TR for single-echo series,
    /// one shot per TR for echo trains (linear segments: line p in shot p mod lines-per-segment); null for single-shot EPI.
    /// </summary>
    public static double[]? LineSeconds(MrSeries s, int phaseLines)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Kind == MrSequenceKind.DiffusionEpi) return null;
        int perSegment = s.Kind is MrSequenceKind.TurboSpinEcho or MrSequenceKind.InversionRecoveryTse
            ? Math.Max(1, phaseLines / Math.Max(1, s.EchoTrainLength)) : phaseLines;
        var t = new double[phaseLines];
        for (int p = 0; p < phaseLines; p++) t[p] = p % perSegment * s.TrMs / 1000;
        return t;
    }

    /// <summary>
    /// Each acquisition pixel's share of <see cref="AnteriorAmplitudeMm"/> (0 outside the body; <see cref="PosteriorAmplitudeMm"/> /
    /// <see cref="AnteriorAmplitudeMm"/> at the back to 1 at the front), from a slice's tissue fractions (<paramref name="nu"/> ×
    /// <paramref name="nv"/>, sampled along <paramref name="ex"/> and <paramref name="ey"/> at <paramref name="spacingMm"/>), laid out as the
    /// acquisition is (transposed, rows of <paramref name="rowLength"/>, when <paramref name="transposed"/>).
    /// </summary>
    public float[] Weights(float[][] fractions, int nu, int nv, bool transposed, int rowLength,
        (double X, double Y, double Z) ex, (double X, double Y, double Z) ey, double spacingMm)
    {
        ArgumentNullException.ThrowIfNull(fractions);
        int n = nu * nv;
        var body = new bool[n];
        double yMin = double.MaxValue, yMax = double.MinValue;
        for (int iv = 0; iv < nv; iv++)
            for (int iu = 0; iu < nu; iu++)
            {
                int src = iv * nu + iu;
                double sum = 0;
                foreach (float[] f in fractions) sum += f[src];
                if (sum < 0.5) continue;
                body[src] = true;
                double y = ((iu - nu / 2) * ex.Y + (iv - nv / 2) * ey.Y) * spacingMm;
                yMin = Math.Min(yMin, y);
                yMax = Math.Max(yMax, y);
            }
        var w = new float[n];
        if (!(yMax > yMin) || !(AnteriorAmplitudeMm > 0)) return w;
        double back = Math.Clamp(PosteriorAmplitudeMm / AnteriorAmplitudeMm, 0, 1);
        for (int iv = 0; iv < nv; iv++)
            for (int iu = 0; iu < nu; iu++)
            {
                int src = iv * nu + iu;
                if (!body[src]) continue;
                double y = ((iu - nu / 2) * ex.Y + (iv - nv / 2) * ey.Y) * spacingMm;
                double front = (yMax - y) / (yMax - yMin); // LPS: anterior is −y
                w[transposed ? iu * rowLength + iv : src] = (float)(back + (1 - back) * front);
            }
        return w;
    }
}
