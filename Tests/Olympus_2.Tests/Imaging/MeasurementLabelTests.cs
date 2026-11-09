using Olympus_2.Models.Imaging;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Imaging;

public class MeasurementLabelTests
{
    public MeasurementLabelTests() => TestEnvironment.UseInvariantNumbers();

    private static ImageFrame Disc(double? spacing = 0.5, string units = "HU")
    {
        var v = new float[20 * 20];
        for (var y = 0; y < 20; y++)
        for (var x = 0; x < 20; x++)
            v[y * 20 + x] = x is >= 4 and < 8 && y is >= 4 and < 8 ? 100 : 0;
        return new ImageFrame(20, 20, v) { RowSpacingMm = spacing, ColumnSpacingMm = spacing, Units = units };
    }

    private static Annotation Make(AnnotationKind kind, params (double X, double Y)[] pts)
    {
        var a = new Annotation(kind);
        a.Points.AddRange(pts.Select(p => new PixelPoint(p.X, p.Y)));
        return a;
    }

    [Fact]
    public void Roi_has_mean_sd_and_area_lines()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.Measure(Disc());
        Assert.Equal(new[] { "Mean", "SD", "Area" }, a.LabelLines.Select(l => l.Caption).ToArray());
    }

    [Fact]
    public void Mirrored_roi_has_a_delta_line()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.Suffix = "  Δ 1.2";
        a.Measure(Disc());
        Assert.Equal(new LabelLine("Δ", "1.2"), a.LabelLines[^1]);
    }

    [Fact]
    public void Distance_angle_probe_and_note_have_one_line_without_a_caption()
    {
        var distance = Make(AnnotationKind.Distance, (0, 0), (20, 0));
        distance.Measure(Disc());
        var angle = Make(AnnotationKind.Angle, (10, 0), (0, 0), (0, 10));
        angle.Measure(Disc());
        var probe = Make(AnnotationKind.Probe, (5, 5));
        probe.Measure(Disc());
        var note = new Annotation(AnnotationKind.Text) { Label = "Note" };

        Assert.Equal(new LabelLine("", "10.0 mm"), Assert.Single(distance.LabelLines));
        Assert.Equal(new LabelLine("", "90.0°"), Assert.Single(angle.LabelLines));
        Assert.Equal(new LabelLine("", probe.ValueText), Assert.Single(probe.LabelLines));
        Assert.Equal(new LabelLine("", "Note"), Assert.Single(note.LabelLines));
    }

    [Fact]
    public void Clearing_a_measurement_clears_its_lines()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.Measure(Disc());
        Assert.NotEmpty(a.LabelLines);
        a.ClearMeasurement();
        Assert.Empty(a.LabelLines);
    }

    [Fact]
    public void A_probe_is_one_cross_and_a_measured_ellipse_is_one_ellipse()
    {
        var probe = Make(AnnotationKind.Probe, (5, 5));
        var probeShapes = OverlayLayout.Shapes(probe);
        Assert.IsType<OverlayCross>(Assert.Single(probeShapes));

        var ellipse = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        ellipse.Measure(Disc());
        var ellipseShapes = OverlayLayout.Shapes(ellipse);
        Assert.IsType<OverlayEllipse>(Assert.Single(ellipseShapes));
    }

    [Fact]
    public void Shapes_of_a_mirrored_roi_are_dashed()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.MirrorOf = Guid.NewGuid();
        var shape = Assert.IsType<OverlayEllipse>(Assert.Single(OverlayLayout.Shapes(a)));
        Assert.True(shape.Dashed);
    }

    [Fact]
    public void Label_request_has_the_name_and_the_screen_bounds()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        a.Label = "Water";
        a.Measure(Disc());
        var request = OverlayLayout.LabelRequestFor(a, p => (p.X * 2, p.Y * 2));
        Assert.NotNull(request);
        Assert.Equal("Water", request.Name);
        Assert.Equal(new TextRect(8, 8, 8, 8), request.ShapeBounds);
    }

    [Fact]
    public void A_note_has_no_name_line()
    {
        var note = Make(AnnotationKind.Text, (2, 2));
        note.Label = "Note";
        var request = OverlayLayout.LabelRequestFor(note, p => (p.X, p.Y));
        Assert.NotNull(request);
        Assert.Null(request.Name);
    }

    [Fact]
    public void An_unmeasured_annotation_has_no_label_request()
    {
        var a = Make(AnnotationKind.Ellipse, (4, 4), (8, 8));
        Assert.Null(OverlayLayout.LabelRequestFor(a, p => (p.X, p.Y)));
    }
}
