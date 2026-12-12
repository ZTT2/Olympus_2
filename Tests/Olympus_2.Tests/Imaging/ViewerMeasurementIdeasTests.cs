using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FellowOakDicom;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>ROI histograms (DCM.04), the measurements table (DCM.13), the exposure index (DCM.14) and dose against the DRL (DCM.15).</summary>
public class ViewerMeasurementIdeasTests
{
    private static ImageFrame Frame(int size, Func<int, int, float> value)
    {
        var v = new float[size * size];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++) v[y * size + x] = value(x, y);
        return new ImageFrame(size, size, v) { RowSpacingMm = 1, ColumnSpacingMm = 1, Units = "HU" };
    }

    [Fact]
    public void Histogram_of_a_symmetric_region_has_no_skew_and_counts_every_pixel()
    {
        var values = Enumerable.Range(0, 101).Select(i => (float)i).ToList();
        var h = RoiHistogram.Of(values, 10)!;
        Assert.Equal(101, h.Counts.Sum());
        Assert.Equal(50, h.Mean, 6);
        Assert.Equal(0, h.Skewness, 6);
        Assert.Equal(1, h.Heights.Max(), 6);
    }

    [Fact]
    public void Histogram_shows_a_bright_bubble_as_positive_skew()
    {
        var values = Enumerable.Repeat(0f, 95).Concat(Enumerable.Repeat(100f, 5)).ToList();
        var h = RoiHistogram.Of(values)!;
        Assert.True(h.Skewness > 2);
        Assert.Null(RoiHistogram.Of([1f]));
    }

    [Fact]
    public void An_roi_gets_a_histogram_with_its_pixel_count_and_skew_text()
    {
        var f = Frame(20, (x, _) => x < 10 ? 0 : 100);
        var a = new Annotation(AnnotationKind.Rectangle);
        a.Points.Add(new PixelPoint(0, 0));
        a.Points.Add(new PixelPoint(19.9, 19.9));
        a.Measure(f);
        Assert.NotNull(a.Histogram);
        Assert.Equal(a.Stats!.PixelCount, a.Histogram!.Counts.Sum());
        Assert.Contains("Skew", a.DetailText);
        Assert.Equal(a.Stats.PixelCount, RoiStatistics.ValuesIn(f, RoiShape.Rectangle, a.Points).Count);
    }

    [Fact]
    public void Measurements_table_lists_rois_and_lengths_by_slice()
    {
        var f = Frame(20, (_, _) => 10);
        var roi = new Annotation(AnnotationKind.Ellipse) { Label = "Centre" };
        roi.Points.Add(new PixelPoint(2, 2)); roi.Points.Add(new PixelPoint(12, 12));
        roi.Measure(f);
        var line = new Annotation(AnnotationKind.Distance);
        line.Points.Add(new PixelPoint(0, 0)); line.Points.Add(new PixelPoint(3, 4));
        line.Measure(f);
        var transient = new Annotation(AnnotationKind.Rectangle) { IsTransient = true };

        var rows = MeasurementTable.Rows([(4, line), (1, roi), (1, transient)]);

        Assert.Equal(2, rows.Count);
        Assert.Equal(("Centre", 2), (rows[0].Name, rows[0].Slice));
        Assert.Equal(10, rows[0].Mean!.Value, 6);
        Assert.Equal(("Distance", 5, "5", "mm"), (rows[1].Name, rows[1].Slice, rows[1].Value, rows[1].Units));
        var csv = MeasurementTable.Csv(rows);
        Assert.StartsWith("Name,Slice,Mean,SD", csv);
        var paste = MeasurementTable.PasteText(rows, CultureInfo.InvariantCulture);
        Assert.Equal(3, paste.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("Centre\t2\t10.0", paste);
    }

    [Theory]
    [InlineData("400", "400", null, 0.0, false)]
    [InlineData("800", "400", null, 3.01, true)]
    [InlineData("500", null, "-1.5", -1.5, true)]
    public void Exposure_index_works_out_or_reads_the_deviation_index(string ei, string? target, string? di, double expected, bool outside)
    {
        var t = new Dictionary<string, string> { [ExposureIndexReading.EiName] = ei };
        if (target is not null) t[ExposureIndexReading.TargetName] = target;
        if (di is not null) t[ExposureIndexReading.DiName] = di;
        var r = ExposureIndexReading.From(t)!;
        Assert.Equal(expected, r.Di!.Value, 2);
        Assert.Equal(outside, r.IsOutside);
        Assert.Null(ExposureIndexReading.From(new Dictionary<string, string>()));
    }

    [Fact]
    public void Header_summary_shows_the_exposure_index_and_flags_dose_above_the_drl()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            var ds = SyntheticDicom.CtSlice();
            ds.AddOrUpdate(DicomTag.SeriesDescription, "Adult head");
            ds.AddOrUpdate(DicomTag.CTDIvol, 70.0);
            ds.AddOrUpdate(DicomTag.ExposureIndex, 800.0);
            ds.AddOrUpdate(DicomTag.TargetExposureIndex, 400.0);
            new DicomFile(ds).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var s = DicomHeaderSummary.Build(h, 1, 1, "");

            var di = s.First(x => x.Title == "Exposure index").Rows.First(r => r.Label == "DI");
            Assert.True(di.IsWarning);
            var dose = s.First(x => x.Title == "Dose").Rows;
            Assert.True(dose.First(r => r.Label == "CTDIvol").IsWarning);
            Assert.Contains(dose, r => r.Label == "DRL (Head)");
            Assert.DoesNotContain(s.First(x => x.Title == "Technique").Rows, r => r.Label == "EI");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
