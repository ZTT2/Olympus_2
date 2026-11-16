using System.Globalization;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>Which window the engine runs for a kernel on a pixel grid, and its refusal of kernels its loop cannot take.</summary>
public static partial class SiemensStyleIr
{
    /// <summary>
    /// The window the engine runs (and FBP is its β = 0 reference) for <paramref name="kernel"/> on pixels of <paramref name="pixelMm"/>:
    /// the kernel, or where its ρ50 × pixel exceeds <see cref="PixelLimitedKernel.MaxRho50TimesPixel"/>, the kernel limited to the pixel
    /// Nyquist frequency (<see cref="PixelLimitedKernel"/>).
    /// </summary>
    public static IKernelWindow EngineKernel(KernelCalibration kernel, double pixelMm) => PixelLimitedKernel.For(kernel, pixelMm);

    /// <summary>
    /// The ρ50 (lp/cm) of the window the engine runs: the kernel's aim, or the pixel-limited window's reached ρ50. The image-loop rule and
    /// the strength table are looked up at it.
    /// </summary>
    public static double EngineRho50LpPerCm(KernelCalibration kernel, double pixelMm) =>
        EngineKernel(kernel, pixelMm) is PixelLimitedKernel p ? p.ReachedRho50LpPerCm : kernel.AimRho50LpPerCm;

    /// <summary>
    /// The pixel size (mm) at which the prior's Huber knee is the addendum's δ = 1.5 noise SDs of a neighbour difference: 0.45 mm, the ACR
    /// teaching pixel size at which 5.9d checked the low-contrast edge rule with δ = 1.5.
    /// </summary>
    public const double HuberReferencePixelMm = 0.45;

    /// <summary>
    /// The prior's Huber knee on pixels of <paramref name="pixelMm"/>: δ·pixel/<see cref="HuberReferencePixelMm"/> noise SDs of a neighbour
    /// difference, i.e. a knee on the gradient (δ noise SDs per 0.45 mm). A fixed knee in neighbour-difference units kept more of a
    /// low-contrast edge on coarse pixels (the edge spans fewer pixels, so its step per neighbour is larger, while the noise's is not once
    /// the pixels are as coarse as its grain): the +20 HU rod edge's ρ50 fell 14 % at 0.45 mm but 6.4 % at 0.8 mm at S3 (5.9d). With the
    /// knee on the gradient it falls 14 % and 15 % (S5: 31 % and 32 %), the bone edge staying within 3 % (5.9d follow-up).
    /// </summary>
    public static double HuberDeltaFor(double pixelMm) => EdgePreservingPrior.DefaultHuberDelta * pixelMm / HuberReferencePixelMm;

    /// <summary>The engine's prior over <paramref name="neighbourhood"/> on pixels of <paramref name="pixelMm"/> (its knee from <see cref="HuberDeltaFor"/>).</summary>
    public static EdgePreservingPrior PriorFor(PriorNeighbourhood neighbourhood, double pixelMm) => new(neighbourhood, HuberDeltaFor(pixelMm));

    /// <summary>
    /// What the strength's noise ratio is measured against (lead's decision E after the 0.3 limit): FBP with the window the engine runs,
    /// i.e. the kernel itself, or for a pixel-limited kernel FBP at the same pixel limit, e.g. "FBP with Br48 limited to 0.7 mm pixels
    /// (MTF50 4.6 lp/cm)". ASCII, for Details and hints (8.7) and the record.
    /// </summary>
    public static string NoiseRatioBasis(KernelCalibration kernel, double pixelMm)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        string name = kernel.Kernel.Kernel.ShortName;
        return EngineKernel(kernel, pixelMm) is PixelLimitedKernel p
            ? string.Create(CultureInfo.InvariantCulture, $"FBP with {name} limited to {pixelMm:0.0##} mm pixels (MTF50 {p.ReachedRho50LpPerCm:0.0} lp/cm)")
            : $"FBP with {name}";
    }

    /// <summary>The note the engine's result carries when it limited <paramref name="kernel"/> on pixels of <paramref name="pixelMm"/>; null otherwise.</summary>
    public static string? LimitedNote(KernelCalibration kernel, double pixelMm) => EngineKernel(kernel, pixelMm) is PixelLimitedKernel p ? p.LimitedNote : null;

    /// <summary>
    /// The I-kernel of <see cref="EngineKernel"/>; throws <see cref="IrKernelRefusedException"/> (naming the kernel and the pixel size) when
    /// the loop cannot take it on these pixels.
    /// </summary>
    public static IterativeKernel IKernelFor(KernelCalibration kernel, double pixelMm, double binSpacingMm, int rawLoops)
    {
        ArgumentNullException.ThrowIfNull(kernel);
        try
        {
            return IterativeKernel.For(EngineKernel(kernel, pixelMm), pixelMm, binSpacingMm, rawLoops);
        }
        catch (InvalidOperationException e)
        {
            throw new IrKernelRefusedException(kernel.Kernel.Kernel.ShortName, pixelMm, e.Message);
        }
    }
}

/// <summary>
/// The iterative engine refused a kernel on a pixel size: its I-kernel's loop transfer reaches 2 there (the raw-data loop would not
/// converge). The message names the kernel and the pixel size and says what to change.
/// </summary>
public sealed class IrKernelRefusedException : InvalidOperationException
{
    /// <summary>A refusal of <paramref name="kernel"/> on <paramref name="pixelMm"/> pixels, with the I-kernel's <paramref name="reason"/>.</summary>
    public IrKernelRefusedException(string kernel, double pixelMm, string reason)
        : base(string.Create(CultureInfo.InvariantCulture,
            $"{kernel} cannot be reconstructed iteratively on {pixelMm:0.0##} mm pixels: {reason} Use smaller pixels, a softer kernel or FBP."))
    {
        Kernel = kernel;
        PixelMm = pixelMm;
    }

    /// <summary>The kernel's short name, e.g. "Br69".</summary>
    public string Kernel { get; }

    /// <summary>The pixel size, mm.</summary>
    public double PixelMm { get; }
}
