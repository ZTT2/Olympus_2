using System.Globalization;
using Olympus.Simulation.Physics.Ct;
using static Olympus.Simulation.Tests.CtTestHelpers;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Phase 5 realism target (explicit): the Standard kernel's system MTF, measured on a reconstructed image, matches the user's Siemens
/// Br38f constancy values, 50 % at <see cref="Target50LpPerCm"/> lp/cm and 10 % at <see cref="Target10LpPerCm"/> lp/cm (± 15 %).
/// Method (the one the Standard window was fitted with): a 40 mm radius water cylinder in air (70 keV, centred) is projected with the
/// Realistic geometry (1000 views, quarter-offset interleaving, default 5 × 5 sub-rays, noise off), reconstructed on 512² over 250 mm
/// with the Ram-Lak kernel, and <see cref="EdgeMtf"/> gives the system MTF M₀(f) without a window (detector aperture and focal spot,
/// rebinning and backprojection interpolation). The window multiplies the spectrum, so the Standard window needed is W(f) = target / M₀(f);
/// for W = exp(−ln 2 · (f/f½)^a) the two points give a = ln(L₂/L₁)/ln(f₂/f₁) and f½ = f₁/L₁^(1/a) with L = −ln W / ln 2. The fitted
/// values are then confirmed by reconstructing with <see cref="FbpKernel.Standard"/> itself. The report (%TEMP%/olympus-standard-kernel-report.txt)
/// also gives the 50 % MTF of the Hann and Shepp-Logan kernels with and without the quarter-detector offset (their windows scale with the sampling Nyquist).
/// </summary>
public class FbpKernelCalibrationPhysicsTests
{
    private const double Target50LpPerCm = 3.3, Target10LpPerCm = 5.7, Tolerance = 0.15;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (Sinogram Fan, FanBeamGeometry G) Sino(bool quarterOffset)
    {
        FanBeamGeometry u = UnitGeometry(1000);
        var g = new FanBeamGeometry(u.SourceToIsocentreMm, u.SourceToDetectorMm, u.Channels, u.ChannelPitchRad, quarterOffset, u.ViewsPerRotation, u.FocalSpotFwhmMm);
        return (EdgeMtf.Sinogram(g, Ct), g);
    }

    private static EdgeMtf Mtf((Sinogram Fan, FanBeamGeometry G) s, FbpKernel kernel)
    {
        var grid = ReconstructionGrid.ForFieldOfView(512, Fbp.DefaultFieldOfViewMm);
        return EdgeMtf.Measure(Fbp.ReconstructMu(s.Fan, s.G, kernel, grid, cancellationToken: Ct), grid);
    }

    private static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    [Fact(Explicit = true)]
    public void Standard_kernel_system_mtf_matches_the_br38f_constancy_values()
    {
        var s = Sino(true);
        EdgeMtf m = Mtf(s, FbpKernel.Standard);
        double f50 = m.FrequencyAt(0.5), f10 = m.FrequencyAt(0.1);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "olympus-standard-kernel-check.txt"),
            $"Standard (f1/2 {FbpKernel.StandardHalfAmplitudeLpPerCm}, a {FbpKernel.StandardShape}): MTF 50 % at {F(f50)} lp/cm (target {Target50LpPerCm}), 10 % at {F(f10)} lp/cm (target {Target10LpPerCm})");
        Assert.InRange(f50, Target50LpPerCm * (1 - Tolerance), Target50LpPerCm * (1 + Tolerance));
        Assert.InRange(f10, Target10LpPerCm * (1 - Tolerance), Target10LpPerCm * (1 + Tolerance));
    }

    [Fact(Explicit = true)]
    public void Report_unwindowed_mtf_the_fitted_standard_window_and_hann_and_shepp_logan_50_percent_points()
    {
        var s = Sino(true);
        EdgeMtf ramLak = Mtf(s, FbpKernel.RamLak);
        double m1 = ramLak.At(Target50LpPerCm), m2 = ramLak.At(Target10LpPerCm);
        double l1 = -Math.Log(0.5 / m1) / Math.Log(2.0), l2 = -Math.Log(0.1 / m2) / Math.Log(2.0);
        double a = Math.Log(l2 / l1) / Math.Log(Target10LpPerCm / Target50LpPerCm), half = Target50LpPerCm / Math.Pow(l1, 1.0 / a);
        var lines = new List<string>
        {
            $"Ram-Lak system MTF (Realistic geometry, 70 keV edge, noise off): {string.Join(", ", new[] { 1.0, 2.0, 3.3, 4.0, 5.0, 5.7, 7.0, 9.0 }.Select(f => $"{F(ramLak.At(f))}@{f}"))} (lp/cm)",
            $"Ram-Lak 50 % at {F(ramLak.FrequencyAt(0.5))}, 10 % at {F(ramLak.FrequencyAt(0.1))} lp/cm",
            $"Fitted Standard window: f1/2 = {F(half)} lp/cm, shape a = {F(a)} (needs W({Target50LpPerCm}) = {F(0.5 / m1)}, W({Target10LpPerCm}) = {F(0.1 / m2)})",
        };
        // Refinement: the unwindowed MTF is not exactly independent of the window (the 2-D image sampling), so repeat the fit with the
        // measured MTF of the current window, W_new(f) = W(f) · target / M(f), until both points are met.
        for (int pass = 1; pass <= 4; pass++)
        {
            FbpKernel current = FbpKernel.Standard with { HalfAmplitudeLpPerCm = half, Shape = a };
            EdgeMtf fitted = Mtf(s, current);
            lines.Add($"Pass {pass}: f1/2 {F(half)}, a {F(a)} -> 50 % at {F(fitted.FrequencyAt(0.5))}, 10 % at {F(fitted.FrequencyAt(0.1))} lp/cm");
            double w1 = current.WindowGain(Target50LpPerCm / 10.0, 1.0) * 0.5 / fitted.At(Target50LpPerCm);
            double w2 = current.WindowGain(Target10LpPerCm / 10.0, 1.0) * 0.1 / fitted.At(Target10LpPerCm);
            l1 = -Math.Log(w1) / Math.Log(2.0);
            l2 = -Math.Log(w2) / Math.Log(2.0);
            a = Math.Log(l2 / l1) / Math.Log(Target10LpPerCm / Target50LpPerCm);
            half = Target50LpPerCm / Math.Pow(l1, 1.0 / a);
        }
        lines.Add($"Refined Standard window: f1/2 = {F(half)} lp/cm, shape a = {F(a)}");
        EdgeMtf bone = Mtf(s, FbpKernel.Bone);
        lines.Add($"Bone (unchanged): 50 % at {F(bone.FrequencyAt(0.5))}, 10 % at {F(bone.FrequencyAt(0.1))} lp/cm");
        foreach (bool offset in new[] { false, true })
        {
            var o = offset ? s : Sino(false);
            foreach (FbpKernel k in new[] { FbpKernel.Hann, FbpKernel.SheppLogan })
            {
                EdgeMtf mtf = Mtf(o, k);
                lines.Add($"{k.Name}, quarter offset {(offset ? "on (Nyquist doubled)" : "off")}: 50 % at {F(mtf.FrequencyAt(0.5))}, 10 % at {F(mtf.FrequencyAt(0.1))} lp/cm");
            }
        }
        File.WriteAllLines(Path.Combine(Path.GetTempPath(), "olympus-standard-kernel-report.txt"), lines);
        Assert.True(double.IsFinite(half) && double.IsFinite(a));
    }
}
