using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

public class PaneImageTextTests
{
    public PaneImageTextTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ViewerPaneViewModel> Loaded(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 4);
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        var pane = new ViewerPaneViewModel();
        pane.Load(series);
        await pane.LoadTask;
        return pane;
    }

    [Fact]
    public async Task Content_has_title_counter_position_technique_window_and_zoom()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var c = pane.ImageText;
        Assert.Equal(pane.Title, c.Title);
        Assert.Contains("120 kV", c.Technique);
        Assert.Equal("1 / 4", c.SliceCounter);
        Assert.Equal("4 / 4", c.WidestSliceCounter);
        Assert.Equal(pane.PositionText, c.Position);
        Assert.Equal(pane.WindowText, c.Window);
        Assert.Equal(new EdgeLetters("R", "L", "A", "P"), c.Letters);
        Assert.Equal(0.5, c.MmPerPixel);
        Assert.Equal("Zoom 100 %", c.Zoom);
    }

    [Fact]
    public async Task The_corner_technique_shows_ctdivol_to_two_decimals()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        Assert.Contains("CTDIvol 12.30 mGy", pane.ImageText.Technique);   // the synthetic header holds 12.3
    }

    [Fact]
    public async Task Content_changes_with_slice_window_and_zoom()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        var raised = new List<string?>();
        pane.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        var before = pane.ImageText;
        pane.Step(1);
        await pane.LoadTask;
        Assert.NotSame(before, pane.ImageText);
        Assert.Equal("2 / 4", pane.ImageText.SliceCounter);
        Assert.Contains("ImageText", raised);

        raised.Clear(); before = pane.ImageText;
        pane.SetWindow(new WindowLevel(123, 457), notify: false);
        Assert.NotSame(before, pane.ImageText);
        Assert.Contains("ImageText", raised);

        raised.Clear(); before = pane.ImageText;
        pane.SetZoom(2, notify: false);
        Assert.NotSame(before, pane.ImageText);
        Assert.Equal("Zoom 200 %", pane.ImageText.Zoom);
        Assert.Contains("ImageText", raised);
    }

    [Fact]
    public async Task A_window_matching_a_preset_names_it()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.ApplyPreset(1);
        Assert.Equal(pane.Presets[0].Name, pane.ImageText.PresetName);
    }

    [Fact]
    public async Task A_custom_window_names_none()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.SetWindow(new WindowLevel(123, 457), notify: false);
        Assert.Null(pane.ImageText.PresetName);
    }

    [AvaloniaFact]
    public async Task An_image_without_geometry_has_no_letters_spacing_or_position()
    {
        using var t = new TempFolder();
        new DicomFile(SyntheticDicom.RgbSlice()).Save(t.File("rgb.dcm"));
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        await vm.ActivePane.LoadTask;
        var content = vm.ActivePane.ImageText;
        Assert.Null(content.Letters);
        Assert.Null(content.MmPerPixel);
        Assert.Equal(string.Empty, content.Position);
        Assert.Equal("1 / 1", content.SliceCounter);
    }

    [Fact]
    public async Task The_key_image_marker_is_plain_text_without_a_star()
    {
        using var t = new TempFolder();
        using var pane = await Loaded(t);
        pane.SetKeyImage(0, SavedAnnotationMapper.KeyImage(1, 0, pane.Window));
        var marker = Assert.Single(pane.ImageText.Markers);
        Assert.Equal("Key image", marker);
        Assert.All(marker, ch => Assert.True(ch < 128));
    }

    [Fact]
    public void A_pane_without_a_series_has_default_content()
    {
        using var pane = new ViewerPaneViewModel();
        var c = pane.ImageText;
        Assert.Equal(string.Empty, c.Title);
        Assert.Equal(string.Empty, c.SliceCounter);
        Assert.Empty(c.Markers);
        Assert.Empty(c.Technique);
        Assert.Null(c.Letters);
        Assert.Null(c.MmPerPixel);
    }

    [AvaloniaFact]
    public void Image_text_is_on_by_default_and_the_command_toggles_it()
    {
        using var vm = new DicomViewerViewModel();
        Assert.True(vm.ShowImageText);
        vm.ToggleImageTextCommand.Execute(null);
        Assert.False(vm.ShowImageText);
        vm.ToggleImageTextCommand.Execute(null);
        Assert.True(vm.ShowImageText);
    }

    [Fact]
    public async Task A_siemens_image_shows_the_kernel_then_the_reconstruction_and_an_fbp_image_only_the_kernel()
    {
        using var t = new TempFolder();
        new DicomFile(SiemensReconstructionFixture.With(SyntheticDicom.CtSlice(size: 16))).Save(Path.Combine(t.Path, "siemens.dcm"));
        var series = (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
        using var pane = new ViewerPaneViewModel();
        pane.Load(series);
        await pane.LoadTask;
        var technique = pane.ImageText.Technique.ToList();
        var kernel = technique.IndexOf(SiemensReconstructionFixture.Kernel);
        Assert.True(kernel >= 0);
        Assert.Equal(SiemensReconstructionFixture.Expected, technique[kernel + 1]);

        using var fbp = new TempFolder();
        using var plain = await Loaded(fbp);
        Assert.DoesNotContain(plain.ImageText.Technique, line => line.StartsWith(SiemensReconstructionFixture.Method, StringComparison.Ordinal));
        Assert.Equal("Slice 5 mm", plain.ImageText.Technique[plain.ImageText.Technique.ToList().IndexOf("STANDARD") + 1]);
    }
}
