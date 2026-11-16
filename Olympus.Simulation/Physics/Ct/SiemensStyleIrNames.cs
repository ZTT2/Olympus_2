using System.Globalization;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Physics.Ct;

/// <summary>
/// The names an iterative image carries (plan step 5.9g): the profile's display name ("SAFIRE-style"), the Convolution Kernel value (one
/// value, ASCII: the kernel's own name on the current scheme, its iterative twin on the older one, "B30f" → "I30f-style") and the series
/// description's suffix ("Br40 S3 SAFIRE-style"). All ASCII (the DICOM writer sets no Specific Character Set).
/// </summary>
public static class SiemensStyleIrNames
{
    /// <summary>The method family written in the Olympus private block next to the profile.</summary>
    public const string MethodFamily = "Siemens-style iterative";

    /// <summary>The display name of <paramref name="profile"/>: "SAFIRE-style" or "ADMIRE-style".</summary>
    public static string ProfileName(IrProfile profile) => profile switch
    {
        IrProfile.SafireStyle => "SAFIRE-style",
        IrProfile.AdmireStyle => "ADMIRE-style",
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown profile."),
    };

    /// <summary>
    /// The Convolution Kernel (0018,1210) of an iterative image reconstructed with <paramref name="kernelName"/> (a stored name, with or
    /// without "-style"): on the current scheme the kernel keeps its name (Siemens records the iterative method in its own block, the
    /// kernel stays "Br40"); an older-scheme FBP name turns into its iterative twin (B → I, H → J, D → Q, U → V: "B30f" → "I30f-style",
    /// as Siemens' VA40 scanners named SAFIRE kernels). Throws <see cref="ArgumentException"/> for a name that is not a kernel.
    /// </summary>
    public static string ConvolutionKernel(string kernelName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kernelName);
        string bare = kernelName.EndsWith(SiemensStyleKernel.StyleSuffix, StringComparison.Ordinal) ? kernelName[..^SiemensStyleKernel.StyleSuffix.Length] : kernelName;
        ParsedKernelName parsed = KernelName.Parse(bare);
        if (!parsed.IsValid) throw new ArgumentException($"'{kernelName}' is not a kernel name: {parsed.Error!.Message}", nameof(kernelName));
        if (parsed.Older is { } older)
        {
            char letter = older.IsIterative ? older.Letter : IterativeTwin(older.Letter);
            return new OlderKernelName(letter, older.Digits, older.ScanMode).Text + SiemensStyleKernel.StyleSuffix;
        }
        return bare + SiemensStyleKernel.StyleSuffix;
    }

    /// <summary>The series description's suffix, e.g. "Br40 S3 SAFIRE-style".</summary>
    public static string SeriesSuffix(string kernelShortName, int strength, IrProfile profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kernelShortName);
        if (strength is < SiemensStyleIrSettings.MinStrength or > SiemensStyleIrSettings.MaxStrength)
            throw new ArgumentOutOfRangeException(nameof(strength), strength, "Strength must lie in 1–5.");
        return string.Create(CultureInfo.InvariantCulture, $"{kernelShortName} S{strength} {ProfileName(profile)}");
    }

    private static char IterativeTwin(char fbpLetter) => fbpLetter switch
    {
        'B' => 'I',
        'H' => 'J',
        'D' => 'Q',
        'U' => 'V',
        _ => fbpLetter,
    };
}
