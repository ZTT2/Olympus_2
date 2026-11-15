using Olympus.Simulation.Physics.Ct.ReconKernels;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7c1: target image MTF shapes of the Siemens-style kernels, computed from T alone (no unit, no filter). T(0) = 1 and
/// T(target ρ50) = 0.5 ± 0.1 % at every offered family's range ends and at whichever of 40/48/56 lie inside; MTF10/MTF50 of Br and Hr
/// 1.71 ± 0.05 up to index 40 and within 1.60–1.72 above; fine-noise ρ10 within 10 % of regular's at the same index; ESF overshoot
/// Qr ≤ 0.5 % &lt; Br &lt; Bv &lt; Bl, with Bl ≥ 10 %.
/// </summary>
public class SiemensStyleKernelsTests
{
    private const double HalfTolerance = 0.001;               // relative, on T(ρ50) = 0.5 and on the 50 % crossing
    private const double LowIndexRatio = 1.71, LowIndexRatioTolerance = 0.05;
    private const double HighIndexRatioMin = 1.60, HighIndexRatioMax = 1.72;
    private const int BumpFreeMaxIndex = 40;                  // regular shapes have no bump up to index 40
    private const double FineNoiseRho10Tolerance = 0.10;
    private const double QuantitativeMaxOvershoot = 0.005, LungMinOvershoot = 0.10;

    private static readonly int[] InsideIndices = [40, 48, 56];

    private static IEnumerable<KernelName> RangeEndsAndInside()
    {
        foreach (SiemensStyleFamily f in SiemensStyleKernels.OfferedFamilies())
            foreach (int index in new[] { f.MinIndex, f.MaxIndex }.Concat(InsideIndices.Where(i => i > f.MinIndex && i < f.MaxIndex)).Distinct())
                yield return KernelName.Of(f.Family + index.ToString("00", System.Globalization.CultureInfo.InvariantCulture));
    }

    private static SiemensStyleTarget Target(string name) => SiemensStyleKernels.Target(KernelName.Of(name));

    [Fact]
    public void Offered_families_are_the_eight_of_version_one()
    {
        Assert.Equal(["Br", "Bf", "Bv", "Bl", "Hr", "Hf", "Hv", "Qr"], SiemensStyleKernels.OfferedFamilies().Select(f => f.Family));
        Assert.False(SiemensStyleKernels.IsOffered(KernelName.Of("Hp38s")));
        Assert.Throws<ArgumentException>(() => SiemensStyleKernels.Target(KernelName.Of("Hc40")));
        Assert.Throws<ArgumentException>(() => SiemensStyleKernels.Target(KernelName.Of("Tr20f")));
    }

    [Fact]
    public void T_is_one_at_zero_and_one_half_at_the_target_rho50()
    {
        var failures = new List<string>();
        int count = 0;
        foreach (KernelName k in RangeEndsAndInside())
        {
            count++;
            SiemensStyleTarget t = SiemensStyleKernels.Target(k);
            Assert.Equal(ResolutionIndex.TargetRho50LpPerCm(k), t.Rho50LpPerCm, 12);
            if (Math.Abs(t.Mtf(0.0) - 1.0) > 1e-12) failures.Add($"{k}: T(0) = {t.Mtf(0.0):R}");
            if (Math.Abs(t.Mtf(t.Rho50LpPerCm) / 0.5 - 1.0) > HalfTolerance) failures.Add($"{k}: T(ρ50) = {t.Mtf(t.Rho50LpPerCm):R}");
            // ρ50 must be the first 50 % crossing, so the bump never makes T dip to 0.5 earlier.
            double crossing = t.FrequencyAtLpPerCm(0.5);
            if (Math.Abs(crossing / t.Rho50LpPerCm - 1.0) > HalfTolerance) failures.Add($"{k}: first 50 % crossing {crossing:F4}, ρ50 {t.Rho50LpPerCm:F4}");
        }
        Assert.True(count >= 30, $"only {count} kernels checked");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Regular_kernels_have_the_measured_mtf10_to_mtf50_ratio()
    {
        var failures = new List<string>();
        foreach (string family in new[] { "Br", "Hr" })
            for (int index = 32; index <= 69; index++)
            {
                SiemensStyleTarget t = SiemensStyleKernels.Target(KernelName.Of(family + index));
                double ratio = t.Rho10LpPerCm / t.Rho50LpPerCm;
                bool ok = index <= BumpFreeMaxIndex
                    ? Math.Abs(ratio - LowIndexRatio) <= LowIndexRatioTolerance
                    : ratio >= HighIndexRatioMin && ratio <= HighIndexRatioMax;
                if (!ok) failures.Add($"{family}{index}: MTF10/MTF50 = {ratio:F3}");
            }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.InRange(Target("Br38").Rho10LpPerCm, 5.60, 5.75); // addendum: the model gives 5.67 (the user's Definition AS measured 5.70–5.72)
    }

    [Fact]
    public void Fine_noise_kernels_keep_rho50_and_have_rho10_within_ten_percent_of_regular()
    {
        foreach ((string fine, string regular, int from, int to) in new[] { ("Bf", "Br", 32, 44), ("Hf", "Hr", 38, 40) })
            for (int index = from; index <= to; index++)
            {
                SiemensStyleTarget f = Target(fine + index), r = Target(regular + index);
                Assert.Equal(r.Rho50LpPerCm, f.Rho50LpPerCm, 12);
                double excess = f.Rho10LpPerCm / r.Rho10LpPerCm - 1.0;
                Assert.True(excess > 0.0 && excess <= FineNoiseRho10Tolerance, $"{fine}{index}: ρ10 {excess:P1} above {regular}{index}");
            }
    }

    [Fact]
    public void Edge_overshoot_rises_from_quantitative_through_regular_and_vascular_to_lung()
    {
        double qr = Target("Qr40").EsfOvershoot(), br = Target("Br40").EsfOvershoot(), bv = Target("Bv40").EsfOvershoot();
        double bl57 = Target("Bl57").EsfOvershoot(), bl64 = Target("Bl64").EsfOvershoot();
        string all = $"Qr40 {qr:P2}, Br40 {br:P2}, Bv40 {bv:P2}, Bl57 {bl57:P2}, Bl64 {bl64:P2}";
        Assert.True(qr <= QuantitativeMaxOvershoot && qr < br && br < bv && bv < bl57, all);
        Assert.True(bl57 >= LungMinOvershoot && bl64 >= LungMinOvershoot, all);
        // At Bl's lowest index the regular kernel has its bump; the order still holds there.
        double br57 = Target("Br57").EsfOvershoot(), bv57 = Target("Bv57").EsfOvershoot();
        Assert.True(br57 < bv57 && bv57 < bl57, $"Br57 {br57:P2}, Bv57 {bv57:P2}, Bl57 {bl57:P2}");
    }
}
