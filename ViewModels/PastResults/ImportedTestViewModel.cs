using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>A line of the facts over an imported test's results.</summary>
public sealed record ImportedTestFact(string Label, string Value);

/// <summary>A result of an imported test as the source gives it.</summary>
public sealed record ImportedTestResult(string Test, string Result, string Limits, string Status, string? Note)
{
    public bool IsPassed => Status == TestStatus.Pass;
    public bool IsFailed => Status == TestStatus.Fail;
    public bool HasNote => Note is not null;
}

/// <summary>
/// An imported test (Q37), read only: who imported it and when, the physicist and the date as the source gives them, and the results.
/// It can't be changed, signed or retested; Export PDF makes the "Imported past results" PDF (<see cref="ImportedTestReport"/>).
/// </summary>
public sealed partial class ImportedTestViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Sites _site;
    private readonly Units _unit;
    private readonly TestSession _session;

    public ImportedTestViewModel(DialogManager dialog, Sites site, Units unit, TestSession session)
    {
        _dialog = dialog;
        _site = site;
        _unit = unit;
        _session = session;
        Facts = ImportedTestReport.Facts(session).Select(f => new ImportedTestFact(f.Label, f.Value)).ToList();
        Results = session.Results.Select(r => new ImportedTestResult(r.TestName, ImportedTestReport.ResultText(r), ImportedTestReport.LimitText(r), r.Status, r.Notes.NullIfBlank())).ToList();
    }

    public string Lead => $"{Units.LabelWithSerial(_unit)} · {_session.TestType} · {_session.TestDate.ToIsoDay()}";

    public string ImportedText => $"{_session.ImportedText}. {ImportedTestReport.NotDoneHere}";

    public IReadOnlyList<ImportedTestFact> Facts { get; }

    public IReadOnlyList<ImportedTestResult> Results { get; }

    [ObservableProperty] private string? _message;

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await ExportService.SaveAsync(anchor, "Export imported past results", TestReportService.DefaultFileName(_site, _unit, _session),
            ExportService.PdfFile, () => TestReportService.GeneratePdfAsync(_site, _unit, _session, new(), default)), "Could not export the results.");
        if (Message is null && saved is not null) Message = $"Saved to {saved}";
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });
}
