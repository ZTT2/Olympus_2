using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An attached report of the unit in the Hand Over Unit History dialog; the person chooses whether it goes in.</summary>
public sealed partial class HandoverReportRow(UnitReport report, Action changed) : ObservableObject
{
    public UnitReport Report { get; } = report;

    public string Title => Report.Title.TextOr("Report");

    public string Detail => string.Join(" · ", new[] { Report.ReportType, Report.ReportDate?.ToIsoDay(), Report.FileType, Report.FileMissing ? "not on this computer" : null }
        .Where(t => !string.IsNullOrWhiteSpace(t)));

    public bool CanInclude => !Report.FileMissing;

    /// <summary>Off at first: Olympus can't see prices, notes or patient data inside a file.</summary>
    [ObservableProperty] private bool _isIncluded;

    partial void OnIsIncludedChanged(bool value) => changed();
}

/// <summary>
/// Hand Over Unit History… (Q99): says what the ZIP holds and what is left out, lets the person choose the attached reports, asks where
/// to save and builds the file, showing its progress. Physicists and administrators only.
/// </summary>
public sealed partial class UnitHandoverViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly UnitHandoverSources _sources;
    private CancellationTokenSource? _cancel;

    public UnitHandoverViewModel(DialogManager dialog, UnitHandoverSources sources)
    {
        _dialog = dialog;
        _sources = sources;
        AttachedReports = sources.AttachedReports.Select(r => new HandoverReportRow(r, () => OnPropertyChanged(nameof(AttachedText)))).ToList();
        var tests = UnitHandover.TestsOf(sources);
        var imported = tests.Count(t => t.IsImported);
        Contents = new[]
        {
            $"{tests.Count.Plural("test")} with every result{(imported > 0 ? $" ({imported} imported, marked)" : string.Empty)}",
            $"{tests.Count(t => t.IsSigned || t.IsImported).Plural("test report")} as PDF (client copies)",
            $"{sources.FollowUps.Count.Plural("follow-up")} with the dates each was opened and closed",
            sources.ServiceCalls.Count.Plural("service call"),
            $"A list of {sources.Images.Count.Plural("test image series", "test image series")}",
            "A contents page"
        };
    }

    public string Lead => $"One ZIP file of {Units.LabelWithSerial(_sources.Unit)} for the company that takes it over.";

    public IReadOnlyList<string> Contents { get; }

    public IReadOnlyList<string> LeftOut => UnitHandover.LeftOut(IncludeResolutions);

    public IReadOnlyList<HandoverReportRow> AttachedReports { get; }

    /// <summary>"How each follow-up was closed (free text)": off at first, because people write names and prices there.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LeftOut))] private bool _includeResolutions;

    public bool HasAttachedReports => AttachedReports.Count > 0;

    public string AttachedText => $"{AttachedReports.Count(r => r.IsIncluded)} of {AttachedReports.Count.Plural("attached report")} chosen. "
                                  + "They go in as they are: look in each for prices, internal notes and patient data first.";

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveCommand))] [NotifyPropertyChangedFor(nameof(CanChoose))]
    private bool _isBusy;

    public bool CanChoose => !IsBusy;

    /// <summary>What is being made ("Making 3 of 9: …"); empty when idle.</summary>
    [ObservableProperty] private string? _progressText;

    [ObservableProperty] private string? _message;

    /// <summary>The toast after saving; null until it is.</summary>
    public string? ResultText { get; private set; }

    /// <summary>Test seam: shows the save dialog and writes what the last argument makes (<see cref="ExportService.SaveAsync"/>).</summary>
    internal Func<string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>>? SaveFile { get; set; }

    /// <summary>Test seam: how the larger files are made.</summary>
    internal IUnitHandoverContent Content { get; set; } = new UnitHandoverContent();

    private bool CanSave() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        Message = null;
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser))
        {
            Message = "Only physicists and administrators can hand over a unit's history.";
            return;
        }

        IsBusy = true;
        _cancel = new CancellationTokenSource();
        var ct = _cancel.Token;
        var leftOut = 0;
        string? saved = null;
        var save = SaveFile ?? ((title, name, type, produce) =>
            ExportService.SaveAsync(null, title, name, type, produce, ExportContext.For(_sources.Site, _sources.Unit, type: "Unit history")));
        var error = await AttemptAsync(async () =>
        {
            try
            {
                saved = await save("Save unit history", UnitHandover.DefaultFileName(_sources.Site, _sources.Unit), SiteAnnualExportViewModel.ZipFile, async () =>
                {
                    var attached = AttachedReports.Where(r => r.IsIncluded).Select(r => r.Report).ToList();
                    var sources = _sources with { WithResolutions = IncludeResolutions };
                    var (zip, files) = await UnitHandover.BuildAsync(sources, UnitHandover.Plan(sources, attached, Content), attached,
                        new Progress<string>(text => ProgressText = text), ct);
                    leftOut = files.Count(f => f.Problem is not null);
                    return zip;
                });
            }
            catch (OperationCanceledException)
            {
                saved = null;
            }
        }, "Could not make the unit's history.");
        IsBusy = false;
        ProgressText = null;
        if (error is not null)
        {
            Message = error;
            return;
        }

        if (saved is null || ct.IsCancellationRequested) return;
        ResultText = leftOut == 0 ? $"Saved {saved}"
            : $"Saved {saved}. {leftOut.Plural("file")} could not be made: the contents page lists {leftOut.PluralWord("it", "them")}.";
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancel?.Cancel();
        _dialog.Close(this);
    }

    /// <summary>Opens the dialog for a unit's read history; <paramref name="notify"/> gets the toast once it is saved.</summary>
    public static void Show(DialogManager dialog, UnitHandoverSources sources, Action<string, string> notify)
    {
        UnitTabDialogs.Ensure<UnitHandoverView, UnitHandoverViewModel>(dialog);
        dialog.CreateDialog(new UnitHandoverViewModel(dialog, sources)).WithSuccessCallback(closed =>
        {
            if (closed.ResultText is { } text) notify("Unit History", text);
        }).Show();
    }
}
