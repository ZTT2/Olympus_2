using System.Numerics;
using Olympus.Simulation.Physics.Mr;

namespace Olympus.Simulation.Tests;

public class MrNoiseAndSwiTests
{
    [Fact]
    public void Noise_on_an_empty_image_is_rayleigh_and_repeatable()
    {
        const int Size = 256;
        var a = new Complex[Size * Size];
        var b = new Complex[Size * Size];
        MrNoise.AddComplexGaussian(a, Size, 2.0, seed: 7);
        MrNoise.AddComplexGaussian(b, Size, 2.0, seed: 7);
        Assert.Equal(a, b);
        Assert.Equal(MrNoise.RayleighMean(2.0), a.Average(c => c.Magnitude), 0.02);
        Assert.Equal(2.0, Math.Sqrt(a.Average(c => c.Real * c.Real)), 0.02);
    }

    private static Complex[] DiscImage(int size, double radius, double discPhase, double backgroundPhase)
    {
        var image = new Complex[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                double dx = x - size / 2, dy = y - size / 2;
                double phase = dx * dx + dy * dy <= radius * radius ? discPhase : backgroundPhase;
                image[y * size + x] = Complex.FromPolarCoordinates(1, phase);
            }
        return image;
    }

    [Fact]
    public void A_uniform_phase_offset_is_filtered_out()
    {
        const int Size = 64;
        Complex[] image = DiscImage(Size, 0, 1.2, 1.2);
        double[] phase = SusceptibilityWeighting.HighPassPhase(image, Size, Size);
        Assert.All(phase, p => Assert.Equal(0, p, 9));
        Assert.All(SusceptibilityWeighting.Weighted(image, Size, Size), v => Assert.Equal(1, v, 9));
    }

    [Fact]
    public void A_small_vein_of_negative_phase_is_darkened_by_the_mask_to_the_fourth_power()
    {
        const int Size = 128;
        Complex[] image = DiscImage(Size, 1, 0.3 - Math.PI / 2, 0.3); // a vein π/2 below its background
        double[] swi = SusceptibilityWeighting.Weighted(image, Size, Size);
        int centre = (Size / 2) * Size + Size / 2;
        // The low-pass copy barely sees a 5-pixel vein, so its relative phase survives the filter: f ≈ 1/2, f⁴ ≈ 1/16.
        Assert.Equal(1.0 / 16, swi[centre], 0.01);
        Assert.Equal(1, swi[5 * Size + 5], 0.01);
        // With the other handedness the same vein is left alone.
        Assert.Equal(1, SusceptibilityWeighting.Weighted(image, Size, Size, paramagneticPhaseNegative: false)[centre], 1e-9);
    }
}
