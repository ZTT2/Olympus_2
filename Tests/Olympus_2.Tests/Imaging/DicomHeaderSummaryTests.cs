using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FellowOakDicom;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Imaging;

/// <summary>The header summary shown on the DICOM Viewer's Header tab (side panel, Task 5).</summary>
public class DicomHeaderSummaryTests
{
    [Fact]
    public void Ct_summary_has_technique_dose_and_image()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var s = DicomHeaderSummary.Build(h, 2, 4, "");

            Assert.Equal("120 kV", Row(s, "Technique", "kVp")!.Value);
            Assert.Equal("12.30 mGy", Row(s, "Dose", "CTDIvol")!.Value);
            Assert.Null(Row(s, "Technique", "CTDIvol"));
            Assert.Equal("64 × 64", Row(s, "Image", "Matrix")!.Value);
            Assert.Equal("0.5 × 0.5 mm", Row(s, "Image", "Pixel spacing")!.Value);
            Assert.Equal("2 of 4", Row(s, "Series", "Image")!.Value);
        });
    }

    [Fact]
    public void Empty_rows_and_sections_are_left_out()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var bare = h with { Manufacturer = null, Model = null, StationName = null, DeviceSerial = null };
            var s = DicomHeaderSummary.Build(bare, 1, 1, "");

            Assert.DoesNotContain(s, x => x.Title == "Device");
            Assert.Null(Row(s, "Image", "Slice position"));
            Assert.Equal("z = 5 mm", Row(DicomHeaderSummary.Build(bare, 1, 1, "z = 5 mm"), "Image", "Slice position")!.Value);
        });
    }

    [Fact]
    public void Lossy_and_burned_in_rows_are_warnings()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var lossy = h with { IsLossy = true, TransferSyntaxName = "JPEG Baseline", BurnedInAnnotation = "YES" };
            var s = DicomHeaderSummary.Build(lossy, 1, 1, "");

            var transfer = Row(s, "Image", "Transfer syntax");
            Assert.NotNull(transfer);
            Assert.True(transfer!.IsWarning);
            var burned = Row(s, "Image", "Burned-in annotation");
            Assert.NotNull(burned);
            Assert.True(burned!.IsWarning);
        });
    }

    [Fact]
    public void Patient_fields_are_never_in_the_summary()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var withPatient = h with { PatientName = "DOE^JOHN", PatientId = "123" };
            var s = DicomHeaderSummary.Build(withPatient, 1, 1, "");

            var values = s.SelectMany(x => x.Rows).Select(r => r.Value).ToList();
            Assert.DoesNotContain(values, v => v.Contains("DOE"));
            Assert.DoesNotContain(values, v => v == "123");
        });
    }

    [Fact]
    public void A_header_without_an_image_has_no_image_section_and_does_not_throw()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var noImage = h with { Image = null };
            var s = DicomHeaderSummary.Build(noImage, 1, 1, "");

            Assert.DoesNotContain(s, x => x.Title == "Image");
            Assert.DoesNotContain(s, x => x.Title == "Technique");
        });
    }

    [Fact]
    public void ToText_lists_sections_and_tab_separated_rows()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var text = DicomHeaderSummary.ToText(DicomHeaderSummary.Build(h, 2, 4, ""));
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();

            Assert.Contains("Technique", lines);
            Assert.Contains("kVp\t120 kV", lines);
        });
    }

    [Fact]
    public void Numbers_keep_up_to_six_decimals()
    {
        Invariant(() =>
        {
            using var t = new TempFolder();
            var path = t.File("x.dcm");
            new DicomFile(SyntheticDicom.CtSlice()).Save(path);
            var h = DicomFileReader.Read(path).Header!;

            var s = DicomHeaderSummary.Build(h with { Ctdivol = 0.9375, Kap = 0.0004 }, 1, 1, "");

            Assert.Equal("0.94 mGy", Row(s, "Dose", "CTDIvol")!.Value);   // two decimals, display only
            Assert.StartsWith("0.0004", Row(s, "Dose", "KAP")!.Value);
        });
    }

    private static HeaderSummaryRow? Row(IReadOnlyList<HeaderSummarySection> s, string section, string label) =>
        s.FirstOrDefault(x => x.Title == section)?.Rows.FirstOrDefault(r => r.Label == label);

    /// <summary>Runs the body with the invariant culture so number text does not depend on the machine.</summary>
    private static void Invariant(Action body)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
