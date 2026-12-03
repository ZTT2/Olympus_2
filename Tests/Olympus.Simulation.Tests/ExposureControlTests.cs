using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Radiography;

namespace Olympus.Simulation.Tests;

public class ExposureControlTests
{
    private static readonly ProjectionGeometry Panel = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, 100, 1000, 1.0, 300, 300);

    [Theory]
    [InlineData(3.0, 3.2)]
    [InlineData(0.85, 0.8)]
    [InlineData(1.1, 1.0)]
    [InlineData(17.0, 16.0)]
    [InlineData(55.0, 50.0)]
    public void Manual_chart_steps_are_the_nearest_r10_value(double mas, double expected) =>
        Assert.Equal(expected, ExposureControl.NearestR10(mas), 9);

    [Fact]
    public void Aec_stops_at_the_target_exposure_index()
    {
        var perMas = Enumerable.Repeat(0.75f, Panel.PixelCount).ToArray(); // 0.75 µGy per mAs everywhere
        double mas = ExposureControl.Mas(ExposureMode.Aec, perMas, Panel, ExposureControl.LungFields, 300);
        Assert.Equal(4.0, mas, 9); // EI 300 = 3 µGy
        var image = perMas.Select(k => (float)(k * mas)).ToArray();
        Assert.Equal(300, ExposureControl.ExposureIndex(image, Panel, ExposureControl.LungFields), 3);
        Assert.Equal(0.0, ExposureControl.DeviationIndex(300, 300), 12);
        Assert.Equal(3.0103, ExposureControl.DeviationIndex(600, 300), 3);
    }

    [Fact]
    public void Presentation_shows_attenuating_parts_bright()
    {
        const int Size = 200;
        var kerma = new float[Size * Size];
        for (int r = 0; r < Size; r++) for (int c = 0; c < Size; c++) kerma[r * Size + c] = c < Size / 2 ? 0.5f : 5.0f;
        ushort[] p = RadiographProcessing.ForPresentation(kerma, Size, Size, 0.5, ProcessingSettings.Default,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(p[100 * Size + 20] > p[100 * Size + 180], "the low-kerma side is the brighter");
        Assert.All(p, v => Assert.InRange(v, (ushort)0, (ushort)RadiographProcessing.MaxPresentationValue));
        Assert.Equal((ushort)300, RadiographProcessing.ForProcessing([3.0f])[0]);
    }
}
