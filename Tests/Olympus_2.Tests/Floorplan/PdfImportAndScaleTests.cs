using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ShadUI;

namespace Olympus_2.Tests.Floorplan;

/// <summary>Importing a PDF drawing and the Set Scale tool.</summary>
public class PdfImportAndScaleTests
{
    /// <summary>A PDF with one page per size (points).</summary>
    internal static byte[] MakePdf(params (float W, float H)[] pages)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(c =>
        {
            foreach (var (w, h) in pages)
                c.Page(p =>
                {
                    p.Size(new PageSize(w, h));
                    p.Margin(36);
                    p.Content().Text("Ground floor plan");
                });
        }).GeneratePdf();
    }

    private static ShieldingDesignEditorViewModel NewEditor()
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        return new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { SiteID = 1, Name = "S" },
            new Units { id = 1, SiteID = 1, Modality = Modalities.XRayRoom }, null, new DialogManager());
    }

    // ------------------------------------------------------------ lengths

    [Theory]
    [InlineData("3.5", 3.5)]
    [InlineData("3,5 m", 3.5)]
    [InlineData("350 cm", 3.5)]
    [InlineData("3500mm", 3.5)]
    [InlineData("2 metres", 2)]
    [InlineData("10 ft", 3.048)]
    [InlineData("10'", 3.048)]
    [InlineData("12' 6\"", 3.81)]
    [InlineData("12 ft 6 in", 3.81)]
    [InlineData("6 in", 0.1524)]
    [InlineData("6\"", 0.1524)]
    public void Lengths_are_read_in_metres(string text, double metres)
    {
        Assert.Equal(metres, LengthParser.ParseMetres(text)!.Value, 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-3 m")]
    [InlineData("3 m 6 in")]
    [InlineData("3 parsecs")]
    public void Nonsense_lengths_are_refused(string? text)
    {
        Assert.Null(LengthParser.ParseMetres(text));
    }

    // ------------------------------------------------------------ rescale

    [Fact]
    public void Rescaling_moves_everything_traced_with_the_drawing_but_keeps_symbol_sizes()
    {
        var m = new FloorplanModel { UnderlayWidth = 10 };
        var wall = new FloorplanWall { X1 = 1, Y1 = 2, X2 = 3, Y2 = 2 };
        m.Walls.Add(wall);
        var zone = new FloorplanZone { X = 1, Y = 3, Width = 2, Height = 1 };
        m.Zones.Add(zone);
        var source = new FloorplanSource { X = 2, Y = 1 };
        m.Sources.Add(source);
        var gantry = new FloorplanItem { Kind = FloorplanSymbols.CtGantry, X = 4, Y = 4, Width = 2.1, Height = 0.95, FontSize = 0.25 };
        m.Items.Add(gantry);

        m.Rescale(2.5);

        Assert.Equal(25, m.UnderlayWidth, 9);
        Assert.Equal((2.5, 5.0, 7.5, 5.0), (wall.X1, wall.Y1, wall.X2, wall.Y2));
        Assert.Equal((2.5, 7.5, 5.0, 2.5), (zone.X, zone.Y, zone.Width, zone.Height));
        Assert.Equal((5.0, 2.5), (source.X, source.Y));
        Assert.Equal((10.0, 10.0), (gantry.X, gantry.Y));
        Assert.Equal((2.1, 0.95), (gantry.Width, gantry.Height));
        Assert.Throws<ArgumentOutOfRangeException>(() => m.Rescale(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => m.Rescale(double.NaN));
    }

    [AvaloniaFact]
    public void Set_scale_applies_the_real_distance_to_the_drawing_and_the_walls()
    {
        var vm = NewEditor();
        vm.Floorplan.UnderlayWidth = 20;
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 };
        vm.Floorplan.Walls.Add(wall);
        vm.SetToolCommand.Execute("SetScale");
        Assert.True(vm.IsSetScaleTool);
        Assert.False(vm.DrawingImport.IsScaleMeasured);

        vm.DrawingImport.MeasuredScaleLength = 4;                       // the canvas reports the two clicks
        Assert.True(vm.DrawingImport.IsScaleMeasured);
        Assert.Equal("4.00 m on the drawing", vm.DrawingImport.MeasuredScaleDisplay);

        vm.DrawingImport.ScaleRealDistanceText = "a lot";
        vm.DrawingImport.ApplyScaleCommand.Execute(null);
        Assert.True(vm.DrawingImport.HasScaleMessage);
        Assert.Equal(4, wall.X2);                         // nothing changed

        vm.DrawingImport.ScaleRealDistanceText = "20 ft";               // 6.096 m
        Assert.Contains("× 1.524", vm.DrawingImport.ScalePreviewDisplay);
        vm.DrawingImport.ApplyScaleCommand.Execute(null);
        Assert.Equal(6.096, wall.X2, 9);
        Assert.Equal(30.48, vm.Floorplan.UnderlayWidth, 9);
        Assert.Equal(6.096, wall.Length, 9);
        Assert.False(vm.IsSetScaleTool);
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
        Assert.False(vm.DrawingImport.HasScaleMessage);
    }

    [AvaloniaFact]
    public void Leaving_set_scale_forgets_the_measurement()
    {
        var vm = NewEditor();
        vm.SetToolCommand.Execute("SetScale");
        vm.DrawingImport.MeasuredScaleLength = 3;
        vm.DrawingImport.CancelScaleCommand.Execute(null);
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
        Assert.False(vm.IsSetScaleTool);

        vm.SetToolCommand.Execute("SetScale");
        vm.DrawingImport.MeasuredScaleLength = 3;
        vm.SetToolCommand.Execute("Wall");
        Assert.Null(vm.DrawingImport.MeasuredScaleLength);
    }

    // ------------------------------------------------------------ PDF

    [Theory]
    [InlineData(612, 792, 200 / 72.0)]            // US Letter at 200 dpi: 1700 × 2200 px
    [InlineData(2592, 1728, 6000 / 2592.0)]       // 36 × 24 in sheet: capped at 6000 px
    [InlineData(1728, 2592, 6000 / 2592.0)]       // portrait the same
    public void Pages_render_at_200_dpi_up_to_6000_px(double w, double h, double expected)
    {
        Assert.Equal(expected, PdfDrawingImporter.ScaleFor(w, h), 9);
    }

    [AvaloniaFact]
    public void A_pdf_page_renders_at_the_drawing_resolution()
    {
        var pdf = MakePdf((612, 792), (2592, 1728));
        Assert.Equal(2, PdfDrawingImporter.PageCount(pdf));

        var letter = PdfDrawingImporter.RenderPage(pdf, 0);
        Assert.InRange(letter.Width, 1698, 1702);
        Assert.InRange(letter.Height, 2198, 2202);
        Assert.Equal(letter.Width * letter.Height * 4, letter.Bgra.Length);
        Assert.Equal(255, letter.Bgra[3]);              // flattened onto white

        var sheet = PdfDrawingImporter.RenderPage(pdf, 1);
        Assert.InRange(sheet.Width, 5998, 6002);
        Assert.InRange(sheet.Height, 3998, 4002);
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDrawingImporter.RenderPage(pdf, 2));
    }

    [AvaloniaFact]
    public async Task Importing_a_pdf_shows_page_one_steps_through_pages_and_starts_set_scale()
    {
        var vm = NewEditor();
        Assert.True(await vm.DrawingImport.LoadPdfDrawingAsync(MakePdf((612, 792), (792, 612))));

        Assert.True(vm.HasUnderlay);
        Assert.True(vm.DrawingImport.HasPdfPages);
        Assert.Equal("Page 1 of 2", vm.DrawingImport.PdfPageDisplay);
        Assert.Equal(Olympus_2.Controls.FloorplanTool.SetScale, vm.Tool);
        var portrait = vm.UnderlayImage!.PixelSize;
        Assert.True(portrait.Height > portrait.Width);

        await vm.DrawingImport.NextPdfPageCommand.ExecuteAsync(null);
        Assert.Equal("Page 2 of 2", vm.DrawingImport.PdfPageDisplay);
        Assert.True(vm.UnderlayImage!.PixelSize.Width > vm.UnderlayImage.PixelSize.Height);
        await vm.DrawingImport.NextPdfPageCommand.ExecuteAsync(null);     // no page 3
        Assert.Equal("Page 2 of 2", vm.DrawingImport.PdfPageDisplay);
        await vm.DrawingImport.PreviousPdfPageCommand.ExecuteAsync(null);
        Assert.Equal("Page 1 of 2", vm.DrawingImport.PdfPageDisplay);

        vm.RemoveFloorplanImageCommand.Execute(null);
        Assert.False(vm.DrawingImport.HasPdfPages);
        Assert.False(vm.HasUnderlay);
    }

    [AvaloniaFact]
    public async Task A_one_page_pdf_has_no_page_stepper_and_a_broken_pdf_is_refused()
    {
        var vm = NewEditor();
        Assert.True(await vm.DrawingImport.LoadPdfDrawingAsync(MakePdf((612, 792))));
        Assert.False(vm.DrawingImport.HasPdfPages);
        Assert.True(vm.HasUnderlay);

        var other = NewEditor();
        Assert.False(await other.DrawingImport.LoadPdfDrawingAsync(new byte[] { 1, 2, 3, 4 }));
        Assert.False(other.HasUnderlay);
        Assert.True(other.HasValidationMessage);
    }
}
