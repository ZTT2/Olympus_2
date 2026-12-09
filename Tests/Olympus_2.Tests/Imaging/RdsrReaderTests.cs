using FellowOakDicom;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Imaging.SyntheticRdsr;

namespace Olympus_2.Tests.Imaging;

/// <summary>Item 48: the CT radiation dose structured report reader and Fill from DICOM from an RDSR.</summary>
public class RdsrReaderTests
{
    public RdsrReaderTests() => TestEnvironment.UseInvariantNumbers();

    private static DicomDataset ThreePartExam() => Ct("1.2.3.4.5", new[]
    {
        new Acquisition("Topogram", "Chest", 0.12, 3.1, Localizer: true),
        new Acquisition("Head Routine", "Head", 45.5, 700, PhantomCm: 16, Kvp: 120),
        new Acquisition("Chest Routine", "Chest", 0.0081, 420, Kvp: 100, Ssde: 11.2, CtdivolUnit: "Gy"),
    }, dlpTotal: 1123.1, deviceSerial: "CT-12345", studyDate: new DateTime(2026, 11, 2));

    [Fact]
    public void A_CT_report_gives_the_DLP_total_and_each_acquisition()
    {
        var report = RdsrReader.Read(ThreePartExam())!;

        Assert.Equal("1.2.3.4.5", report.StudyInstanceUid);
        Assert.Equal(new DateTime(2026, 11, 2), report.StudyDate);
        Assert.Equal("CT-12345", report.DeviceSerial);
        Assert.Equal("ACC-1", report.AccessionNumber);
        Assert.Equal(1123.1, report.DlpTotalMgyCm);
        Assert.True(report.IsCt);
        Assert.Equal(3, report.Acquisitions.Count);

        var scout = report.Acquisitions[0];
        Assert.True(scout.IsLocalizer);
        var head = report.Acquisitions[1];
        Assert.Equal(("Head Routine", "Head", 45.5, 700.0, 16, 120.0), (head.Protocol, head.TargetRegion, head.CtdivolMgy, head.DlpMgyCm, head.PhantomCm, head.Kvp));
        Assert.False(head.IsLocalizer);
        Assert.Null(head.SsdeMgy);
        var chest = report.Acquisitions[2];
        Assert.Equal(8.1, chest.CtdivolMgy!.Value, 9);   // Gy converted to mGy
        Assert.Equal(32, chest.PhantomCm);
        Assert.Equal(100.0, chest.Kvp);                  // the first X-ray source's kVp, not the second's
        Assert.Equal(11.2, chest.SsdeMgy);

        Assert.Equal(45.5, report.PeakCtdivolMgy);       // the localizer never counts
        Assert.Equal("Head Routine", report.Protocol);   // the scan with the highest DLP
    }

    [Fact]
    public void The_device_observer_serial_is_used_when_the_header_has_none_and_the_DLP_sums_without_a_total()
    {
        var ds = Ct("1.2.3", new[] { new Acquisition("A", "Chest", 5, 100), new Acquisition("B", "Chest", 6, 150) }, observerSerial: "OBS-9");
        var report = RdsrReader.Read(ds)!;
        Assert.Equal("OBS-9", report.DeviceSerial);
        Assert.Null(report.DlpTotalMgyCm);
        Assert.Equal(250.0, report.TotalDlpMgyCm);
    }

    [Fact]
    public void An_image_or_another_SR_is_not_a_dose_report()
    {
        var image = new DicomDataset { { DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.2" }, { DicomTag.Modality, "CT" } };
        Assert.Null(RdsrReader.Read(image));
        var sr = new DicomDataset { { DicomTag.SOPClassUID, "1.2.840.10008.5.1.4.1.1.88.33" } };
        sr.Add(new DicomSequence(DicomTag.ConceptNameCodeSequence, Code("18748-4", "LN", "Diagnostic Imaging Report")));
        Assert.Null(RdsrReader.Read(sr));
    }

    [Fact]
    public void A_folder_gives_its_dose_reports_and_counts_the_other_files()
    {
        using var t = new TempFolder();
        Save(AbdomenPelvis("1.1"), t.File("a/one.dcm"));
        Save(AbdomenPelvis("1.2"), t.File("b/two.dcm"));
        File.WriteAllText(t.File("notes.txt"), "not DICOM");

        var reports = RdsrReader.ReadAll(t.Path, out var others, TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "1.1", "1.2" }, reports.Select(r => r.StudyInstanceUid).Order());
        Assert.Equal(1, others);
    }

    [Fact]
    public void Fill_from_DICOM_reads_the_CT_dose_from_a_dose_report()
    {
        using var t = new TempFolder();
        var path = Save(ThreePartExam(), t.File("rdsr.dcm"));

        var values = DoseHeaderReader.Read(path, out var problem, TestContext.Current.CancellationToken)!;
        Assert.Null(problem);
        Assert.True(values.IsDoseReport);
        Assert.False(values.DoseReportWithoutDose);
        Assert.Equal("CT", values.Modality);
        Assert.Equal(45.5, values.Ctdivol);
        Assert.Equal(1123.1, values.DlpTotalMgyCm);
        Assert.Equal(1123.1 / 45.5, values.ScanLengthCm!.Value, 9);   // so the worksheet's DLP is the report's total
        Assert.Equal(16, values.PhantomCm);
        Assert.Equal("Head", DoseDicomFill.Region(values.BodyPart));

        var notes = DoseDicomFill.NotesText(values);
        Assert.Contains("Dose report (RDSR): DLP total 1123.1 mGy·cm, 3 acquisitions.", notes);
        Assert.Contains("• Topogram · localizer · Chest", notes);
        Assert.Contains("• Head Routine · Head · CTDIvol 45.5 mGy (16 cm) · DLP 700 mGy·cm · 120 kV", notes);
        Assert.Contains("SSDE 11.2 mGy", notes);
        Assert.DoesNotContain("aren't read yet", DoseDicomFill.Summary(new[] { "CTDIvol" }, Array.Empty<string>(), values.DoseReportWithoutDose));

        var filled = new List<string>();
        var worksheet = DoseDicomFill.WorksheetValues(DoseWorksheet.FieldsFor(DoseReport.Ct, null), new Dictionary<string, string?>(), values,
            filled, new List<string>());
        Assert.Equal("45.5", worksheet["ctdi"]);
        Assert.Contains("scan length (DLP total ÷ CTDIvol)", filled);
    }
}
