using System.Security.Cryptography;

namespace Olympus.Simulation.Pipeline;

/// <summary>
/// The library's physics data version, part of every <see cref="StageKey"/>: the hand-bumped <see cref="PhysicsVersion"/> plus the
/// SHA-256 of the embedded cross-section table (xcom.bin), of the scattering factors (scattering-factors.bin, used by the Monte Carlo
/// scatter) and of each embedded tube spectrum table. A cached stage result is therefore
/// never reused after the physics code or its data change.
/// </summary>
public static class PhysicsDataVersion
{
    /// <summary>
    /// Bump by hand (any new string) whenever a change to the physics code alters a stage's output for the same inputs (projector, FBP,
    /// BHC, HU calibration, noise, material mixing, scatter). Data changes to xcom.bin, scattering-factors.bin or the spectra are caught
    /// by their hashes without a bump. p5k-1: the unit's detector aperture reaches the projector and the quanta (fill factor), and
    /// FBP keys carry the kernel's key text (Siemens-style kernels: their calibration key). p5k-2 supersedes both p5f-1 (Phase 5
    /// finding 3: ratio smoothing of the Monte Carlo scatter, slice-aware noise proxy) and p5k-1 (the aperture and kernel keys above).
    /// p5b-r1 (on p5k-2): the 5B review fixes change iterative outputs for the same inputs: each output slice reconstructed on its own
    /// (ADMIRE-style sub-slice stacks, count median and support grid per slice), the scatter and bone corrections' gains in the iterative
    /// noise map, and the water check on more requests (pixels outside the table, documented kernel deviations, other ADMIRE-style slices).
    /// p6-5b-1 supersedes both p5k-2 (as Phase 6 left it: no physics change, the stage projections only exposed for previews) and p5b-r1
    /// (Phase 5B, iterative reconstruction): the merge of the two lines, so no stage result cached by either branch alone is reused.
    /// </summary>
    public const string PhysicsVersion = "p6-5b-1";

    private const string XcomResource = "Olympus.Simulation.Resources.xcom.bin";
    private const string ScatteringFactorsResource = "Olympus.Simulation.Resources.scattering-factors.bin";
    private const string SpectraResourcePrefix = "Olympus.Simulation.Resources.spectra.";

    private static readonly Lazy<string> LazyValue = new(Compute, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The version text: "<see cref="PhysicsVersion"/>;xcom=&lt;sha256&gt;;sf=&lt;sha256&gt;;&lt;spectrum resource&gt;=&lt;sha256&gt;…" (computed once).</summary>
    public static string Value => LazyValue.Value;

    private static string Compute()
    {
        var asm = typeof(PhysicsDataVersion).Assembly;
        var parts = new List<string> { PhysicsVersion, "xcom=" + ResourceSha256(XcomResource), "sf=" + ResourceSha256(ScatteringFactorsResource) };
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith(SpectraResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
            parts.Add(name[SpectraResourcePrefix.Length..] + "=" + ResourceSha256(name));
        return string.Join(";", parts);
    }

    private static string ResourceSha256(string name)
    {
        using Stream s = typeof(PhysicsDataVersion).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource {name} is missing from Olympus.Simulation.");
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }
}
