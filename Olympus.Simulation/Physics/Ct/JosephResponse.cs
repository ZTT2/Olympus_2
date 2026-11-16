using System.Collections.Concurrent;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// M_P, the transfer of <see cref="ParallelJosephProjector"/> on a pixel grid (plan step 5.9b, addendum §2.5): how much of an image
/// frequency the projector carries into its projections, relative to the continuous line integrals of the function the pixels sample.
/// Measured once per pixel size with the projector itself: one centred pixel of value 1 is projected over <see cref="Views"/> angles of
/// the half turn onto bins <see cref="BinsPerPixel"/> times finer than the pixel (Joseph's interpolation makes it a triangle in s of
/// half-width pixel·max(|cos θ|, |sin θ|) and area pixel²), and each profile's Fourier transform is divided by the pixel area. The
/// response along direction θ is that view's (<see cref="At(double, double)"/>); the angle average is <see cref="At(double)"/>. An
/// isotropic sinc²(f·pixel) misses the narrower diagonal response (the iterative engine's β = 0 noise came out 2.6 % low with it in the
/// addendum's toy; −0.4 % with the measured response). Frequencies in cycles/mm at the isocentre; tabulated every
/// 1/(<see cref="SamplesPerCycle"/>·pixel) up to <see cref="MaxFrequencyTimesPixel"/>/pixel, linear between samples and angles, 0 beyond
/// (the response there is below 1e-3).
/// </summary>
public sealed class JosephResponse
{
    /// <summary>Projection angles over the half turn (1°; the response is smooth in θ and has the square grid's 90° symmetry).</summary>
    public const int Views = 180;

    /// <summary>Measurement bins per pixel: the triangle is sampled 64 times across its half-width at θ = 0.</summary>
    public const int BinsPerPixel = 64;

    /// <summary>Table samples per cycle of the pixel frequency 1/pixel.</summary>
    public const int SamplesPerCycle = 128;

    /// <summary>The table ends at f·pixel = this (the angle-averaged sinc² is below 1e-3 there).</summary>
    public const double MaxFrequencyTimesPixel = 4.0;

    /// <summary>Grid of the measurement: 3 × 3 pixels, the impulse in the centre one (at the isocentre).</summary>
    private const int MeasurementMatrix = 3;

    /// <summary>Measurement bins each side of s = 0, in pixels (the triangle reaches at most one pixel out).</summary>
    private const int HalfRangePixels = 2;

    /// <summary>The sampled triangle's area may differ from the pixel's by the sampling error only (≈ 1e-4 at 64 bins per pixel).</summary>
    private const double MaxAreaError = 1e-3;

    private static readonly ConcurrentDictionary<double, JosephResponse> Cache = new();

    private readonly double[] _average;
    private readonly double[][] _byView;

    private JosephResponse(double pixelSpacingMm, double[] average, double[][] byView)
    {
        PixelSpacingMm = pixelSpacingMm;
        _average = average;
        _byView = byView;
    }

    /// <summary>The pixel size the response was measured for, mm.</summary>
    public double PixelSpacingMm { get; }

    /// <summary>The measured response for pixels of <paramref name="pixelSpacingMm"/> (cached per pixel size).</summary>
    public static JosephResponse For(double pixelSpacingMm)
    {
        if (!(pixelSpacingMm > 0.0) || !double.IsFinite(pixelSpacingMm))
            throw new ArgumentOutOfRangeException(nameof(pixelSpacingMm), pixelSpacingMm, "The pixel size must be positive (mm).");
        return Cache.GetOrAdd(pixelSpacingMm, Measure);
    }

    /// <summary>The angle-averaged M_P at <paramref name="cyclesPerMm"/> (absolute value used): 1 at 0, 0 past the table.</summary>
    public double At(double cyclesPerMm) => Interpolate(_average, cyclesPerMm);

    /// <summary>M_P at the 2D frequency (<paramref name="fxCyclesPerMm"/>, <paramref name="fyCyclesPerMm"/>): the response of the views along its direction.</summary>
    public double At(double fxCyclesPerMm, double fyCyclesPerMm)
    {
        double f = Math.Sqrt(fxCyclesPerMm * fxCyclesPerMm + fyCyclesPerMm * fyCyclesPerMm);
        if (f == 0.0) return 1.0;
        double theta = Math.Atan2(fyCyclesPerMm, fxCyclesPerMm);
        if (theta < 0.0) theta += Math.PI; // a projection carries ±f along its normal
        double u = theta / Math.PI * Views;
        int j = (int)Math.Floor(u);
        double t = u - j;
        j %= Views;
        double a = Interpolate(_byView[j], f), b = Interpolate(_byView[(j + 1) % Views], f);
        return a + t * (b - a);
    }

    private double Interpolate(double[] table, double cyclesPerMm)
    {
        double u = Math.Abs(cyclesPerMm) * PixelSpacingMm * SamplesPerCycle;
        int k = (int)Math.Floor(u);
        if (k >= table.Length - 1) return 0.0;
        double t = u - k;
        return table[k] + t * (table[k + 1] - table[k]);
    }

    private static JosephResponse Measure(double pixelSpacingMm)
    {
        var grid = new ReconstructionGrid(MeasurementMatrix, pixelSpacingMm);
        double ds = pixelSpacingMm / BinsPerPixel;
        int half = HalfRangePixels * BinsPerPixel, bins = 2 * half + 1;
        var layout = new ParallelSinogram([0.0], Views, bins, ds, 0.0);
        var projector = new ParallelJosephProjector(layout, grid, maxThreads: 1);
        var impulse = new double[MeasurementMatrix * MeasurementMatrix];
        impulse[impulse.Length / 2] = 1.0;
        double area = pixelSpacingMm * pixelSpacingMm;

        int samples = (int)(MaxFrequencyTimesPixel * SamplesPerCycle) + 1;
        var average = new double[samples];
        var byView = new double[Views][];
        var profile = new double[bins];
        for (int j = 0; j < Views; j++)
        {
            byView[j] = new double[samples];
            projector.ForwardView(impulse, j, profile);
            int lo = Array.FindIndex(profile, v => v != 0.0), hi = Array.FindLastIndex(profile, v => v != 0.0);
            if (lo < 0) throw new InvalidOperationException("The Joseph projection of a pixel is empty.");
            double dc = 0.0;
            for (int b = lo; b <= hi; b++) dc += profile[b] * ds;
            if (Math.Abs(dc / area - 1.0) > MaxAreaError)
                throw new InvalidOperationException(FormattableString.Invariant($"The Joseph projection of a pixel has area {dc / area:R} pixels² (expected 1)."));
            for (int k = 0; k < samples; k++)
            {
                // Real part of the transform: the triangle is centred on s = 0 (the centre pixel sits on the isocentre). Divided by the
                // sampled area (the pixel's, up to the midpoint rule's 1e-4), so M_P(0) = 1 exactly.
                double w = 2.0 * Math.PI * k / (SamplesPerCycle * pixelSpacingMm) * ds, acc = 0.0;
                for (int b = lo; b <= hi; b++) acc += profile[b] * Math.Cos(w * (b - half));
                byView[j][k] = acc * ds / dc;
                average[k] += byView[j][k] / Views;
            }
        }
        return new JosephResponse(pixelSpacingMm, average, byView);
    }
}
