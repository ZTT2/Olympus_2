using System.Text.Json;
using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7d2: the older-name mapping in <c>siemens-style.json</c> follows the addendum's own rule, nominal against nominal. An older
/// kernel with a VA40 description band maps to the whole index of its family whose nominal ρ10 (Siemens' table ρ50 × the shape's own
/// MTF10/MTF50 ratio at that index) lies inside the band and closest to its centre; the finer-noise, dual-energy and high-contrast kernels
/// (B41, H31, H41, D30, B80) take their twin's index with their own sub-type. Bands and twins come from
/// <c>Fixtures/simulation/real-kernel-targets.json</c>.
/// </summary>
public class OlderKernelMappingTests
{
    /// <summary>The older kernels whose index the rule picks (B31's Bf37 comes from the addendum, one index above the closest; it is checked against its band only).</summary>
    private static readonly string[] RulePicked = ["B20", "B30", "B40", "B50", "B60", "H30", "H40"];

    internal static JsonDocument Targets() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "simulation", "real-kernel-targets.json")));

    /// <summary>VA40 band (lp/cm) of each older kernel with a description category.</summary>
    internal static Dictionary<string, (double Lo, double Hi)> Va40Rho10Bands(JsonDocument targets)
    {
        JsonElement va40 = targets.RootElement.GetProperty("va40");
        var bands = va40.GetProperty("categories").EnumerateArray().ToDictionary(c => c.GetProperty("category").GetString()!,
            c => (c.GetProperty("rho10LpPerCm")[0].GetDouble(), c.GetProperty("rho10LpPerCm")[1].GetDouble()));
        return va40.GetProperty("olderKernels").EnumerateArray().ToDictionary(o => o.GetProperty("older").GetString()!, o => bands[o.GetProperty("category").GetString()!]);
    }

    /// <summary>Nominal ρ10 (lp/cm): Siemens' table ρ50 at the index × the target shape's own MTF10/MTF50 ratio there.</summary>
    internal static double NominalRho10(KernelName kernel)
    {
        SiemensStyleTarget t = SiemensStyleKernels.Target(kernel);
        return ResolutionIndex.NominalRho50LpPerCm(kernel.Index) * t.Rho10LpPerCm / t.Rho50LpPerCm;
    }

    private static KernelName Mapped(string older) => KernelName.Of(SiemensStyleTable.BuiltIn.CurrentNameFor(older) ?? throw new KeyNotFoundException($"{older} has no mapping"));

    [Fact]
    public void Older_kernels_with_a_va40_band_map_to_the_index_closest_to_the_band_centre()
    {
        using JsonDocument targets = Targets();
        Dictionary<string, (double Lo, double Hi)> bands = Va40Rho10Bands(targets);
        var failures = new List<string>();
        foreach (string older in RulePicked)
        {
            KernelName mapped = Mapped(older);
            (double lo, double hi) = bands[older];
            SiemensStyleFamily family = SiemensStyleTable.BuiltIn.Family(mapped.Family)!;
            int best = Enumerable.Range(family.MinIndex, family.MaxIndex - family.MinIndex + 1)
                .Select(i => new KernelName(mapped.Type, mapped.SubType, i))
                .Where(k => NominalRho10(k) is var r && r >= lo && r <= hi)
                .MinBy(k => Math.Abs(NominalRho10(k) - (lo + hi) / 2))?.Index ?? -1;
            if (best != mapped.Index) failures.Add($"{older}: maps to {mapped.ShortName}, the rule picks index {best} (band {lo}-{hi})");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact]
    public void Every_older_kernel_with_a_band_has_its_nominal_rho10_inside_it()
    {
        using JsonDocument targets = Targets();
        var failures = new List<string>();
        foreach ((string older, (double lo, double hi)) in Va40Rho10Bands(targets))
        {
            double r = NominalRho10(Mapped(older));
            if (r < lo || r > hi) failures.Add($"{older} -> {Mapped(older).ShortName}: nominal rho10 {r:0.000} outside {lo}-{hi}");
        }
        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact]
    public void Finer_noise_dual_energy_and_high_contrast_kernels_take_their_twins_index()
    {
        using JsonDocument targets = Targets();
        int count = 0;
        foreach (JsonElement e in targets.RootElement.GetProperty("va40").GetProperty("twins").EnumerateArray())
        {
            count++;
            string older = e.GetProperty("older").GetString()!, twin = e.GetProperty("twin").GetString()!, family = e.GetProperty("family").GetString()!;
            KernelName mapped = Mapped(older);
            Assert.Equal((family, Mapped(twin).Index), (mapped.Family, mapped.Index));
            Assert.True(KernelName.Parse(older + "f").IsOffered, older);
        }
        Assert.Equal(5, count);
        Assert.Equal("Br50", SiemensStyleTable.BuiltIn.CurrentNameFor("B60")); // needed by the DKFZ check (5.7d2)
    }
}
