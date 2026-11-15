using Olympus.Simulation.Truth;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Step 5.7b: the NPW observer's d′ (<see cref="Detectability"/>) for a disc in white noise without blur has the closed form
/// d′ = C·√(πR² / (σ²·Δx·Δy)) (the disc's energy over the flat NPS σ²·Δx·Δy); the frequency-domain sum reproduces it within 3 % from a
/// measured NPS and within 1 % from the exact flat NPS (what remains is the band limit at the pixel Nyquist).
/// </summary>
public class DetectabilityTests
{
    private const int ImageSize = 256, Images = 32;
    private const double NoiseSd = 10.0, ContrastHu = 6.0;

    private static readonly Lazy<float[][]> Noise = new(() =>
        [.. Enumerable.Range(0, Images).Select(k => WhiteNoise.Image(seed: 464, stream: (ulong)k, ImageSize * ImageSize, NoiseSd))]);

    private static double ClosedForm(double diameterMm, double pixelMm)
    {
        double r = diameterMm / 2.0;
        return ContrastHu * Math.Sqrt(Math.PI * r * r / (NoiseSd * NoiseSd * pixelMm * pixelMm));
    }

    /// <summary>The ACR module-2 rods (6 mm and 25 mm): the ROI must be wider than the rod, so the 25 mm rod uses 256² ROIs of 0.5 mm.</summary>
    [Theory]
    [InlineData(6.0, 0.25, 64)]
    [InlineData(25.0, 0.5, 256)]
    public void Npw_d_prime_of_a_disc_in_white_noise_is_within_3_percent_of_the_closed_form(double diameterMm, double pixelMm, int roiSize)
    {
        NoisePowerSpectrum nps = Nps.Measure(Noise.Value, ImageSize, pixelMm, roiSize, Nps.Tiles(ImageSize, ImageSize, roiSize));
        double dPrime = Detectability.NpwDisc(nps, _ => 1.0, diameterMm, ContrastHu), expected = ClosedForm(diameterMm, pixelMm);
        Assert.True(Math.Abs(dPrime / expected - 1.0) <= 0.03, $"{diameterMm} mm: d′ {dPrime:F3} vs closed form {expected:F3}");
    }

    [Theory]
    [InlineData(6.0, 0.25, 64)]
    [InlineData(25.0, 0.5, 256)]
    public void Npw_d_prime_from_the_exact_flat_nps_is_within_1_percent_of_the_closed_form(double diameterMm, double pixelMm, int roiSize)
    {
        double dPrime = Detectability.NpwDisc(Flat(roiSize, pixelMm), _ => 1.0, diameterMm, ContrastHu), expected = ClosedForm(diameterMm, pixelMm);
        Assert.True(Math.Abs(dPrime / expected - 1.0) <= 0.01, $"{diameterMm} mm: d′ {dPrime:F4} vs closed form {expected:F4}");
    }

    [Fact]
    public void Blur_lowers_d_prime_and_d_prime_scales_with_contrast_and_noise()
    {
        NoisePowerSpectrum flat = Flat(64, 0.25);
        double sharp = Detectability.NpwDisc(flat, _ => 1.0, 6.0, ContrastHu);
        double blurred = Detectability.NpwDisc(flat, f => Math.Exp(-2.0 * Math.PI * Math.PI * 0.5 * 0.5 * (f / 10.0) * (f / 10.0)), 6.0, ContrastHu);
        Assert.True(blurred < sharp, $"blurred {blurred:F3} vs sharp {sharp:F3}");
        Assert.Equal(2.0 * sharp, Detectability.NpwDisc(flat, _ => 1.0, 6.0, 2.0 * ContrastHu), 9);
        Assert.Equal(sharp / 2.0, Detectability.NpwDisc(Flat(64, 0.25, NoiseSd * 2.0), _ => 1.0, 6.0, ContrastHu), 9);
    }

    /// <summary>The exact NPS of white noise of SD <paramref name="sd"/>: σ²·Δx·Δy everywhere (the zero frequency included).</summary>
    private static NoisePowerSpectrum Flat(int size, double pixelMm, double sd = NoiseSd) =>
        new(Enumerable.Repeat(sd * sd * pixelMm * pixelMm, size * size).ToArray(), size, pixelMm, roiCount: 1);
}
