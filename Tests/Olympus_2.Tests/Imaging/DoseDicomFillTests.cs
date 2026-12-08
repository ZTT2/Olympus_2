using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Item 14: Fill from DICOM… in the dose report editor.</summary>
public class DoseDicomFillTests
{
    public DoseDicomFillTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A synthetic CT series with patient extras, written to a folder (plus a localizer without CTDIvol).</summary>
    private static string WriteCtExam(TempFolder t)
    {
        var folder = Path.Combine(t.Path, "exam");
        var paths = SyntheticDicom.WriteCtSeries(folder, 4, sliceSpacing: 5, size: 16, studyDate: new DateTime(2026, 10, 3));
        foreach (var path in paths)
        {
            var file = DicomFile.Open(path);
            var ds = file.Dataset;
            ds.AddOrUpdate(DicomTag.PatientSex, "F");
            ds.AddOrUpdate(DicomTag.PatientAge, "034Y");
            ds.AddOrUpdate(DicomTag.PatientSize, "1.65");
            ds.AddOrUpdate(DicomTag.PatientWeight, "70");
            ds.AddOrUpdate(DicomTag.PatientBirthDate, "19920315");
            ds.AddOrUpdate(DicomTag.BodyPartExamined, "ABDOMEN");
            ds.AddOrUpdate(DicomTag.CTDIPhantomTypeCodeSequence, new DicomDataset
            {
                { DicomTag.CodeValue, "113691" }, { DicomTag.CodingSchemeDesignator, "DCM" }, { DicomTag.CodeMeaning, "IEC Body Dosimetry Phantom" },
            });
            file.Save(path);
        }
        var scout = SyntheticDicom.CtSlice(size: 16);
        scout.Remove(DicomTag.CTDIvol);
        new DicomFile(scout).Save(Path.Combine(folder, "scout.dcm"));
        return folder;
    }

    [Fact]
    public void A_folder_gives_the_axial_series_values()
    {
        using var t = new TempFolder();
        var values = DoseHeaderReader.Read(WriteCtExam(t), out var problem, TestContext.Current.CancellationToken);
        Assert.Null(problem);
        Assert.NotNull(values);
        Assert.Equal("CT", values.Modality);
        Assert.Equal(12.3, values.Ctdivol!.Value, 6);
        Assert.Equal(120.0, values.Kvp);
        Assert.Equal(250.0, values.Mas);
        Assert.Equal(new DateTime(2026, 10, 3), values.StudyDate);
        Assert.Equal(2.0, values.ScanLengthCm!.Value, 6);   // 0–15 mm plus a 5 mm slice
        Assert.Equal(32, values.PhantomCm);
        Assert.Equal("F", values.PatientSex);
        Assert.Equal(1.65, values.PatientSizeM);
        Assert.Equal(70.0, values.PatientWeightKg);
        Assert.False(values.IsDoseReport);
    }

    [Fact]
    public void A_dose_report_without_dose_values_says_so()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.Base("1.2.840.10008.5.1.4.1.1.88.67", "SR", null, null, null);
        var path = t.File("rdsr.dcm");
        new DicomFile(ds).Save(path);

        var values = DoseHeaderReader.Read(path, out _, TestContext.Current.CancellationToken)!;
        Assert.True(values.IsDoseReport);
        Assert.Null(values.Ctdivol);
        Assert.True(values.DoseReportWithoutDose);
        Assert.Contains("The dose report (RDSR) holds no CT dose or KAP value.", DoseDicomFill.Summary(new[] { "exam date" }, Array.Empty<string>(), values.DoseReportWithoutDose));
    }

    [Fact]
    public void Not_dicom_says_so()
    {
        using var t = new TempFolder();
        File.WriteAllText(t.File("notes.txt"), "hello");
        Assert.Null(DoseHeaderReader.Read(t.Path, out var problem, TestContext.Current.CancellationToken));
        Assert.Equal("No DICOM file could be read there.", problem);
    }

    [AvaloniaFact]
    public async Task A_new_report_is_filled_and_says_what_was_filled()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null);

        await editor.FillFromDicomAsync(WriteCtExam(t));

        Assert.Equal(DoseReport.Ct, editor.ExamType);
        Assert.Equal(new DateTime(2026, 10, 3), editor.ExamDate);
        Assert.Equal(SyntheticDicom.PatientId, editor.PatientMrn);
        Assert.Equal("TEST, PHANTOM", editor.PatientName);
        Assert.Equal(new DateTime(1992, 3, 15), editor.PatientDob);
        string? Field(string key) => editor.Fields.Single(f => f.Field.Key == key).Value;
        Assert.Equal("12.3", Field("ctdi"));
        Assert.Equal("2", Field("length"));
        Assert.Equal("Abdomen", Field("region"));
        Assert.Equal("32", Field("phantom"));
        Assert.Contains("Exam: Synthetic study", editor.Notes);
        Assert.Contains("Patient: sex F · age 034Y · height 1.65 m · weight 70 kg", editor.Notes);
        Assert.Equal("Filled: exam type, exam date, MRN, name, date of birth, CTDIvol, scan length (from the slice positions), body region, "
                     + "CTDI phantom, notes (exam and patient).", editor.FillSummary);
        Assert.True(editor.Calculation.IsComplete);
    }

    [AvaloniaFact]
    public void Values_already_entered_are_kept_and_named()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null)
        {
            PatientMrn = "MRN-9", ExamType = DoseReport.Radiography, Notes = "Clinical question"
        };
        editor.Fields.Single(f => f.Field.Key == "kvp").Value = "81";

        var summary = editor.ApplyDicom(new DoseDicomValues
        {
            Modality = "DX", PatientId = "OTHER", Kvp = 80, Mas = 2.5, StudyDescription = "Chest PA",
        });

        Assert.Equal("MRN-9", editor.PatientMrn);
        Assert.Equal("81", editor.Fields.Single(f => f.Field.Key == "kvp").Value);
        Assert.Equal("2.5", editor.Fields.Single(f => f.Field.Key == "mas").Value);
        Assert.Equal("Clinical question", editor.Notes);
        Assert.Equal("Filled: mAs. Kept your values: MRN, kVp, notes.", summary);
    }

    [AvaloniaFact]
    public void The_editor_view_hands_its_pickers_to_the_view_model()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null);
        var view = new Olympus_2.Views.DoseReportEditorView { DataContext = editor };
        Assert.NotNull(Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(view, "FillFromDicomButton"));
        Assert.NotNull(editor.PickDicomFile);
        Assert.NotNull(editor.PickDicomFolder);
    }

    [Fact]
    public void Exam_type_switches_only_while_the_worksheet_is_empty()
    {
        var ct = new DoseDicomValues { Modality = "CT" };
        Assert.Equal(DoseReport.Ct, DoseDicomFill.ExamTypeToSet(DoseReport.Radiography, worksheetEmpty: true, ct));
        Assert.Null(DoseDicomFill.ExamTypeToSet(DoseReport.Radiography, worksheetEmpty: false, ct));
        Assert.Null(DoseDicomFill.ExamTypeToSet(DoseReport.Fetal, worksheetEmpty: true, ct));
        Assert.Null(DoseDicomFill.ExamTypeToSet(DoseReport.Radiography, worksheetEmpty: true, new DoseDicomValues { Modality = "MR" }));
    }
}
