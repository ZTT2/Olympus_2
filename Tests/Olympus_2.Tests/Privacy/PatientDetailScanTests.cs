using System.Text;
using FellowOakDicom;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Services.Privacy;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Tests.Privacy;

/// <summary>The patient-detail scan of a file before it is attached (B3.29) and its redacted copies. Nothing here touches the network.</summary>
public class PatientDetailScanTests
{
    internal static byte[] ReportPdf(params string[] lines)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.Content().Column(column =>
            {
                foreach (var line in lines) column.Item().Text(line).FontSize(14);
            });
        })).GeneratePdf();
    }

    internal static byte[] Png()
    {
        using var bitmap = new SKBitmap(40, 30);
        bitmap.Erase(SKColors.LightBlue);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public void Labelled_details_are_found_by_kind_once_each()
    {
        var found = PatientDetailScan.FindInText("Patient name: Jane Doe\nMRN 1234567\nDOB: 1950-01-02\nPt. name Jane Doe\nPatient dose 2 mGy", 3);

        Assert.Equal(["patient name", "MRN", "date of birth"], found.Select(f => f.Kind));
        Assert.All(found, f => Assert.Equal(3, f.Page));
        Assert.Empty(PatientDetailScan.FindInText("Half-value layer 3.1 mm Al at 80 kV. Patient dose 1.2 mGy."));
    }

    [Fact]
    public void A_text_file_with_details_is_found_and_its_copy_keeps_the_labels_only()
    {
        var text = "Service call\nPatient ID: A998877\nTube replaced.";
        var result = PatientDetailScan.Scan("call.txt", Encoding.UTF8.GetBytes(text));

        Assert.Equal(PatientDetailOutcome.Found, result.Outcome);
        Assert.True(result.CanRedact);
        Assert.Equal("Patient ID", result.Summary);
        var copy = Encoding.UTF8.GetString(PatientDetailRedaction.Redact("call.txt", Encoding.UTF8.GetBytes(text)));
        Assert.DoesNotContain("A998877", copy);
        Assert.Contains("Patient ID: [removed]", copy);
        Assert.Contains("Tube replaced.", copy);
        Assert.Equal("call (redacted).txt", PatientDetailRedaction.NameFor("call.txt"));
    }

    [Fact]
    public void A_clean_file_and_a_picture_are_not_held()
    {
        Assert.Equal(PatientDetailOutcome.Clean, PatientDetailScan.Scan("notes.md", "kVp accuracy within 5 %"u8.ToArray()).Outcome);
        var picture = PatientDetailScan.Scan("plate.png", Png());
        Assert.Equal(PatientDetailOutcome.NotRead, picture.Outcome);
        Assert.Contains("pictures", picture.Note);
        Assert.Equal(PatientDetailOutcome.NotRead, PatientDetailScan.Scan("broken.pdf", [1, 2, 3]).Outcome);
    }

    [Fact]
    public void A_pdf_is_read_by_page_and_its_redacted_copy_has_no_text_left()
    {
        var pdf = ReportPdf("Service report", "Patient name: Jane Doe", "MRN: 1234567", "Generator calibrated.");
        var result = PatientDetailScan.Scan("report.pdf", pdf);

        Assert.Equal(PatientDetailOutcome.Found, result.Outcome);
        Assert.Equal("Patient name and MRN (page 1)", result.Summary);
        Assert.Equal(2, PatientDetailRedaction.PdfValueBoxes(pdf).Count);

        var copy = PatientDetailRedaction.Redact("report.pdf", pdf);
        var texts = PdfText.PageTexts(copy);
        Assert.Single(texts);
        Assert.DoesNotContain("Jane", texts[0]);
        Assert.Equal(PatientDetailOutcome.NotRead, PatientDetailScan.Scan("copy.pdf", copy).Outcome);   // pictures of the pages only
    }

    [Fact]
    public void The_boxes_cover_the_value_not_the_label()
    {
        var pdf = ReportPdf("MRN: 1234567");
        var box = Assert.Single(PatientDetailRedaction.PdfValueBoxes(pdf)).Box;
        var page = PdfDrawingImporter.RenderPage(pdf, 0, 72 * PatientDetailRedaction.PdfScale);
        Assert.True(box.Left > 40 * PatientDetailRedaction.PdfScale + 10, $"The box starts at {box.Left}: it should leave the label.");
        Assert.InRange(box.Right, box.Left + 20, page.Width);
    }

    [Fact]
    public void A_dicom_header_with_a_patient_is_found_and_the_copy_is_anonymised()
    {
        var ds = SyntheticDicom.CtSlice(size: 8);
        ds.AddOrUpdate(DicomTag.PatientName, "DOE^JANE");
        ds.AddOrUpdate(DicomTag.PatientBirthDate, "19500102");
        using var stream = new MemoryStream();
        new DicomFile(ds).Save(stream);

        var result = PatientDetailScan.Scan("slice.dcm", stream.ToArray());
        Assert.Equal(PatientDetailOutcome.Found, result.Outcome);
        Assert.Contains(result.Findings, f => f.Kind == "patient name");
        Assert.Contains(result.Findings, f => f.Kind == "date of birth");

        var copy = PatientDetailRedaction.Redact("slice.dcm", stream.ToArray());
        var after = PatientDetailScan.Scan("slice.dcm", copy);
        Assert.DoesNotContain(after.Findings, f => f.Kind is "patient name" or "date of birth");
    }

    [Fact]
    public void A_phantom_header_is_not_a_patient()
    {
        var ds = SyntheticDicom.CtSlice(size: 8);
        ds.AddOrUpdate(DicomTag.PatientName, "TEST^PHANTOM");
        ds.Remove(DicomTag.PatientID);
        ds.Remove(DicomTag.PatientBirthDate);
        ds.Remove(DicomTag.AccessionNumber);
        using var stream = new MemoryStream();
        new DicomFile(ds).Save(stream);
        Assert.Equal(PatientDetailOutcome.Clean, PatientDetailScan.Scan("phantom.dcm", stream.ToArray()).Outcome);
    }

    [Fact]
    public void Claude_answers_name_known_kinds_only()
    {
        var found = PatientDetailAssistant.ParseText("""Here: {"kinds": ["patient name", "MRN", "favourite colour", "MRN"]}""");
        Assert.Equal(["patient name", "MRN"], found!.Select(f => f.Kind));
        Assert.Empty(PatientDetailAssistant.ParseText("""{"kinds": []}""")!);
        Assert.Null(PatientDetailAssistant.ParseText("I can't tell."));
    }
}
