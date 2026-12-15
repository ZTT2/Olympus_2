using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.PastResults;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels.PastResults;

/// <summary>A provider's report as it was read: its facts, the units of Olympus, and what checks its lines.</summary>
public sealed record ProviderReportDraft(string FileName, byte[] Data, ProviderReport Report, string? LimitNotice, string? EarlierNotice, IReadOnlyList<PastUnit> Units, PastResultPlanner Planner);

/// <summary>Reads the picked or dropped report; asks for a file when none is given. Null when nothing was chosen.</summary>
public delegate Task<ProviderReportDraft?> ReadProviderReport(Control? anchor, IStorageFile? dropped);

/// <summary>
/// Import Provider Report (Q38): choose or drop the PDF of the company that tested a unit before; its units, test dates and results
/// become a draft history in which each line is Matched or Check. The person corrects and confirms, and the confirmed lines then go
/// through the same preview and import as a spreadsheet (Q37), with the PDF kept. Nothing is stored before Import.
/// </summary>
public sealed partial class ImportProviderReportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ReadProviderReport _read;
    private readonly Func<PastResultPlan, PastResultSource, int> _import;
    private ProviderReportDraft? _draft;
    private int _lastNumber;
    private bool _askedDiscard;

    public ImportProviderReportViewModel(DialogManager dialog, ReadProviderReport read, Func<PastResultPlan, PastResultSource, int> import)
    {
        _dialog = dialog;
        _read = read;
        _import = import;
    }

    private enum Step
    {
        Choose,
        Review,
        Preview
    }

    private Step _step;

    private void GoTo(Step step)
    {
        _step = step;
        ValidationMessage = null;
        foreach (var name in new[] { nameof(IsChoose), nameof(IsReview), nameof(IsPreview), nameof(PrimaryText), nameof(CanGoOn), nameof(Lead), nameof(FooterText) }) OnPropertyChanged(name);
    }

    public bool IsChoose => _step == Step.Choose;
    public bool IsReview => _step == Step.Review;
    public bool IsPreview => _step == Step.Preview;

    public string PrimaryText => IsPreview ? Preview!.ImportText : "Preview";

    /// <summary>What went wrong, or what Import waits for.</summary>
    public string? FooterText => ValidationMessage ?? (IsPreview ? Preview!.WaitingText : null);

    public bool CanGoOn => !IsBusy && (IsReview || (IsPreview && Preview is { CanImport: true }));

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanGoOn))] private bool _isBusy;

    public string Lead => _draft is { } d ? $"{d.FileName} · {d.Report.Pages.Plural("page")} · {Sections.Count.Plural("test day", "test days")}" : "The PDF report of the company that tested the unit before";

    /// <summary>What to know about the file: imported before, pages without text, too long.</summary>
    public string? Notice => _draft is { } d
        ? string.Join(" ", new[] { d.EarlierNotice, d.Report.NoTextNotice, d.LimitNotice, d.Report.MoreText ? "The report has more text than one import reads. Compare its last pages." : null }.Where(t => t is not null)).NullIfBlank()
        : null;

    [ObservableProperty] private string _company = string.Empty;

    public ObservableCollection<ReportSectionRow> Sections { get; } = new();

    public bool HasSections => Sections.Count > 1;

    [ObservableProperty] private ReportSectionRow? _selectedSection;

    /// <summary>"12 of 40 lines confirmed. The others stay out of Olympus."</summary>
    public string ConfirmedText
    {
        get
        {
            var all = Sections.Sum(s => s.Lines.Count);
            var confirmed = Sections.Sum(s => s.Lines.Count(l => l.IsConfirmed));
            return all == 0 ? "No result lines were found. Add them by hand, or type them into a spreadsheet and use Import Past Results."
                : $"{confirmed} of {all.Plural("line")} confirmed. A line that is not confirmed stays out of Olympus.";
        }
    }

    [ObservableProperty] private PastResultPreviewViewModel? _preview;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>"42 results imported in 3 tests"; null until Import ran.</summary>
    public string? ResultText { get; private set; }

    /// <summary>Choose File… of the first step.</summary>
    [RelayCommand]
    private Task ChooseFile(Control? anchor) => Open(anchor, null);

    /// <summary>Opens the report; a dropped file comes from the view.</summary>
    public async Task Open(Control? anchor, IStorageFile? dropped)
    {
        if (IsBusy || !IsChoose) return;
        IsBusy = true;
        ProviderReportDraft? draft = null;
        ValidationMessage = await AttemptAsync(async () => draft = await _read(anchor, dropped), "Could not read the report.");
        if (draft is not null) ValidationMessage = Attempt(() => Show(draft), "Could not read the units and suites to compare with.");
        IsBusy = false;
    }

    private void Show(ProviderReportDraft draft)
    {
        var sections = draft.Report.Sections.Select(s => new ReportSectionRow(s, draft.Units, draft.Planner.SuiteOf, () => ++_lastNumber, Changed)).ToList();
        _draft = draft;
        _lastNumber = draft.Report.Sections.SelectMany(s => s.Body).Select(l => l.Number).DefaultIfEmpty().Max();
        Company = draft.Report.Company ?? string.Empty;
        Sections.Clear();
        foreach (var section in sections) Sections.Add(section);
        SelectedSection = Sections.FirstOrDefault();
        var preview = new PastResultPreviewViewModel(draft.Planner, "Line");
        preview.PropertyChanged += (_, _) =>
        {
            foreach (var name in new[] { nameof(CanGoOn), nameof(PrimaryText), nameof(FooterText) }) OnPropertyChanged(name);
        };
        Preview = preview;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(HasSections));
        OnPropertyChanged(nameof(ConfirmedText));
        GoTo(Step.Review);
    }

    private void Changed()
    {
        _askedDiscard = false;
        ValidationMessage = null;
        OnPropertyChanged(nameof(ConfirmedText));
    }

    /// <summary>Preview in the Review step, Import in the Preview step.</summary>
    [RelayCommand]
    private async Task Next()
    {
        ValidationMessage = null;
        if (!CanGoOn || _draft is not { } draft || Preview is not { } preview) return;
        if (IsReview)
        {
            var chosen = Sections.Where(s => s.Lines.Any(l => l.IsConfirmed)).ToList();
            if (chosen.Count == 0)
            {
                ValidationMessage = "Confirm the lines to import first.";
                return;
            }

            if (chosen.FirstOrDefault(s => !s.IsConfirmed) is { } open)
            {
                SelectedSection = open;
                ValidationMessage = $"Confirm the unit and the test date of {open.Title} first.";
                return;
            }

            GoTo(Step.Preview);
            await preview.Show(chosen.SelectMany(s => s.Lines.Where(l => l.IsConfirmed).Select(l => l.ToLine(s))).ToList());
            return;
        }

        if (preview.Plan is not { } plan) return;

        if (Attempt(() => _import(plan, new PastResultSource(PastResultSource.Report, draft.FileName, draft.Data, Company.NullIfBlank())), "Could not import. Nothing was added.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        ResultText = $"{plan.Ready.Plural("result")} imported in {plan.Sessions.Count.Plural("test")}";
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Back to the draft history; the corrections and confirmations stay.</summary>
    [RelayCommand]
    private void Back() => GoTo(Step.Review);

    /// <summary>Closes at once while nothing is confirmed; otherwise the first Cancel says what would be lost.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (!_askedDiscard && Sections.Sum(s => s.Lines.Count(l => l.IsConfirmed)) is > 0 and var confirmed)
        {
            _askedDiscard = true;
            ValidationMessage = $"{confirmed.Plural("confirmed line")} {confirmed.PluralWord("is", "are")} not imported yet. Choose Cancel again to discard them.";
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = false });
    }
}
