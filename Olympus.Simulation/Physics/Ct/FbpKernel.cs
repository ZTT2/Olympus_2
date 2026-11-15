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
/// A reconstruction kernel: the ramp filter times an apodisation window. The window of the generalised-Gaussian kernels is set in
/// physical frequency (lp/cm at the isocentre), so it does not depend on the detector sampling and a calibration to a measured MTF is
/// a change of <see cref="HalfAmplitudeLpPerCm"/> and <see cref="Shape"/> only.
/// </summary>
/// <param name="Name">Kernel name stored in the image (e.g. "Standard").</param>
/// <param name="Window">The apodisation window.</param>
/// <param name="HalfAmplitudeLpPerCm">Generalised Gaussian only: frequency where the window is 0.5, lp/cm.</param>
/// <param name="Shape">Generalised Gaussian only: exponent a (&gt; 0).</param>
public sealed record FbpKernel(string Name, ApodisationWindow Window, double HalfAmplitudeLpPerCm = 0.0, double Shape = 0.0)
{
    /// <summary>Millimetres per centimetre (window frequencies are lp/cm, sampling in mm).</summary>
    public const double MmPerCm = 10.0;

    /// <summary>
    /// Provisional f½ of <see cref="Standard"/>, lp/cm. Chosen so that, with the estimated blur of the generic unit's detector aperture,
    /// focal spot and the two linear interpolations (rebinning, backprojection), the system MTF lands near the user's Br38f target
    /// (50 % at 3.3 lp/cm, 10 % at 5.7 lp/cm): the window must be about 0.67 at 3.3 and 0.25 at 5.7 lp/cm. To be calibrated against
    /// a measured MTF later (a parameter change only).
    /// </summary>
    public const double StandardHalfAmplitudeLpPerCm = 4.2;

    /// <summary>Provisional shape a of <see cref="Standard"/> (see <see cref="StandardHalfAmplitudeLpPerCm"/>).</summary>
    public const double StandardShape = 2.3;

    /// <summary>f½ of <see cref="Bone"/>, lp/cm (a sharp kernel: near-unity gain to about 6 lp/cm).</summary>
    public const double BoneHalfAmplitudeLpPerCm = 8.0;

    /// <summary>Shape a of <see cref="Bone"/>.</summary>
    public const double BoneShape = 4.0;

    /// <summary>The plain band-limited ramp.</summary>
    public static FbpKernel RamLak { get; } = new("RamLak", ApodisationWindow.RamLak);

    /// <summary>Ramp × Hann.</summary>
    public static FbpKernel Hann { get; } = new("Hann", ApodisationWindow.Hann);

    /// <summary>Ramp × Shepp-Logan.</summary>
    public static FbpKernel SheppLogan { get; } = new("SheppLogan", ApodisationWindow.SheppLogan);

    /// <summary>The soft standard (body) kernel; provisional parameters, see <see cref="StandardHalfAmplitudeLpPerCm"/>.</summary>
    public static FbpKernel Standard { get; } = new("Standard", ApodisationWindow.GeneralisedGaussian, StandardHalfAmplitudeLpPerCm, StandardShape);

    /// <summary>The sharp bone kernel.</summary>
    public static FbpKernel Bone { get; } = new("Bone", ApodisationWindow.GeneralisedGaussian, BoneHalfAmplitudeLpPerCm, BoneShape);

    /// <summary>The built-in kernel called <paramref name="name"/> (case-insensitive).</summary>
    public static FbpKernel ByName(string name) =>
        new[] { RamLak, Hann, SheppLogan, Standard, Bone }.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"No reconstruction kernel '{name}'.", nameof(name));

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
