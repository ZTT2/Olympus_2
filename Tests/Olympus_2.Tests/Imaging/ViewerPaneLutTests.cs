using System.Collections.Generic;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

public class ViewerPaneLutTests
{
    public ViewerPaneLutTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ImportedSeries> SeriesIn(TempFolder t, int slices = 3)
    {
        SyntheticDicom.WriteCtSeries(t.Path, slices, sliceSpacing: 5);
        return (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
    }

    [Fact]
    public void Lut_defaults_to_grey()
    {
        using var pane = new ViewerPaneViewModel();
        Assert.Same(ColourLuts.Grey, pane.Lut);
    }

    [Fact]
    public void Setting_lut_raises_property_changed_for_lut()
    {
        using var pane = new ViewerPaneViewModel();
        var changed = new List<string?>();
        pane.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        pane.Lut = ColourLuts.ByName("Hot Iron");
        Assert.Contains(nameof(ViewerPaneViewModel.Lut), changed);
        Assert.Same(ColourLuts.ByName("Hot Iron"), pane.Lut);
    }

    [Fact]
    public void Setting_lut_does_not_raise_view_changed_because_invert_does_not_either()
    {
        using var pane = new ViewerPaneViewModel();
        var raised = false;
        pane.ViewChanged += (_, _) => raised = true;
        pane.Lut = ColourLuts.ByName("Cool");
        Assert.False(raised);
    }

    [Fact]
    public async Task Loading_a_new_series_resets_lut_to_grey()
    {
        using var t1 = new TempFolder();
        using var t2 = new TempFolder();
        var first = await SeriesIn(t1);
        var second = await SeriesIn(t2);
        using var pane = new ViewerPaneViewModel();
        pane.Load(first);
        await pane.LoadTask;
        pane.Lut = ColourLuts.ByName("Rainbow");
        pane.Load(second);
        await pane.LoadTask;
        Assert.Same(ColourLuts.Grey, pane.Lut);
    }

    [Fact]
    public async Task Reset_view_resets_lut_to_grey()
    {
        using var t = new TempFolder();
        using var pane = new ViewerPaneViewModel();
        pane.Load(await SeriesIn(t));
        await pane.LoadTask;
        pane.Lut = ColourLuts.ByName("Jet");
        pane.ResetView();
        Assert.Same(ColourLuts.Grey, pane.Lut);
    }
}
