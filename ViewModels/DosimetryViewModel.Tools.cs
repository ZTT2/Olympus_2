using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Dose Reports tools: Compare Reports (DOS.13), Export List (DOS.09), the fetal dose letter (DOS.01), and the detail pane's
/// radiography reference line (DOS.14) and skin dose map (DOS.03).
/// </summary>
public partial class DosimetryViewModel
{
    private void OnSelectedChangedForTools(DoseReportDisplay? value)
    {
        CompareCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCompare));
        OnPropertyChanged(nameof(SelectedIsFetal));
        OnPropertyChanged(nameof(SelectedReferenceText));
        OnPropertyChanged(nameof(HasSelectedReference));
        OnPropertyChanged(nameof(SelectedSkinDoseMap));
        OnPropertyChanged(nameof(HasSelectedSkinDoseMap));
        IsLetterOpen = false;
    }

    // ------------------------------------------------------------------ Compare Reports (DOS.13)

    /// <summary>The report marked with Mark for Compare; Compare shows it beside the selected one.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCompareMark), nameof(CompareMarkText), nameof(CanCompare))]
    [NotifyCanExecuteChangedFor(nameof(CompareCommand))]
    private DoseReportDisplay? _compareMark;

    public bool HasCompareMark => CompareMark is not null;

    public string CompareMarkText => CompareMark is { } m ? $"Marked for compare: {m.Title}" : string.Empty;

    public bool CanCompare => CompareMark is not null && Selected is not null && !ReferenceEquals(CompareMark, Selected);

    [RelayCommand]
    private void MarkForCompare(DoseReportDisplay? report)
    {
        CompareMark = report ?? Selected;
        if (CompareMark is not null) NotifyUser("Dosimetry", "Marked for compare. Select another report, then Compare.");
    }

    [RelayCommand]
    private void ClearCompareMark() => CompareMark = null;

    [RelayCommand(CanExecute = nameof(CanCompare))]
    private void Compare()
    {
        if (CompareMark is not { } first || Selected is not { } second || ReferenceEquals(first, second)) return;
        Dialog.CreateDialog(new DoseCompareViewModel(Dialog, new[] { first, second })).Dismissible().Show();
    }

    // ------------------------------------------------------------------ Export List (DOS.09)

    public static readonly string[] ListCsvHeaders =
        { "Exam date", "Exam type", "Site", "MRN (last 4)", "Level quantity", "Value", "Unit", "Level", "Notified" };

    /// <summary>The shown reports as CSV rows (pure): no patient name, the MRN's last four characters only.</summary>
    public static IReadOnlyList<string?[]> ListCsvRows(IEnumerable<DoseReportDisplay> rows) => rows.Select(r =>
    {
        var mrn = r.Report.PatientMrn.Trim();
        return new string?[]
        {
            r.ExamDateText, r.Report.ExamType, r.SiteName, mrn.Length <= 4 ? mrn : mrn[^4..], r.Level?.Quantity.Name,
            r.Level?.Value?.ToString("0.###", CultureInfo.InvariantCulture), r.Level?.Quantity.Unit, LevelWord(r.Level), r.NotifiedText.NullIfBlank()
        };
    }).ToList();

    /// <summary>Export List…: the reports the filters show, as a CSV (the same columns whatever the view).</summary>
    [RelayCommand]
    private async Task ExportList(Control? anchor)
    {
        var rows = Items.Where(r => _shown.Contains(r)).OrderByDescending(r => r.Report.ExamDate).ToList();
        if (rows.Count == 0)
        {
            NotifyUser("Export", "No dose reports are shown to export. Clear the filters first.", success: false);
            return;
        }

        await TryAsync("Export", async () =>
        {
            var csv = CsvWriter.Build(ListCsvHeaders, ListCsvRows(rows));
            var saved = await ExportService.SaveAsync(anchor, "Export Dose Reports", $"Dose reports {DateTime.Today.ToIsoDay()}.csv", ExportService.CsvFile,
                () => Task.Run(() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray()));
            if (saved is not null) NotifyUser("Export", $"Saved {saved}");
        }, failure: "Could not export the dose reports.");
    }

    // ------------------------------------------------------------------ Fetal dose letter (DOS.01)

    public bool SelectedIsFetal => Selected?.Report.ExamType == DoseReport.Fetal && FetalDoseLetters.DoseOf(Selected.Report) is not null;

    public IReadOnlyList<string> LetterAudiences => FetalDoseLetters.Audiences;

    [ObservableProperty] private bool _isLetterOpen;

    [ObservableProperty] private string _letterAudience = FetalDoseLetters.Physician;

    [ObservableProperty] private string? _letterSubject;

    [ObservableProperty] private string? _letterText;

    partial void OnLetterAudienceChanged(string value) => FillLetter();

    /// <summary>Fetal Dose Letter: opens the letter sheet, filled for the audience chosen.</summary>
    [RelayCommand]
    private void OpenLetter()
    {
        if (!SelectedIsFetal) return;
        FillLetter();
        LetterRequestId = Selected?.Report.Id is { } id ? FetalDoseRequests.RequestOfReport(id) : null;
        IsLetterOpen = true;
    }

    /// <summary>The open fetal dose request this report was opened from (B3.08): Send to the Site shows.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLetterRequest))]
    private int? _letterRequestId;

    public bool HasLetterRequest => LetterRequestId is not null;

    /// <summary>Send to the Site (B3.08): the letter as edited here, as a PDF into the request of the person who asked; the request is answered.</summary>
    [RelayCommand]
    private void SendLetterToSite()
    {
        if (CurrentLetter is not { } letter || Selected is not { } s || LetterRequestId is not { } requestId || GlobalConfig.currentUser is not { } actor
            || ClientRequests.Get(requestId) is not { } request) return;
        if (FetalDoseAnswers.Send(new SiteReportHost(Dialog, Try, NotifyUser, () => { }), request, s.Report, letter, actor)) LetterRequestId = null;
    }

    [RelayCommand]
    private void CloseLetter() => IsLetterOpen = false;

    private void FillLetter()
    {
        if (Selected is not { } s || FetalDoseLetters.Draft(s.Report, s.SiteName, LetterAudience) is not { } draft) return;
        LetterSubject = draft.Subject;
        LetterText = draft.Body;
    }

    private LetterDraft? CurrentLetter => Selected is { } s && FetalDoseLetters.Draft(s.Report, s.SiteName, LetterAudience) is { } d
        ? d with { Subject = LetterSubject ?? d.Subject, Body = LetterText ?? d.Body }
        : null;

    [RelayCommand]
    private async Task CopyLetter(Control? anchor)
    {
        if (CurrentLetter is not { } letter) return;
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null)
        {
            NotifyUser("Dosimetry", "Could not reach the clipboard.", success: false);
            return;
        }

        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, LetterDrafts.CopyText(letter));
        NotifyUser("Dosimetry", "Letter copied");
    }

    [RelayCommand]
    private async Task SaveLetterPdf(Control? anchor)
    {
        if (CurrentLetter is not { } letter || Selected is not { } s) return;
        await TryAsync("Dosimetry", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save Fetal Dose Letter",
                LetterDrafts.FileName("Fetal dose letter", DateTime.Today, LetterAudience, s.ExamDateText), ExportService.PdfFile,
                () => Task.Run(() => LetterDrafts.Pdf(letter, DateTime.Today, PracticeBrandManager.LoadLetterhead())));
            if (saved is not null) NotifyUser("Dosimetry", $"Saved {saved}");
        }, failure: "Could not save the letter.");
    }

    // ------------------------------------------------------------------ Reference line (DOS.14) and skin dose map (DOS.03)

    /// <summary>Draw the radiograph projections' typical values on the Levels chart (DOS.14); on by default.</summary>
    [ObservableProperty] private bool _showReferenceLines = true;

    partial void OnShowReferenceLinesChanged(bool value) => BuildChart(_shown);

    public string ReferenceSource => RadiographyReferenceLevels.Source;

    public string? SelectedReferenceText => Selected?.ReferenceText;
    public bool HasSelectedReference => SelectedReferenceText is not null;
    public SkinDoseMap? SelectedSkinDoseMap => Selected?.SkinDoseMap;
    public bool HasSelectedSkinDoseMap => SelectedSkinDoseMap is not null;

    // ------------------------------------------------------------------ Year Summary PDF (DOS.10)

    /// <summary>The years the scope's reports cover, newest first (this year always).</summary>
    public IReadOnlyList<int> SummaryYears => Items.Select(i => i.Report.ExamDate.Year).Append(DateTime.Today.Year).Distinct().OrderByDescending(y => y).ToList();

    [ObservableProperty] private int _summaryYear = DateTime.Today.Year;

    /// <summary>The summary is of one site: the scope must be a site.</summary>
    public bool CanYearSummary => SelectedSite is not null;

    /// <summary>Schedule This Report… in the Year Summary flyout: the year summary of the chosen site, emailed on a schedule (no patient data in it).</summary>
    [RelayCommand]
    private void ScheduleYearSummary()
    {
        if (SelectedSite is not { } site)
        {
            NotifyUser("Dosimetry", "Choose a site first: the summary is of one site.", success: false);
            return;
        }

        if (ScheduleExportViewModel.OpenForReport(Dialog, Models.ExportSource.DoseYearSummary, site.SiteID, site.Name) is { } problem) NotifyUser("Dosimetry", problem, success: false);
    }

    /// <summary>Year Summary PDF…: the site's reports of the year chosen, per exam type: count, median level quantity, above a level, notified.</summary>
    [RelayCommand]
    private async Task SaveYearSummary(Control? anchor)
    {
        if (SelectedSite is not { } site)
        {
            NotifyUser("Dosimetry", "Choose a site first: the summary is of one site.", success: false);
            return;
        }

        var summary = DoseYearSummaryService.Build(site.Name ?? "Site", SummaryYear, Items.Where(i => i.Report.SiteId == site.SiteID));
        await TryAsync("Dosimetry", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save Year Summary", DoseYearSummaryService.FileName(summary), ExportService.PdfFile,
                () => Task.Run(() => DoseYearSummaryService.GeneratePdf(summary, PracticeBrandManager.LoadLetterhead())));
            if (saved is not null) NotifyUser("Dosimetry", $"Saved {saved}");
        }, failure: "Could not save the year summary.");
    }
}