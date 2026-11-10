using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.SKCharts;
using SkiaSharp;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// Spike for the report renderer: proves a LiveCharts line chart can be drawn to PNG bytes without a window
/// (in-memory <see cref="SKCartesianChart"/>, fixed size, fixed report colours, explicit axes), that the PNG
/// decodes to the requested size and is not one flat colour, and that drawing twice in one process works.
/// </summary>
public class ChartSpikeTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[] DrawLineChart(int width, int height)
    {
        var line = new SKColor(0x1F, 0x4E, 0x79);
        var ink = new SKColor(0x22, 0x22, 0x22);
        var chart = new SKCartesianChart
        {
            Width = width,
            Height = height,
            Background = SKColors.White,
            Series = [new LineSeries<double>
            {
                Values = [1.0, 3.0, 2.0, 5.0, 4.0],
                Stroke = new SolidColorPaint(line, 3),
                Fill = null,
                GeometryStroke = new SolidColorPaint(line, 3),
                GeometryFill = new SolidColorPaint(SKColors.White),
            }],
            XAxes = [new Axis { LabelsPaint = new SolidColorPaint(ink), SeparatorsPaint = new SolidColorPaint(new SKColor(0xDD, 0xDD, 0xDD), 1) }],
            YAxes = [new Axis { LabelsPaint = new SolidColorPaint(ink), SeparatorsPaint = new SolidColorPaint(new SKColor(0xDD, 0xDD, 0xDD), 1) }],
        };
        using var image = chart.GetImage();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void AssertGoodPng(byte[] png, int width, int height)
    {
        Assert.True(png.Length > PngSignature.Length);
        Assert.Equal(PngSignature, png.Take(PngSignature.Length).ToArray());
        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
        var first = bitmap.GetPixel(0, 0);
        var differs = false;
        for (var y = 0; y < bitmap.Height && !differs; y++)
            for (var x = 0; x < bitmap.Width && !differs; x++)
                differs = bitmap.GetPixel(x, y) != first;
        Assert.True(differs, "The chart picture is one flat colour.");
    }

    [Fact]
    public void A_line_chart_draws_to_a_png_without_a_window_and_twice_in_one_process()
    {
        AssertGoodPng(DrawLineChart(480, 160), 480, 160);
        AssertGoodPng(DrawLineChart(320, 120), 320, 120);
    }
}
