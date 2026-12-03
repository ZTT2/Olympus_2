using Olympus.Simulation.Physics.Radiography;

namespace Olympus.Simulation.Tests;

public class FlatPanelDetectorTests
{
    private static readonly FlatPanelDetector Panel = FlatPanelDetector.Reference(CsiReceptor.Reference());

    [Fact]
    public void Mtf_at_one_cycle_per_mm_is_the_specified_value()
    {
        Assert.Equal(DxReference.PanelMtfAt1PerMm.Value, Panel.Mtf(1.0), 9);
        Assert.True(Panel.Mtf(2.0) < Panel.Mtf(1.0));
        Assert.Equal(1.0, Panel.KernelTaps.Sum(), 12);
    }

    [Fact]
    public void Snr_of_a_flat_field_grows_with_the_square_root_of_the_mas()
    {
        const int Size = 256;
        double Snr(double mas)
        {
            // A flat field: per pixel 5000 photons/mAs of 40 keV absorbed energy each.
            var mean = Enumerable.Repeat((float)(5000 * 40.0 * mas), Size * Size).ToArray();
            var m2 = Enumerable.Repeat((float)(5000 * 40.0 * 40.0 * mas), Size * Size).ToArray();
            float[] img = Panel.Read(Size, Size, mean, m2, noise: true, seed: 11, cancellationToken: TestContext.Current.CancellationToken);
            var centre = new List<double>();
            for (int r = 32; r < Size - 32; r++) for (int c = 32; c < Size - 32; c++) centre.Add(img[r * Size + c]);
            double avg = centre.Average(), sd = Math.Sqrt(centre.Sum(v => (v - avg) * (v - avg)) / (centre.Count - 1));
            return avg / sd;
        }
        double ratio = Snr(4.0) / Snr(1.0);
        Assert.InRange(ratio, 2.0 * 0.95, 2.0 * 1.05);
    }

    [Fact]
    public void Without_noise_the_readout_is_the_kerma_and_keeps_the_mean()
    {
        const int Size = 64;
        double perPixel = Panel.SignalPerMicroGray * Panel.PitchMm * Panel.PitchMm;
        var mean = Enumerable.Repeat((float)(3.0 * perPixel), Size * Size).ToArray(); // 3 µGy
        float[] img = Panel.Read(Size, Size, mean, new float[Size * Size], noise: false, seed: 1, cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(img, v => Assert.Equal(3.0, v, 4));
    }
}
