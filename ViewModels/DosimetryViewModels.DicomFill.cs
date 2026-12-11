using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

/// <summary>The dose report editor's Fill from DICOM… (values read from a DICOM header).</summary>
public partial class DoseReportEditorViewModel
{
    // ------------------------------------------------------------------ Fill from DICOM…

    /// <summary>Opens a file dialog for one DICOM file; set by the view (null path = cancelled).</summary>
    public Func<Task<string?>>? PickDicomFile { get; set; }

    /// <summary>Opens a folder dialog; set by the view (null path = cancelled).</summary>
    public Func<Task<string?>>? PickDicomFolder { get; set; }

    /// <summary>What the last *Fill from DICOM…* filled and kept ("Filled: CTDIvol, kVp, exam date."), or why it filled nothing.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFillSummary))]
    private string? _fillSummary;

    public bool HasFillSummary => !string.IsNullOrWhiteSpace(FillSummary);

    [ObservableProperty] private bool _isFilling;

    [RelayCommand]
    private async Task FillFromDicomFile()
    {
        if (PickDicomFile is { } pick && await pick() is { } path) await FillFromDicomAsync(path);
    }

    [RelayCommand]
    private async Task FillFromDicomFolder()
    {
        if (PickDicomFolder is { } pick && await pick() is { } path) await FillFromDicomAsync(path);
    }

    /// <summary>Reads the DICOM file or folder off the UI thread and fills the empty values from it (<see cref="ApplyDicom"/>).</summary>
    public async Task FillFromDicomAsync(string path)
    {
        if (IsFilling) return;
        IsFilling = true;
        FillSummary = "Reading the DICOM header…";
        try
        {
            string? problem = null;
            DoseDicomValues? values = null;
            if (await AttemptAsync(async () => values = await Task.Run(() => Services.Dicom.DoseHeaderReader.Read(path, out problem)),
                    "The DICOM could not be read.") is { } failure)
                problem = failure;
            FillSummary = values is null ? problem : ApplyDicom(values);
        }
        finally
        {
            IsFilling = false;
        }
    }

    /// <summary>
    /// Fills the empty values from a DICOM header: the exam type (only while the worksheet is empty), exam date (a new report's
    /// default date counts as empty), MRN, name, date of birth, the worksheet values and, when empty, the notes (exam description,
    /// patient sex, age, height, weight). Values already entered are kept. Returns the summary shown under the button.
    /// </summary>
    public string ApplyDicom(DoseDicomValues values)
    {
        var filled = new List<string>();
        var kept = new List<string>();

        var worksheetEmpty = Fields.All(f => string.IsNullOrWhiteSpace(f.Value));
        if (DoseDicomFill.ExamTypeToSet(ExamType, worksheetEmpty, values) is { } examType)
        {
            ExamType = examType;
            filled.Add("exam type");
        }

        // A fluoroscopy dose report with Ka,r: the worksheet from the unit's reference air kerma, while nothing is typed yet (DOS.03).
        if (ExamType == DoseReport.Fluoroscopy && values.AirKermaMgy is not null && Method != DoseWorksheet.FluoroReferenceKerma
            && Fields.All(f => string.IsNullOrWhiteSpace(f.Value)))
        {
            Method = DoseWorksheet.FluoroReferenceKerma;
            filled.Add("method");
        }

        if (ExamType == DoseReport.Fluoroscopy && values.SkinDoseEvents.Count > 0)
        {
            SkinDoseEvents = SkinDoseMaps.Format(values.SkinDoseEvents);
            filled.Add($"skin dose map ({values.SkinDoseEvents.Count.Plural("irradiation event")})");
        }

        if (values.StudyDate is { } studyDate)
        {
            if (ExamDate is null || (_existing is null && ExamDate == DateTime.Today))
            {
                if (ExamDate != studyDate.Date) { ExamDate = studyDate.Date; filled.Add("exam date"); }
            }
            else if (ExamDate != studyDate.Date) kept.Add("exam date");
        }

        FillText(PatientMrn, values.PatientId, v => PatientMrn = v, "MRN", filled, kept);
        FillText(PatientName, DoseDicomFill.PersonName(values.PatientName), v => PatientName = v, "name", filled, kept);
        if (values.PatientBirthDate is { } born)
        {
            if (PatientDob is null) { PatientDob = born.Date; filled.Add("date of birth"); }
            else if (PatientDob != born.Date) kept.Add("date of birth");
        }

        var current = Fields.ToDictionary(f => f.Field.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
        var worksheet = DoseDicomFill.WorksheetValues(Fields.Select(f => f.Field), current, values, filled, kept);
        foreach (var f in Fields)
            if (worksheet.TryGetValue(f.Field.Key, out var v)) f.Value = v;

        var notes = DoseDicomFill.NotesText(values);
        if (notes.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(Notes)) { Notes = notes; filled.Add("notes (exam and patient)"); }
            else if (!Notes.Contains(notes, StringComparison.Ordinal)) kept.Add("notes");
        }

        return DoseDicomFill.Summary(filled, kept, values.DoseReportWithoutDose);
    }

    private static void FillText(string? now, string? fromDicom, Action<string> set, string name, List<string> filled, List<string> kept)
    {
        if (string.IsNullOrWhiteSpace(fromDicom)) return;
        if (string.IsNullOrWhiteSpace(now)) { set(fromDicom.Trim()); filled.Add(name); }
        else if (!string.Equals(now.Trim(), fromDicom.Trim(), StringComparison.OrdinalIgnoreCase)) kept.Add(name);
    }
}
