using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Perihaematomal oedema values on an MR head (D205): brain mixed with plasma-derived water in fast exchange, sized by Butcher's ADC.
/// Where it goes is CT's (MrParenchymalTests).
/// </summary>
public class MrOedemaTests(ITestOutputHelper output)
{
    private static MrTissue At(string key, double field) => MrTissue.FromLibrary(TissueLibrary.BuiltIn.Get(key), field);

    [Fact]
    public void The_water_mixing_model_predicts_vasogenic_oedemas_pd_and_r1_from_its_r2()
    {
        // Blystad et al. 2017 (3 T, Table 2): contralateral white matter R1 1.30 s⁻¹, R2 12.5 s⁻¹, PD 66 %; peritumoral oedema R1 0.69,
        // R2 6.5, PD 84 %. The water fraction that turns the white matter's R2 into the oedema's must then give the oedema's PD and R1.
        MrTissue csf = At("csf", 3.0);
        var wm = new MrTissue("brain-white", 3.0, 0.66, 1000 / 1.30, 1000 / 12.5, 1000 / 14.0, 0.0007, -9.0, 0);
        double f = (12.5 - 6.5) / (12.5 - 1000 / csf.T2Ms);

        TissueOverride mixed = MrLesions.MixWater(wm, csf, f, "test");

        output.WriteLine($"Blystad check: f {f:F3}, PD {mixed.ProtonDensity:F3} (0.84), R1 {1000 / mixed.T1Ms!.Value:F3} s^-1 (0.69)");
        Assert.InRange(mixed.ProtonDensity!.Value, 0.79, 0.89);           // measured 0.84 ± 0.05
        Assert.InRange(1000 / mixed.T1Ms!.Value, 0.69 * 0.85, 0.69 * 1.15); // measured 0.69 ± 0.13 s⁻¹
        Assert.Equal(6.5, 1000 / mixed.T2Ms!.Value, 6);
    }

    [Fact]
    public void At_butchers_median_age_the_oedema_adc_is_29_percent_up_and_less_before()
    {
        MrTissue grey = At("brain-grey", 1.5), csf = At("csf", 1.5);
        double Ratio(double hours) =>
            MrLesions.MixWater(grey, csf, MrLesions.OedemaWaterFraction(grey.AdcMm2PerS, csf.AdcMm2PerS, hours), "test").AdcMm2PerS!.Value / grey.AdcMm2PerS;

        Assert.Equal(1.29, Ratio(MrLesions.PerihaematomalAdcAgeHours), 9);
        Assert.Equal(1.0, Ratio(0), 9);
        Assert.True(Ratio(6) < Ratio(12) && Ratio(12) < 1.29 && Ratio(72) > 1.29);
    }

    [Theory]
    [InlineData(1.5, 2167)]
    [InlineData(3.0, 2342)]
    public void Plasma_t1_is_hales_models_plasma_term(double field, double t1Ms)
    {
        // Hales, Kirkham & Clark, J Cereb Blood Flow Metab 2016;36:370-374, Eq. 6-7: R1 of plasma = 0.496 - 0.023 B0 s^-1 at 37 °C
        Assert.Equal(t1Ms, MrLesions.PlasmaT1Ms(field), 0);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void The_oedemas_fluid_relaxes_as_plasma(double field)
    {
        MrTissue grey = At("brain-grey", field), csf = At("csf", field);
        MrTissue plasma = csf with { T1Ms = MrLesions.PlasmaT1Ms(field) };
        double f = MrLesions.OedemaWaterFraction(grey.AdcMm2PerS, plasma.AdcMm2PerS, 12.0);

        TissueOverride oedema = MrLesions.PerihaematomalOedema(field, 12.0)[MrLesions.GreyOedema];

        output.WriteLine($"{field} T grey oedema T1 {oedema.T1Ms:F0} ms (CSF as the fluid: {MrLesions.MixWater(grey, csf, f, "csf").T1Ms:F0} ms)");
        Assert.Equal(MrLesions.MixWater(grey, plasma, f, "test").T1Ms!.Value, oedema.T1Ms!.Value, 6);
        Assert.True(oedema.T1Ms < MrLesions.MixWater(grey, csf, f, "csf").T1Ms);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(3.0)]
    public void Oedema_is_wetter_than_the_brain_it_is_in(double field)
    {
        IReadOnlyDictionary<string, TissueOverride> o = MrLesions.PerihaematomalOedema(field, 12.0);

        foreach (var (map, key) in new[] { (MrLesions.GreyOedema, "brain-grey"), (MrLesions.WhiteOedema, "brain-white") })
        {
            MrTissue normal = At(key, field), oedema = normal.With(o[map]);
            output.WriteLine($"{field} T {key} at 12 h: PD {normal.ProtonDensity:F3}->{oedema.ProtonDensity:F3}, T1 {normal.T1Ms:F0}->{oedema.T1Ms:F0}, T2 {normal.T2Ms:F1}->{oedema.T2Ms:F1}, ADC {normal.AdcMm2PerS * 1e6:F0}->{oedema.AdcMm2PerS * 1e6:F0}");
            Assert.Equal(key, o[map].TissueKey);
            Assert.True(oedema.T2Ms > normal.T2Ms && oedema.T1Ms > normal.T1Ms, $"{map}: relaxation not longer");
            Assert.True(oedema.ProtonDensity > normal.ProtonDensity && oedema.AdcMm2PerS > normal.AdcMm2PerS, $"{map}: not wetter");
            Assert.True(oedema.T2StarMs <= oedema.T2Ms);
        }
    }
}
