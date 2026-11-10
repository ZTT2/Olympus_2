using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Input;
using Olympus_2.Controls;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

public class DragThresholdTests
{
    [Fact] public void Small_movement_is_a_click_not_a_drag()
        => Assert.False(DragThreshold.Exceeded(new Point(10, 10), new Point(12, 11)));

    [Fact] public void Movement_past_four_pixels_starts_a_drag()
        => Assert.True(DragThreshold.Exceeded(new Point(10, 10), new Point(15, 10)));

    [Fact]
    public void Exactly_four_pixels_is_still_a_click()
        => Assert.False(DragThreshold.Exceeded(new Point(10, 10), new Point(14, 10)));

    [Fact]
    public void A_diagonal_movement_is_measured_by_its_distance()
        => Assert.True(DragThreshold.Exceeded(new Point(10, 10), new Point(13, 13)));

    [Fact]
    public async Task A_series_drag_carries_the_item_itself()
    {
        using var t = new TempFolder();
        var item = new ImportedSeriesItem(await SyntheticSeries(t));
        Assert.Same(item, SeriesDrag.TryGet(SeriesDrag.Create(item)));
    }

    [Fact]
    public void Something_that_is_not_a_series_drag_gives_null()
        => Assert.Null(SeriesDrag.TryGet(new DataTransfer()));

    private static async Task<ImportedSeries> SyntheticSeries(TempFolder t)
    {
        SyntheticDicom.WriteCtSeries(t.Path, 3, sliceSpacing: 5);
        return (await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, CancellationToken.None)).Series.Single();
    }
}
