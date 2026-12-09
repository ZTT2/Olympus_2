using Avalonia.Headless.XUnit;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus.PhantomQa;
using Olympus.PhantomQa.Us;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PhantomAnalysis;

namespace Olympus_2.Tests.Imaging;

/// <summary>The DICOM Viewer's Phantom analysis tab on an ultrasound image saved as colour with its calibrated region (item 31).</summary>
public class PhantomAnalysisPlanarTabTests
{
    private const int Rows = 400, Columns = 300;

    /// <summary>
    /// An RGB ultrasound image: speckle in the region (20, 20)–(279, 379) at 0.2 mm a pixel that fades 4 grey levels per mm into a floor at 40 mm deep,
    /// grey in all three channels, and a white title outside the region.
    /// </summary>
    private static TempFolder UltrasoundImage()
    {
        var t = new TempFolder();
        var ds = SyntheticDicom.Base("1.2.840.10008.5.1.4.1.1.6.1", "US", null, null, null);
        var region = new DicomDataset
        {
            { DicomTag.RegionSpatialFormat, (ushort)1 }, { DicomTag.PhysicalUnitsXDirection, (ushort)3 }, { DicomTag.PhysicalUnitsYDirection, (ushort)3 },
            new DicomUnsignedLong(DicomTag.RegionLocationMinX0, 20u), new DicomUnsignedLong(DicomTag.RegionLocationMinY0, 20u),
            new DicomUnsignedLong(DicomTag.RegionLocationMaxX1, 279u), new DicomUnsignedLong(DicomTag.RegionLocationMaxY1, 379u),
            { DicomTag.PhysicalDeltaX, 0.02 }, { DicomTag.PhysicalDeltaY, 0.02 },
        };
        ds.AddOrUpdate(new DicomSequence(DicomTag.SequenceOfUltrasoundRegions, region));
        ds.AddOrUpdate(DicomTag.SeriesDescription, "C1-6 phantom");
        ds.AddOrUpdate(DicomTag.Rows, (ushort)Rows);
        ds.AddOrUpdate(DicomTag.Columns, (ushort)Columns);
        ds.AddOrUpdate(DicomTag.BitsAllocated, (ushort)8);
        ds.AddOrUpdate(DicomTag.BitsStored, (ushort)8);
        ds.AddOrUpdate(DicomTag.HighBit, (ushort)7);
        ds.AddOrUpdate(DicomTag.PixelRepresentation, (ushort)0);
        ds.AddOrUpdate(DicomTag.SamplesPerPixel, (ushort)3);
        ds.AddOrUpdate(DicomTag.PlanarConfiguration, (ushort)0);
        ds.AddOrUpdate(DicomTag.PhotometricInterpretation, "RGB");
        var random = new Random(2);
        var bytes = new byte[Rows * Columns * 3];
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                double grey = 0;
                if (x is >= 20 and <= 279 && y is >= 20 and <= 379)
                    grey = Math.Max(200 - 4 * (y - 20) * 0.2, 40) + 40 * Math.Log10(-Math.Log(1 - random.NextDouble()));
                else if (y < 12 && x < 150) grey = 255;
                byte b = (byte)Math.Clamp(grey, 0, 255);
                bytes[(y * Columns + x) * 3] = bytes[(y * Columns + x) * 3 + 1] = bytes[(y * Columns + x) * 3 + 2] = b;
            }
        DicomPixelData.Create(ds, true).AddFrame(new MemoryByteBuffer(bytes));
        new DicomFile(ds).Save(t.File("us.dcm"));
        return t;
    }

    [AvaloniaFact]
    public async Task A_colour_ultrasound_image_is_measured_with_its_header_scale_and_no_criteria_pickers()
    {
        using var t = UltrasoundImage();
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync([t.Path]);
        var series = vm.Series.Single();
        vm.OpenInPane(series);
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;
        var tab = vm.PhantomAnalysis;

        Assert.True(tab.HasResults, tab.ErrorText ?? tab.EmptyText);
        Assert.Equal(UltrasoundAnalyzer.AnalyzerId, tab.SelectedAnalyzer?.Id);
        Assert.False(tab.HasCriteria);
        Assert.Equal(PhantomAnalysisViewModel.NoCriteriaText, tab.CriteriaText);
        Assert.Equal(3, tab.ManualRows.Count);   // ring-down and the cyst's two diameters
        Assert.Contains(tab.Lines, l => l.Test == UltrasoundAnalyzer.PenetrationTest && l.Verdict is null && System.Text.RegularExpressions.Regex.IsMatch(l.MeasuredText, @"^(3\.9|4\.0|4\.1)"));   // the floor starts 40 mm deep

        var input = PhantomQaSeries.From(series.Series, cancellationToken: TestContext.Current.CancellationToken);
        var slice = Assert.Single(input.Slices);
        Assert.Equal(0.2, slice.ColumnSpacingMm, 6);
        Assert.Equal("20 20 279 379", input.Attributes[QaAttributes.ImageRegion]);
        Assert.DoesNotContain(QaAttributes.PixelSpacingKnown, input.Attributes.Keys);
    }
}
