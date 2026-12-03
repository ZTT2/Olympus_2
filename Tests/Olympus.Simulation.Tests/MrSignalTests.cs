using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

public class MrSignalTests
{
    // Brain tissues at 1.5 T from the built-in library.
    private static MrTissue Brain(string key) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), 1.5);

    private static readonly MrTissue Grey = Brain("brain-grey");
    private static readonly MrTissue White = Brain("brain-white");
    private static readonly MrTissue Csf = Brain("csf");

    [Fact]
    public void Library_values_are_read_at_the_requested_field()
    {
        Assert.Equal(1235, Grey.T1Ms, 9);
        Assert.Equal(97.2, Grey.T2Ms, 9);
        Assert.Equal(0, Grey.FatFraction);
        Assert.Equal(0.00089, Grey.AdcMm2PerS, 12);
        Assert.Equal(1299, MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("brain-grey"), 3.0).T1Ms, 9);
    }

    [Fact]
    public void A_missing_value_is_an_error_that_names_it_unless_the_tissue_has_no_signal()
    {
        // Skin has a T1 at 1.5 T and nothing else yet.
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("skin"), 1.5));
        Assert.Contains("T2*", e.Message);
        Assert.Contains("skin", e.Message);
        MrTissue air = MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get("air"), 1.5);
        Assert.Equal(0, air.ProtonDensity);
        Assert.Equal(0, MrSignal.SpinEcho(air, 500, 15));
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void Every_brainweb_tissue_resolves_at_both_fields(double field)
    {
        foreach (string key in new[] { "air", "csf", "brain-grey", "brain-white", "adipose", "muscle-skeletal", "bone-cortical", "blood-venous", "tendon", "marrow-yellow" })
            Assert.Equal(key, MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), field).Key);
    }

    [Fact]
    public void An_override_replaces_only_the_values_it_sets()
    {
        MrTissue infarct = Grey.With(new TissueOverride("brain-grey", "restricted diffusion") { AdcMm2PerS = 0.0005 });
        Assert.Equal(0.0005, infarct.AdcMm2PerS, 12);
        Assert.Equal(Grey.T1Ms, infarct.T1Ms);
        Assert.Equal(Grey.T2Ms, infarct.T2Ms);
        Assert.Throws<ArgumentException>(() => Grey.With(new TissueOverride("brain-white", "wrong tissue")));
    }

    [Fact]
    public void T1_weighted_spin_echo_orders_white_over_grey_over_csf()
    {
        double w = MrSignal.SpinEcho(White, 500, 15), g = MrSignal.SpinEcho(Grey, 500, 15), c = MrSignal.SpinEcho(Csf, 500, 15);
        Assert.True(w > g && g > c, $"WM {w}, GM {g}, CSF {c}");
    }

    [Fact]
    public void T2_weighted_turbo_spin_echo_orders_csf_over_grey_over_white()
    {
        double w = MrSignal.TurboSpinEcho(White, 4000, 100, 15, 10), g = MrSignal.TurboSpinEcho(Grey, 4000, 100, 15, 10), c = MrSignal.TurboSpinEcho(Csf, 4000, 100, 15, 10);
        Assert.True(c > g && g > w, $"CSF {c}, GM {g}, WM {w}");
    }

    [Fact]
    public void Spin_echo_with_infinite_tr_and_zero_te_is_the_proton_density()
    {
        Assert.Equal(Grey.ProtonDensity, MrSignal.SpinEcho(Grey, 1e9, 0), 9);
    }

    [Fact]
    public void Inversion_at_the_null_time_removes_csf()
    {
        const double Tr = 9000, Te = 120;
        const int Etl = 16;
        const double Esp = 10;
        double ti = MrSignal.InversionNullTimeMs(Csf.T1Ms, Tr - Etl * Esp);
        Assert.Equal(0, MrSignal.InversionRecovery(Csf, Tr, ti, Te, Etl, Esp), 9);
        // For a very long recovery the null time tends to T1·ln 2.
        Assert.Equal(Csf.T1Ms * Math.Log(2), MrSignal.InversionNullTimeMs(Csf.T1Ms, 1e9), 6);
        double g = MrSignal.InversionRecovery(Grey, Tr, ti, Te, Etl, Esp), w = MrSignal.InversionRecovery(White, Tr, ti, Te, Etl, Esp);
        Assert.True(g > w && w > 0, $"GM {g}, WM {w}");
    }

    [Fact]
    public void Spoiled_gradient_echo_peaks_at_the_ernst_angle()
    {
        const double Tr = 30, Te = 5;
        double ernst = MrSignal.ErnstAngleDeg(White.T1Ms, Tr);
        Assert.Equal(Math.Acos(Math.Exp(-Tr / White.T1Ms)) * 180 / Math.PI, ernst, 9);
        double peak = MrSignal.SpoiledGradientEcho(White, Tr, Te, ernst);
        Assert.True(peak > MrSignal.SpoiledGradientEcho(White, Tr, Te, ernst - 2));
        Assert.True(peak > MrSignal.SpoiledGradientEcho(White, Tr, Te, ernst + 2));
        Assert.Equal(0, MrSignal.SpoiledGradientEcho(White, Tr, Te, 0), 12);
    }

    [Fact]
    public void Gradient_echo_decays_with_t2_star()
    {
        double s10 = MrSignal.SpoiledGradientEcho(Grey, 600, 10, 20), s30 = MrSignal.SpoiledGradientEcho(Grey, 600, 30, 20);
        Assert.Equal(Math.Exp(-20 / Grey.T2StarMs), s30 / s10, 12);
    }

    [Fact]
    public void Diffusion_attenuation_and_the_adc_fit_round_trip()
    {
        double s0 = MrSignal.SpinEcho(Grey, 5000, 90);
        double s1000 = MrSignal.DiffusionWeighted(s0, 1000, Grey.AdcMm2PerS);
        Assert.Equal(Math.Exp(-1000 * 0.00089), s1000 / s0, 12);
        Assert.Equal(Grey.AdcMm2PerS, MrSignal.FitAdc(s0, s1000, 1000), 12);
        Assert.Equal(0, MrSignal.FitAdc(0, 0, 1000));
        Assert.Equal(0, MrSignal.FitAdc(s0, 0, 1000));
    }
}
