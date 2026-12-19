using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Import;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Reject Analysis… on a site's ⋯ menu (B3.23, b2 #14): open a DR reject log (CSV), match its columns (shared block #17), and see the
/// reject rate against the TG-151 range with the breakdowns by reason, body part, technologist and room; Save Report makes the PDF.
/// Nothing is stored: the log stays on the computer it came from.
/// </summary>
public sealed partial class RejectAnalysisViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private CsvTable? _table;

    public RejectAnalysisViewModel(DialogManager? dialog, string siteName)
    {
        _dialog = dialog;
        SiteName = siteName;
    }

    public string SiteName { get; }
    public string Lead => FileName is null ? $"{SiteName} · open the reject log exported from the DR system" : $"{SiteName} · {FileName}";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Lead))] private string? _fileName;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasColumns))] private ObservableCollection<CsvColumnRow> _columns = [];
    public bool HasColumns => Columns.Count > 0;

    /// <summary>Images taken in the period, for a log that lists only the rejects (blank: the log lists every image).</summary>
    [ObservableProperty] private string? _takenText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))] private string? _problem;
    public bool HasProblem => Problem is not null;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSummary))] [NotifyCanExecuteChangedFor(nameof(SaveReportCommand))]
    private RejectSummary? _summary;
    public bool HasSummary => Summary is not null;

    [ObservableProperty] private string? _warnings;

    partial void OnTakenTextChanged(string? value) => Analyse();

    [RelayCommand]
    private async Task ChooseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a reject log (CSV exported by the DR system)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        string? text = null;
        if (await AttemptAsync(async () => text = await File.ReadAllTextAsync(path), "Could not read the file.") is { } problem) Problem = problem;
        else Load(text!, Path.GetFileName(path));
    }

    /// <summary>Reads the log's text, guesses its columns and analyses it (tests call it directly).</summary>
    internal void Load(string text, string fileName)
    {
        foreach (var row in Columns) row.PropertyChanged -= OnColumnChanged;
        FileName = fileName;
        _table = CsvReader.Read(text);
        var guess = CsvMapping.Guess(_table.Headers, RejectLogField.All, RejectLogField.Ignore);
        Columns = CsvColumnRow.For(_table, RejectLogField.All, guess);
        foreach (var row in Columns) row.PropertyChanged += OnColumnChanged;
        Analyse();
    }

    private void OnColumnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CsvColumnRow.Field)) Analyse();
    }

    private void Analyse()
    {
        Summary = null;
        Warnings = null;
        if (_table is null) return;
        Problem = null;
        var mapping = Columns.Select(c => (RejectLogField)c.Field).ToList();
        int? taken = null;
        if (!string.IsNullOrWhiteSpace(TakenText))
        {
            if (!int.TryParse(TakenText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) || n <= 0)
            {
                Problem = "Images taken must be a whole number above 0.";
                return;
            }
            taken = n;
        }
        if (_table.Rows.Count == 0) Problem = "The file has no rows below its header.";
        else if (CsvMapping.ChosenTwiceProblem(mapping) is { } twice) Problem = twice;
        else if (!mapping.Contains(RejectLogField.Status) && !mapping.Contains(RejectLogField.Reason))
            Problem = "Choose the column that says whether each image was rejected, or the reject reason column.";
        else
        {
            var (images, warnings) = RejectAnalysis.Read(_table, mapping);
            if (taken is { } t && t < images.Count(i => i.Rejected))
            {
                Problem = "Images taken is less than the number of rejects in the log.";
                return;
            }
            if (taken is null && images.Count > 0 && images.All(i => i.Rejected))
            {
                // a rejects-only log: a rate needs the number of images taken, which the log cannot give
                Problem = $"Every row of the log is a reject ({images.Count}). Type the number of images taken in the period to get the reject rate.";
                return;
            }
            Problem = images.Count == 0 ? "No row could be read." : null;
            if (images.Count > 0) Summary = RejectAnalysis.Analyse(images, taken);
            Warnings = warnings.Count == 0 ? null : string.Join(Environment.NewLine, warnings);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSummary))]
    private async Task SaveReport()
    {
        if (Summary is not { } summary) return;
        Problem = await AttemptAsync(() => ExportService.SaveAsync(null, "Save the reject analysis", RejectAnalysisPdf.FileName(SiteName, DateTime.Today),
            ExportService.PdfFile, () => Task.Run(() => RejectAnalysisPdf.GeneratePdf(SiteName, FileName ?? "reject log", summary))), "Could not save the report.");
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = false });
}
