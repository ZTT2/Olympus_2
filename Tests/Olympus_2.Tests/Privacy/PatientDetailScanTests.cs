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
        var redacted = PatientDetailRedaction.Redact("call.txt", Encoding.UTF8.GetBytes(text));
        Assert.Null(redacted.Warning);
        var copy = Encoding.UTF8.GetString(redacted.Data);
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

        var redacted = PatientDetailRedaction.Redact("report.pdf", pdf);
        Assert.Null(redacted.Warning);
        var copy = redacted.Data;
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

        var redacted = PatientDetailRedaction.Redact("slice.dcm", stream.ToArray());
        Assert.Null(redacted.Warning);
        var after = PatientDetailScan.Scan("slice.dcm", redacted.Data);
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
        Assert.Equal(PatientDetailOutcome.Clean, PatientDetailScan.Scan("IMG0001", stream.ToArray()).Outcome);   // DICOM by its DICM mark
        Assert.Null(PatientDetailScan.Scan("phantom.dcm", stream.ToArray()).Note);   // the redaction note only when something was found
    }

    [Fact]
    public void A_dicom_file_without_an_extension_is_read_by_its_mark_and_its_name_is_checked()
    {
        var ds = SyntheticDicom.CtSlice(size: 8);
        ds.AddOrUpdate(DicomTag.PatientName, "DOE^JANE");
        using var stream = new MemoryStream();
        new DicomFile(ds).Save(stream);
        var result = PatientDetailScan.Scan("IMG0001", stream.ToArray());
        Assert.Contains(result.Findings, f => f.Kind == "patient name" && f.Page == 0);
        Assert.False(result.NameHasIdentifier);
        Assert.True(PatientDetailScan.Scan("Doe Jane CT.dcm", stream.ToArray()).NameHasIdentifier);
        Assert.True(PatientDetailScan.Scan("DOE^JANE.dcm", stream.ToArray()).NameHasIdentifier);
    }

    [Fact]
    public void A_name_runs_to_the_end_of_its_line_and_a_header_row_labels_the_next_line()
    {
        Assert.Equal("Patient name: [removed]\nkVp 80", PatientDetailRedaction.RedactText("Patient name: Doe, Jane\nkVp 80"));
        Assert.Equal("MRN: [removed], kVp 80", PatientDetailRedaction.RedactText("MRN: 1234567, kVp 80"));
        Assert.Equal("Surname   MRN\n[removed]\n[removed]\n\nkVp 80", PatientDetailRedaction.RedactText("Surname   MRN\nDoe   998877\nRoe   112233\n\nkVp 80"));
        Assert.Equal(["patient name", "MRN", "hospital number", "patient ID"],
            PatientDetailScan.FindInText("First name: Jane\nMR# 5512\nHospital no. 12\npatient_id: 7").Select(f => f.Kind));
    }

    [Fact]
    public void A_table_with_a_patient_column_is_cut_in_every_row()
    {
        var csv = "Date,Patient Name,kVp\n2026-01-02,\"Doe, Jane\",80\n2026-01-03,Roe Rick,81\n";
        var result = PatientDetailScan.Scan("log.csv", Encoding.UTF8.GetBytes(csv));
        Assert.Equal(PatientDetailOutcome.Found, result.Outcome);
        var copy = Encoding.UTF8.GetString(PatientDetailRedaction.Redact("log.csv", Encoding.UTF8.GetBytes(csv)).Data);
        Assert.Equal("Date,Patient Name,kVp\n2026-01-02,[removed],80\n2026-01-03,[removed],81\n", copy);
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("empty.tsv", "MRN\tkVp\n"u8.ToArray()).Outcome);   // a header alone counts
        Assert.Equal(PatientDetailOutcome.Clean, PatientDetailScan.Scan("plain.csv", "Date,kVp\n2026-01-02,80\n"u8.ToArray()).Outcome);
    }

    [Fact]
    public void A_utf16_file_is_read_and_written_back_as_utf16()
    {
        var data = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("DOB: 1950-01-02\nok")).ToArray();
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("note.txt", data).Outcome);
        var copy = PatientDetailRedaction.Redact("note.txt", data).Data;
        Assert.Equal([0xFF, 0xFE], copy[..2]);
        Assert.Equal("DOB: [removed]\nok", Encoding.Unicode.GetString(copy, 2, copy.Length - 2));
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("bare.txt", Encoding.Unicode.GetBytes("MRN 1234567")).Outcome);
    }

    [Fact]
    public void A_file_name_with_a_patient_detail_is_found_even_when_its_content_is_not_read()
    {
        var result = PatientDetailScan.Scan("MRN 1234567 chest.xlsx", [1, 2, 3]);
        Assert.Equal(PatientDetailOutcome.Found, result.Outcome);
        Assert.True(result.NameHasIdentifier);
        Assert.Equal("MRN in the file name", result.Summary);
        Assert.Equal("attachment.xlsx", PatientDetailScan.NeutralName(result.FileName));
        Assert.Contains(".xlsx", PatientDetailScan.Scan("sheet.xlsx", [1, 2, 3]).Note);
    }

    [Fact]
    public void A_word_document_is_read_in_its_headers_text_boxes_and_deleted_text()
    {
        static string Part(string body) =>
            $"""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>{body}</w:body></w:document>""";
        byte[] Docx(string name, string xml)
        {
            using var ms = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                using (var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open())) w.Write(Part("<w:p><w:r><w:t>Service visit</w:t></w:r></w:p>"));
                using (var w = new StreamWriter(zip.CreateEntry(name).Open())) w.Write(xml);
            }

            return ms.ToArray();
        }

        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("a.docx", Docx("word/header1.xml", Part("<w:p><w:r><w:t>MRN 123</w:t></w:r></w:p>"))).Outcome);
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("b.docx", Docx("word/comments.xml", Part("<w:p><w:r><w:delText>DOB 1950-01-02</w:delText></w:r></w:p>"))).Outcome);
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("c.docx", Docx("word/footer2.xml",
            Part("<w:p><w:r><w:pict><w:txbxContent><w:p><w:r><w:t>Patient name: Jane</w:t></w:r></w:p></w:txbxContent></w:pict></w:r></w:p>"))).Outcome);
        Assert.Equal(PatientDetailOutcome.Clean, PatientDetailScan.Scan("d.docx", Docx("word/styles.xml", Part("<w:p><w:r><w:t>MRN 123</w:t></w:r></w:p>"))).Outcome);
    }

    [Fact]
    public void A_clean_pdf_keeps_its_notes_on_pages_not_checked()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var pdf = Document.Create(doc =>
        {
            doc.Page(p => p.Content().Text("kVp accuracy"));
            doc.Page(p => p.Content().Column(_ => { }));
        }).GeneratePdf();
        var result = PatientDetailScan.Scan("two.pdf", pdf);
        Assert.Equal(PatientDetailOutcome.Clean, result.Outcome);
        Assert.Contains("1 page has no text", result.Note);
    }

    [Fact]
    public void A_rotated_page_still_gets_its_boxes()
    {
        var pdf = ReportPdf("Service report", "MRN: 1234567");
        using var input = new MemoryStream(pdf);
        var doc = PdfSharp.Pdf.IO.PdfReader.Open(input, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Modify);
        doc.Pages[0].Rotate = 90;
        using var output = new MemoryStream();
        doc.Save(output);
        var rotated = output.ToArray();

        var box = Assert.Single(PatientDetailRedaction.PdfValueBoxes(rotated)).Box;
        Assert.True(box.Width > 0 && box.Height > 0);
        Assert.Null(PatientDetailRedaction.Redact("r.pdf", rotated).Warning);
    }

    [Fact]
    public void A_copy_over_the_size_limit_is_drawn_smaller_and_warned_when_it_still_does_not_fit()
    {
        var pdf = ReportPdf("MRN: 1234567");
        var full = PatientDetailRedaction.RedactPdf(pdf).Data.Length;
        Assert.True(PatientDetailRedaction.Redact("a.pdf", pdf, maxBytes: full - 1).Data.Length < full);
        Assert.Contains("too big", PatientDetailRedaction.Redact("a.pdf", pdf, maxBytes: 100).Warning);
    }

    [Fact]
    public void Stacked_labels_pair_with_the_lines_below_them()
    {
        Assert.Equal("Patient Name\nMRN\nDOB\n[removed]\n[removed]\n[removed]\nkVp 80",
            PatientDetailRedaction.RedactText("Patient Name\nMRN\nDOB\nJohn Smith\n12345\n01/01/1950\nkVp 80"));
        var copy = PatientDetailRedaction.Redact("t.txt", Encoding.UTF8.GetBytes("Patient Name   MRN   DOB\nJohn Smith   12345   01/01/1950\nJane Roe   67890   02/02/1960\n\nkVp 80"));
        Assert.Null(copy.Warning);
        var text = Encoding.UTF8.GetString(copy.Data);
        Assert.DoesNotContain("John", text);
        Assert.DoesNotContain("67890", text);
        Assert.EndsWith("\n\nkVp 80", text);
    }

    [Fact]
    public void Clinical_text_is_not_taken_for_a_patient_detail()
    {
        Assert.Empty(PatientDetailScan.FindInText("MR #2 coil check passed"));
        Assert.Empty(PatientDetailScan.FindInText("Checked the label against the patient ID.\nkVp 80"));
        Assert.Equal("Patient name: [removed]\tTube output 45 uGy/mAs",
            PatientDetailRedaction.RedactText("Patient name: Jane Doe\tTube output 45 uGy/mAs"));
        Assert.Equal("Patient name: [removed]   Tube output 45 uGy/mAs",
            PatientDetailRedaction.RedactText("Patient name: Jane Doe   Tube output 45 uGy/mAs"));
    }

    [Fact]
    public void A_table_header_below_a_title_or_a_blank_line_still_names_its_columns()
    {
        static string Copy(string name, string text) => Encoding.UTF8.GetString(PatientDetailRedaction.Redact(name, Encoding.UTF8.GetBytes(text)).Data);
        Assert.Equal("Daily QC log\nDate,Patient Name,kVp\n2026-01-02,[removed],80\n",
            Copy("log.csv", "Daily QC log\nDate,Patient Name,kVp\n2026-01-02,Jane Doe,80\n"));
        Assert.Equal("\nDate;MRN;kVp\n2026-01-02;[removed];80\n", Copy("log.csv", "\nDate;MRN;kVp\n2026-01-02;1234567;80\n"));
        Assert.Equal("Date,Patient Name,kVp\n2026-01-02,[removed],80\n", Copy("log.csv", "Date,Patient Name,kVp\n2026-01-02,\"Doe,\nJane\",80\n"));
    }

    [Fact]
    public void A_utf32_file_is_read_and_written_back_as_utf32()
    {
        var data = Encoding.UTF32.GetPreamble().Concat(Encoding.UTF32.GetBytes("DOB: 1950-01-02\nok")).ToArray();
        Assert.Equal(PatientDetailOutcome.Found, PatientDetailScan.Scan("note.txt", data).Outcome);
        var copy = PatientDetailRedaction.Redact("note.txt", data).Data;
        Assert.Equal([0xFF, 0xFE, 0, 0], copy[..4]);
        Assert.Equal("DOB: [removed]\nok", Encoding.UTF32.GetString(copy, 4, copy.Length - 4));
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
