using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// A calibrated kernel limited to the pixel grid's Nyquist frequency 1/(2·pixel) for the iterative engine (plan step 5.9b, lead's
/// decisions after 5.9c and after the kernels' review rebase): where the kernel's ρ50 × pixel exceeds <see cref="MaxRho50TimesPixel"/>
/// (its 50 % MTF lies above 0.6 of the pixel Nyquist frequency, so the kernel still passes much of its band near and above what the pixels
/// can show), the engine does not chase that sharpness through the pixel lattice's aliases (its β = 0 identity fails there: noise
/// 0.96–0.99 of FBP's on 0.4 mm pixels and ρ50/ρ10 2–7 % low on 0.6–1.0 mm pixels for unlimited kernels at ρ50 × pixel 0.25–0.48, and
/// the strength fit would calibrate against a target the image cannot show) but runs A(f) rolled off by a Hann taper from
/// <see cref="TaperStartFraction"/> of the pixel Nyquist frequency to 0 at it, and says so (<see cref="LimitedNote"/>). The taper rule is
/// the one that held the identity above the former 0.5 limit; with the limit at 0.3 a kernel just over it keeps its ρ50 (it lies below the
/// taper's start) and loses only the band near the pixel Nyquist frequency. FBP with this window is the engine's β = 0 reference.
/// Frequencies in cycles/mm unless named in lp/cm.
/// </summary>
public sealed class PixelLimitedKernel : IKernelWindow
{
    /// <summary>
    /// ρ50 (cycles/mm) × pixel (mm) above which the engine limits a kernel: ρ50 above 0.6 of the pixel Nyquist frequency (0.3 of the 0.5
    /// cycles per pixel). Lead's decision after the rebase onto the kernels' review fixes; it was 0.5 (ρ50 above the pixel Nyquist frequency).
    /// </summary>
    public const double MaxRho50TimesPixel = 0.3;

    /// <summary>The taper starts at this fraction of the pixel Nyquist frequency (a quarter of the band rolls off, as a Hann window's top half).</summary>
    public const double TaperStartFraction = 0.75;

    /// <summary>Frequency samples of the search for the reached ρ50 between 0 and the pixel Nyquist frequency.</summary>
    private const int SearchSamples = 2000;

    private PixelLimitedKernel(KernelCalibration kernel, double pixelMm)
    {
        Kernel = kernel;
        PixelMm = pixelMm;
        PixelNyquistCyclesPerMm = 0.5 / pixelMm;
        double nyquistLpPerCm = PixelNyquistCyclesPerMm * FbpKernel.MmPerCm;
        ReachedRho50LpPerCm = nyquistLpPerCm;
        for (int i = 1; i <= SearchSamples; i++)
        {
            double f = nyquistLpPerCm * i / SearchSamples;
            if (kernel.ReachedMtf(f) * Taper(f / FbpKernel.MmPerCm) < SiemensStyleTarget.HalfLevel) { ReachedRho50LpPerCm = f; break; }
        }
        Key = string.Create(CultureInfo.InvariantCulture, $"{kernel.Key}|pixel-limited@{pixelMm:R}");
    }

    /// <summary>The calibrated kernel.</summary>
    public KernelCalibration Kernel { get; }

    /// <summary>The pixel size, mm.</summary>
    public double PixelMm { get; }

    /// <summary>The pixel grid's Nyquist frequency, cycles/mm.</summary>
    public double PixelNyquistCyclesPerMm { get; }

    /// <summary>The analytic ρ50 the limited window reaches with the unit's blur, lp/cm.</summary>
    public double ReachedRho50LpPerCm { get; }

    /// <summary>Cache key: the kernel's and the pixel size.</summary>
    public string Key { get; }

    /// <summary>
    /// The ASCII note for the result, e.g. "Br69 limited to MTF50 6.4 of 8.7 lp/cm by 0.8 mm pixels (iterative, MTF50 x pixel above 0.3:
    /// rolled off from 4.7 to 6.3 lp/cm)".
    /// </summary>
    public string LimitedNote => string.Create(CultureInfo.InvariantCulture,
        $"{Kernel.Kernel.Kernel.ShortName} limited to MTF50 {ReachedRho50LpPerCm:0.0} of {Kernel.AimRho50LpPerCm:0.0} lp/cm by {PixelMm:0.0##} mm pixels "
        + $"(iterative, MTF50 x pixel above {MaxRho50TimesPixel:0.0##}: rolled off from {TaperStartFraction * PixelNyquistCyclesPerMm * FbpKernel.MmPerCm:0.0} "
        + $"to {PixelNyquistCyclesPerMm * FbpKernel.MmPerCm:0.0} lp/cm)");

    /// <summary>True when the engine limits <paramref name="kernel"/> on pixels of <paramref name="pixelMm"/> (ρ50 × pixel above <see cref="MaxRho50TimesPixel"/>).</summary>
    public static bool Applies(KernelCalibration kernel, double pixelMm)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        if (!(pixelMm > 0.0) || !double.IsFinite(pixelMm)) throw new ArgumentOutOfRangeException(nameof(pixelMm), pixelMm, "The pixel size must be positive (mm).");
        return kernel.AimRho50LpPerCm / FbpKernel.MmPerCm * pixelMm > MaxRho50TimesPixel;
    }

    /// <summary>The window the engine runs for <paramref name="kernel"/> on pixels of <paramref name="pixelMm"/>: the kernel itself, or limited (<see cref="Applies"/>).</summary>
    public static IKernelWindow For(KernelCalibration kernel, double pixelMm) => Applies(kernel, pixelMm) ? new PixelLimitedKernel(kernel, pixelMm) : kernel;

    /// <summary>The cache key of the window <see cref="For"/> returns.</summary>
    public static string KeyOf(IKernelWindow window) => window switch
    {
        PixelLimitedKernel p => p.Key,
        KernelCalibration k => k.Key,
        _ => throw new ArgumentException("Only calibrated or pixel-limited kernels have a key.", nameof(window)),
    };

    /// <inheritdoc />
    public double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm) => Kernel.WindowGain(cyclesPerMm, nyquistCyclesPerMm) * Taper(cyclesPerMm);

    private double Taper(double cyclesPerMm)
    {
        double f = Math.Abs(cyclesPerMm), start = TaperStartFraction * PixelNyquistCyclesPerMm;
        if (f <= start) return 1.0;
        if (f >= PixelNyquistCyclesPerMm) return 0.0;
        return 0.5 * (1.0 + Math.Cos(Math.PI * (f - start) / (PixelNyquistCyclesPerMm - start)));
    }
}
