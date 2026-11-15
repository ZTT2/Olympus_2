using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.BuiltIns;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Raster;

namespace Olympus.Simulation.Tests;

/// <summary>Water-equivalent diameter and SSDE (plan 5.4b): the published fits against their tables, Dw from an image and from a phantom.</summary>
public class SizeDoseTests
{
    /// <summary>AAPM Report 204 Table 1D (32 cm phantom): effective diameter (cm) and conversion factor; a sample of rows, test use only.</summary>
    public static TheoryData<double, double> Table1D => new()
    {
        { 8, 2.76 }, { 10, 2.57 }, { 12, 2.38 }, { 16, 2.06 }, { 20, 1.78 }, { 24, 1.53 }, { 28, 1.32 }, { 32, 1.14 }, { 36, 0.99 },
        { 40, 0.85 }, { 45, 0.71 },
    };

    /// <summary>AAPM Report 204 Table 2D (16 cm phantom): a sample of rows, test use only.</summary>
    public static TheoryData<double, double> Table2D => new()
    {
        { 6, 1.49 }, { 10, 1.27 }, { 16, 1.01 }, { 20, 0.86 }, { 25, 0.71 }, { 30, 0.59 }, { 35, 0.48 }, { 39, 0.41 }, { 45, 0.33 },
        { 50, 0.27 }, { 55, 0.22 },
    };

    [Theory]
    [MemberData(nameof(Table1D))]
    public void Body32_fit_reproduces_aapm_204_table_1d(double dwCm, double factor) =>
        Assert.InRange(SsdeConversion.Body32.Factor(dwCm) - factor, -0.02, 0.02);

    [Theory]
    [MemberData(nameof(Table2D))]
    public void Body16_fit_reproduces_aapm_204_table_2d(double dwCm, double factor) =>
        Assert.InRange(SsdeConversion.Body16.Factor(dwCm) - factor, -0.02, 0.02);

    [Fact]
    public void Head16_fit_is_aapm_293_eq_1_and_the_conversion_follows_the_ctdi_phantom()
    {
        // AAPM 293 gives the fit only (no table): 1.9852·exp(−0.0486·Dw); digest B: Dw 16 cm → 0.91
        Assert.Equal(0.91, SsdeConversion.Head16.Factor(16), 2);
        Assert.Equal(1.9852 * Math.Exp(-0.0486 * 11.1), SsdeConversion.Head16.Factor(11.1), 12);
        Assert.Same(SsdeConversion.Body32, SsdeConversion.For(CtdiPhantomSize.Body32, SsdeRegion.Body));
        Assert.Same(SsdeConversion.Body16, SsdeConversion.For(CtdiPhantomSize.Head16, SsdeRegion.Body));
        Assert.Same(SsdeConversion.Head16, SsdeConversion.For(CtdiPhantomSize.Head16, SsdeRegion.Head));
        Assert.Throws<ArgumentException>(() => SsdeConversion.For(CtdiPhantomSize.Body32, SsdeRegion.Head));
        Assert.Equal(10.0 * SsdeConversion.Body32.Factor(25), SizeDose.Ssde(new CtdiVolume(10, CtdiPhantomSize.Body32), 250), 12);
    }

    private static float[] Disc(int n, double pixelMm, double radiusMm, float insideHu, float outsideHu = -1000f)
    {
        var hu = new float[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                double x = (i + 0.5 - n / 2.0) * pixelMm, y = (j + 0.5 - n / 2.0) * pixelMm;
                hu[j * n + i] = x * x + y * y < radiusMm * radiusMm ? insideHu : outsideHu;
            }
        return hu;
    }

    [Fact]
    public void Dw_of_a_water_disc_is_its_diameter_and_scales_with_the_attenuation()
    {
        Assert.Equal(300.0, SizeDose.WaterEquivalentDiameterMm(Disc(512, 0.8, 150, 0f), 0.8), 0.5);
        // Dw ∝ √(1 + CT/1000): a +120 HU disc reads √1.12 larger (digest B: 5 HU ≈ 0.25 % in Dw)
        Assert.Equal(300.0 * Math.Sqrt(1.12), SizeDose.WaterEquivalentDiameterMm(Disc(512, 0.8, 150, 120f), 0.8), 0.6);
        // air at −950 HU is below the −900 HU threshold and is ignored; at −850 HU it would count
        Assert.Equal(300.0, SizeDose.WaterEquivalentDiameterMm(Disc(512, 0.8, 150, 0f, -950f), 0.8), 0.5);
        Assert.True(SizeDose.WaterEquivalentDiameterMm(Disc(512, 0.8, 150, 0f, -850f), 0.8) > 310.0);
        var volume = new CtImageVolume
        {
            Columns = 512, Rows = 512, PixelSpacingMm = 0.8, SliceThicknessMm = 5, FirstPixelCentreMm = (-204.4, -204.4), SliceCentresZMm = [0.0, 5.0],
            Hu = [.. Disc(512, 0.8, 100, 0f), .. Disc(512, 0.8, 150, 0f)], Method = "FBP", Kernel = "Standard",
        };
        Assert.Equal(200.0, SizeDose.WaterEquivalentDiameterMm(volume, 0), 0.5);
        Assert.Equal(300.0, SizeDose.WaterEquivalentDiameterMm(volume, 1), 0.5);
    }

    [Fact]
    public void Expected_dw_of_the_phantoms_follows_their_materials()
    {
        var water = CompiledPhantom.Compile(BuiltInDefinitions.Phantoms.Get("water-200@1"), PhantomPlacement.Default);
        Assert.Equal(200.0, SizeDose.ExpectedWaterEquivalentDiameterMm(water, PhantomMaterialLibrary.BuiltIn, 0, 120), 0.5);
        Assert.Equal(0.0, SizeDose.ExpectedWaterEquivalentDiameterMm(water, PhantomMaterialLibrary.BuiltIn, 150, 120)); // past its end
        var body = CompiledPhantom.Compile(CtdiPhantoms.BuildBody(), PhantomPlacement.Default);
        double pmma = CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Pmma, CtNumberReference.Spectrum(120))
                      / CtNumberReference.EffectiveMuPerCm(BuiltInMaterials.Water, CtNumberReference.Spectrum(120));
        double holes = 5 * Math.Pow(CtdiPhantoms.HoleDiameterMm / 2, 2), expected = 2 * Math.Sqrt(pmma * (160.0 * 160.0 - holes));
        Assert.Equal(expected, SizeDose.ExpectedWaterEquivalentDiameterMm(body, PhantomMaterialLibrary.BuiltIn, 0, 120), 0.5);
        Assert.InRange(expected, 330.0, 345.0); // PMMA is ≈ 1.1 × water: the 32 cm phantom is ≈ 34 cm of water
    }
}
