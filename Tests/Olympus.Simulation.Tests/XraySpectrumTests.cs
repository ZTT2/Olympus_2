using Olympus.Simulation.Materials;
using Olympus.Simulation.Physics.Xray;

namespace Olympus.Simulation.Tests;

/// <summary>Step 3.1 (fast checks): SpekPy tables load, interpolate between integer kVp, and the spectrum operations are exact.</summary>
public class XraySpectrumTests
{
    [Fact]
    public void Tables_load_for_every_anode_angle_with_no_fluence_above_the_kvp()
    {
        foreach (int angle in TungstenSpectra.AnodeAnglesDeg)
        {
            XraySpectrum s = TungstenSpectra.Unfiltered(80, angle);
            Assert.Equal(TungstenSpectra.BinCount, s.EnergiesKeV.Count);
            Assert.Equal(0.0, s.Fluence[80]); // the 81 keV bin
            Assert.True(s.Fluence[78] > 0.0); // the 79 keV bin; SpekPy's bin centred on the kVp itself is zero
            // Odd and even bins both carry fluence (the first table folded pairs of bins onto even energies).
            Assert.True(s.Fluence[29] > 0.0 && s.Fluence[30] > 0.0);
        }
    }

    [Fact]
    public void A_non_integer_kvp_interpolates_between_the_integer_rows()
    {
        XraySpectrum a = TungstenSpectra.Unfiltered(100, 12), b = TungstenSpectra.Unfiltered(101, 12), m = TungstenSpectra.Unfiltered(100.25, 12);
        for (int i = 0; i < m.Fluence.Count; i++)
            Assert.Equal(a.Fluence[i] + 0.25 * (b.Fluence[i] - a.Fluence[i]), m.Fluence[i], 1e-9 * (1.0 + a.Fluence[i]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TungstenSpectra.Unfiltered(120, 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => TungstenSpectra.Unfiltered(160, 12));
    }

    [Fact]
    public void Filter_normalise_mean_and_hvl_match_hand_calculations_on_a_two_line_spectrum()
    {
        var s = new XraySpectrum([40.0, 80.0], [3.0, 1.0]);
        Assert.Equal(50.0, s.MeanEnergyKeV, 12);
        Assert.Equal(1.0, s.Normalise().TotalFluence, 12);
        double[] mu = s.LinearAttenuationPerMm(FilterMaterials.Aluminium);
        XraySpectrum f = s.Filter(13, 2.0);
        Assert.Equal(3.0 * Math.Exp(-2.0 * mu[0]), f.Fluence[0], 12);
        Assert.Equal(1.0 * Math.Exp(-2.0 * mu[1]), f.Fluence[1], 12);
        // A single line: HVL1 = HVL2 = ln 2 / mu, homogeneity coefficient 1.
        var line = new XraySpectrum([60.0], [1.0]);
        double mu60 = line.LinearAttenuationPerMm(FilterMaterials.Aluminium)[0];
        Assert.Equal(Math.Log(2.0) / mu60, line.Hvl1Mm(), 7);
        Assert.Equal(1.0, line.HomogeneityCoefficient(), 6);
        // Energy-integrating weights are E·phi normalised: 120 : 80.
        Assert.Equal([0.6, 0.4], s.EnergyIntegratingWeights().Select(w => Math.Round(w, 12)));
    }

    [Fact]
    public void A_filtered_120_kV_beam_hardens_and_meets_the_lead_spekpy_check()
    {
        // Lead's SpekPy check: 120 kV, 12°, 2.5 mm Al + 0.1 mm Cu gives HVL1 6.42 mm Al (SpekPy uses its own attenuation data;
        // XCOM agrees to about 1 %).
        XraySpectrum s = TungstenSpectra.Unfiltered(120, 12).Filter(FilterMaterials.Aluminium, 2.5).Filter(FilterMaterials.Copper, 0.1);
        double hvl1 = s.Hvl1Mm();
        Assert.InRange(hvl1, 6.42 * 0.98, 6.42 * 1.02);
        Assert.True(s.Hvl2Mm() > hvl1);
        Assert.True(s.Filter(BuiltInMaterials.Water, 100).MeanEnergyKeV > s.MeanEnergyKeV);
    }
}
