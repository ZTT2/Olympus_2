namespace Olympus.Simulation.Physics.Ct;

/// <summary>Apodisation window applied to the ramp filter of filtered backprojection.</summary>
public enum ApodisationWindow
{
    /// <summary>No window: the band-limited Ram-Lak ramp up to the Nyquist frequency.</summary>
    RamLak,
    /// <summary>Hann: 0.5·(1 + cos(π f/f_N)), f_N the Nyquist frequency of the parallel-beam sampling.</summary>
    Hann,
    /// <summary>Shepp-Logan: sinc(f/(2 f_N)) = sin(π f/(2 f_N)) / (π f/(2 f_N)).</summary>
    SheppLogan,
    /// <summary>
    /// Generalised Gaussian in physical frequency: exp(−ln 2 · (f/f½)^a), with f½ = <see cref="FbpKernel.HalfAmplitudeLpPerCm"/> (the
    /// window is 0.5 there) and a = <see cref="FbpKernel.Shape"/>; 2 is a Gaussian, larger values approach a sharp cut-off.
    /// </summary>
    GeneralisedGaussian,
}

/// <summary>
/// A generic reconstruction kernel (the generic family behind <see cref="ReconKernels.IReconKernel"/>, plan step 3.4b): the ramp filter
/// times an apodisation window. The window of the generalised-Gaussian kernels is set in physical frequency (lp/cm at the isocentre), so
/// it does not depend on the detector sampling and a calibration to a measured MTF is a change of <see cref="HalfAmplitudeLpPerCm"/> and
/// <see cref="Shape"/> only. Generic kernels are the same on every simulated unit (no per-unit calibration).
/// </summary>
/// <param name="Name">Kernel name stored in the image (e.g. "Standard").</param>
/// <param name="Window">The apodisation window.</param>
/// <param name="HalfAmplitudeLpPerCm">Generalised Gaussian only: frequency where the window is 0.5, lp/cm.</param>
/// <param name="Shape">Generalised Gaussian only: exponent a (&gt; 0).</param>
public sealed record FbpKernel(string Name, ApodisationWindow Window, double HalfAmplitudeLpPerCm = 0.0, double Shape = 0.0)
    : ReconKernels.IReconKernel, ReconKernels.IKernelWindow
{
    /// <summary>The built-in generic kernels in the order the app lists them (Standard first).</summary>
    public static IReadOnlyList<FbpKernel> All => [Standard, Bone, Hann, SheppLogan, RamLak];

    /// <summary>Stage-key text "Name:Window:f½:a" (round-trip numbers), the same text the pipeline keyed generic kernels by before step 3.4b.</summary>
    public string KeyText() => FormattableString.Invariant($"{Name}:{Window}:{HalfAmplitudeLpPerCm:R}:{Shape:R}");

    /// <summary>Millimetres per centimetre (window frequencies are lp/cm, sampling in mm).</summary>
    public const double MmPerCm = 10.0;

    /// <summary>
    /// f½ of <see cref="Standard"/>, lp/cm, calibrated (step 5.5) so the system MTF matches the user's Siemens Br38f constancy values,
    /// 50 % at 3.3 lp/cm and 10 % at 5.7 lp/cm. Measurement: the edge of a 40 mm radius water cylinder in air (70 keV, centred), the
    /// Realistic geometry (1000 views, quarter-offset interleaving, default 5 × 5 sub-rays, noise off), reconstructed on 512² over
    /// 250 mm; edge spread binned by radius at 0.08 mm, differentiated, Hann-windowed over ±8 mm and Fourier-transformed (EdgeMtf in
    /// the tests). The unwindowed Ram-Lak system MTF is 0.854 at 3.3 and 0.617 at 5.7 lp/cm, so the window must be 0.586 and 0.162
    /// there; four refinement passes on the measured MTF of the windowed image gave 50 % at 3.300 and 10 % at 5.701 lp/cm.
    /// FbpKernelCalibrationPhysicsTests re-derives and asserts both points (± 15 %).
    /// </summary>
    public const double StandardHalfAmplitudeLpPerCm = 3.642;

    /// <summary>Shape a of <see cref="Standard"/> (see <see cref="StandardHalfAmplitudeLpPerCm"/>).</summary>
    public const double StandardShape = 2.322;

    /// <summary>f½ of <see cref="Bone"/>, lp/cm (a sharp kernel: near-unity gain to about 6 lp/cm).</summary>
    public const double BoneHalfAmplitudeLpPerCm = 8.0;

    /// <summary>Shape a of <see cref="Bone"/>.</summary>
    public const double BoneShape = 4.0;

    /// <summary>
    /// f½ of <see cref="HeadStandard"/>, lp/cm (D171): calibrated so the voxel path's whole chain (generic-ct-64, Realistic views,
    /// nominal rays, basis resampling and Joseph projection, FBP) reproduces a GE STANDARD head kernel's in-plane MTF, measured on
    /// CQ500-CT-98 (skin-air edges of the thin series, 720 directions: 50 % at 3.9 lp/cm, generalised Gaussian f½ 3.906, a 2.475).
    /// The rest of our chain (MTF over the Standard window, from the like-for-like run) fits f½ 4.79, a 1.76, so the window is the GE
    /// MTF over it, fitted over 0.2–7 lp/cm within 0.035. The phantom's source blur is removed by the generator (the same GE MTF), so
    /// simulated head images carry GE's sharpness once, as the real ones do.
    /// </summary>
    public const double HeadStandardHalfAmplitudeLpPerCm = 5.466;

    /// <summary>Shape a of <see cref="HeadStandard"/> (see <see cref="HeadStandardHalfAmplitudeLpPerCm"/>).</summary>
    public const double HeadStandardShape = 3.640;

    /// <summary>The plain band-limited ramp.</summary>
    public static FbpKernel RamLak { get; } = new("RamLak", ApodisationWindow.RamLak);

    /// <summary>Ramp × Hann.</summary>
    public static FbpKernel Hann { get; } = new("Hann", ApodisationWindow.Hann);

    /// <summary>Ramp × Shepp-Logan.</summary>
    public static FbpKernel SheppLogan { get; } = new("SheppLogan", ApodisationWindow.SheppLogan);

    /// <summary>The soft standard (body) kernel, calibrated to the Br38f constancy MTF, see <see cref="StandardHalfAmplitudeLpPerCm"/>.</summary>
    public static FbpKernel Standard { get; } = new("Standard", ApodisationWindow.GeneralisedGaussian, StandardHalfAmplitudeLpPerCm, StandardShape);

    /// <summary>
    /// The standard head (brain) kernel: sharper than the body <see cref="Standard"/>, as scanners' head kernels are (D171). Not in
    /// <see cref="All"/> (the units' listed kernels and the app's pickers): Sim Rad uses it for head studies; <see cref="ByName"/> finds it.
    /// </summary>
    public static FbpKernel HeadStandard { get; } = new("HeadStandard", ApodisationWindow.GeneralisedGaussian, HeadStandardHalfAmplitudeLpPerCm, HeadStandardShape);

    /// <summary>The sharp bone kernel.</summary>
    public static FbpKernel Bone { get; } = new("Bone", ApodisationWindow.GeneralisedGaussian, BoneHalfAmplitudeLpPerCm, BoneShape);

    /// <summary>The built-in kernel called <paramref name="name"/> (case-insensitive).</summary>
    public static FbpKernel ByName(string name) =>
        TryByName(name) ?? throw new ArgumentException($"No reconstruction kernel '{name}'.", nameof(name));

    /// <summary>The built-in kernel called <paramref name="name"/> (case-insensitive), or null.</summary>
    public static FbpKernel? TryByName(string? name) =>
        All.Append(HeadStandard).FirstOrDefault(k => string.Equals(k.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Window gain at frequency <paramref name="cyclesPerMm"/> for sampling with Nyquist frequency <paramref name="nyquistCyclesPerMm"/>.</summary>
    public double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm)
    {
        double u = Math.Abs(cyclesPerMm) / nyquistCyclesPerMm;
        switch (Window)
        {
            case ApodisationWindow.RamLak:
                return 1.0;
            case ApodisationWindow.Hann:
                return u >= 1.0 ? 0.0 : 0.5 * (1.0 + Math.Cos(Math.PI * u));
            case ApodisationWindow.SheppLogan:
                double a = Math.PI * u / 2.0;
                return a == 0.0 ? 1.0 : Math.Sin(a) / a;
            case ApodisationWindow.GeneralisedGaussian:
                if (!(HalfAmplitudeLpPerCm > 0.0) || !(Shape > 0.0))
                    throw new InvalidOperationException($"Kernel '{Name}': a generalised Gaussian needs a positive f½ and shape.");
                double f = Math.Abs(cyclesPerMm) * MmPerCm / HalfAmplitudeLpPerCm;
                return Math.Exp(-Math.Log(2.0) * Math.Pow(f, Shape));
            default:
                throw new InvalidOperationException($"Unknown window {Window}.");
        }
    }
}
