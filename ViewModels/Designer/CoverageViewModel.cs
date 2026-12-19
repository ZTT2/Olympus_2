using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A test suite on the Coverage tab's suite picker.</summary>
public sealed record CoverageSuiteChoice(TestSuite Suite)
{
    public override string ToString() => Suite.Name == Suite.Modality ? Suite.Name : $"{Suite.Name} ({Suite.Modality})";
}

/// <summary>A requirement set on the Coverage tab's picker: "ACR CT annual physicist survey · CT".</summary>
public sealed record CoverageSetChoice(RequirementSet Set)
{
    public override string ToString() => $"{Set.Name} · {Set.Modality ?? "Test library only"}";
}

/// <summary>One row of the coverage matrix as the list shows it: the requirement, its state pill and the mapped tests.</summary>
public sealed record CoverageRowItem(CoverageRow Row)
{
    public string Name => Row.Requirement.Name;
    public string Group => Row.Requirement.Group;
    public string Detail => $"{Row.Requirement.Frequency} · {Row.Requirement.Tolerance}";
    public string Reference => Row.Requirement.Reference;
    public string StateText => Row.StateText;
    public string TestsText => Row.TestsText;

    /// <summary>The pill tone: Ok when covered, Warn when partly, Bad when missing.</summary>
    public string Tone => Row.State switch
    {
        CoverageState.Covered => StatusBadgeCell.Ok,
        CoverageState.Partly => StatusBadgeCell.Warn,
        _ => StatusBadgeCell.Bad
    };
}

/// <summary>
/// The Coverage tab of the Test Suites page (SUI.04, SUI.19): a requirement set of the built-in dataset against a test suite (its draft, else
/// its newest published version), as rows that are covered, partly covered or missing; mapping a test to the selected requirement (by hand or
/// from the suggestions) in the suite's draft; PDF and CSV export; the dataset's draft or verified state; and the starter packs, which write a
/// set's tests into the modality suite's draft or the test library. It takes the open draft through a delegate (D52): an edit to the draft
/// open in the designer goes into its working copy, so undo and autosave cover it.
/// </summary>
public sealed partial class CoverageViewModel : ViewModelBase
{
    private readonly Func<SuiteDraftViewModel?> _openDraft;

    /// <summary>Draft Suite From Standard (B4.15).</summary>
    public StandardDraftViewModel Standard { get; }
    private SuiteDefinition _definition = new();
    private int? _draftVersionId;
    private Action? _confirmAction;

    /// <summary>Creates the tab over the built-in dataset; <paramref name="openDraft"/> returns the draft open in the designer, if any.</summary>
    public CoverageViewModel(Func<SuiteDraftViewModel?> openDraft) : this(openDraft, RequirementDataset.Current)
    {
    }

    public CoverageViewModel(Func<SuiteDraftViewModel?> openDraft, RequirementDataset dataset)
    {
        _openDraft = openDraft;
        Standard = new StandardDraftViewModel(openDraft);
        Dataset = dataset;
        SetOptions = dataset.Sets.OrderBy(s => s.Modality ?? "~", StringComparer.Ordinal).ThenBy(s => s.Name, StringComparer.CurrentCulture)
            .Select(s => new CoverageSetChoice(s)).ToList();
        ReadVerification();
        _selectedSet = SetOptions.FirstOrDefault();
    }

    public RequirementDataset Dataset { get; }

    public IReadOnlyList<CoverageSetChoice> SetOptions { get; }

    public BulkObservableCollection<CoverageSuiteChoice> Suites { get; } = new();
    public BulkObservableCollection<CoverageRowItem> Rows { get; } = new();
    public BulkObservableCollection<SuiteTest> MappedTests { get; } = new();
    public BulkObservableCollection<CoverageSuggestion> Suggestions { get; } = new();
    public BulkObservableCollection<SuiteTest> TestOptions { get; } = new();

    [ObservableProperty, NotifyPropertyChangedFor(nameof(SourceText), nameof(SourceUrl), nameof(CanInstallAsDraft), nameof(PackText))]
    private CoverageSetChoice? _selectedSet;

    [ObservableProperty] private CoverageSuiteChoice? _selectedSuite;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))] private CoverageRowItem? _selectedRow;

    [ObservableProperty] private SuiteTest? _testToMap;

    /// <summary>"Draft (open in the designer)", "Draft", "Published v3" or "No version yet".</summary>
    [ObservableProperty] private string _versionText = string.Empty;

    [ObservableProperty] private string _summaryText = string.Empty;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDraftDataset))] private bool _isVerified;

    [ObservableProperty] private string _verificationText = string.Empty;

    /// <summary>The last result or problem, shown under the header.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasMessage))] private string? _message;

    /// <summary>The question of a starter pack install, while it waits for Install or Cancel.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasConfirmation))] private string? _confirmation;

    public bool HasSelection => SelectedRow is not null;
    public bool HasMessage => !string.IsNullOrEmpty(Message);
    public bool HasConfirmation => Confirmation is not null;
    public bool IsDraftDataset => !IsVerified;
    public bool HasSuggestions => Suggestions.Count > 0;
    public bool HasMappedTests => MappedTests.Count > 0;

    /// <summary>"ACR Computed Tomography Quality Control Manual, 2017 edition (American College of Radiology)".</summary>
    public string SourceText => Source is { } s ? $"{s.Title}, {s.Edition} ({s.Publisher})" + (SelectedSet?.Set.Note is { } n ? " · " + n : string.Empty) : string.Empty;

    public string SourceUrl => Source?.Url ?? string.Empty;

    /// <summary>True when the set has an Olympus modality, so its pack can go into that suite's draft.</summary>
    public bool CanInstallAsDraft => SelectedSet?.Set.Modality is not null;

    /// <summary>What a starter pack of the selected set adds.</summary>
    public string PackText => SelectedSet is { } c
        ? $"Starter pack: {Dataset.In(c.Set.Id).Count.Plural("test")} with names, frequencies, tolerances and sources filled in. Review them before publishing."
        : string.Empty;

    private RequirementSource? Source => SelectedSet is { } c ? Dataset.Source(c.Set.SourceId) : null;

    /// <summary>The selected set's version of the dataset verification, read from the synced setting.</summary>
    private void ReadVerification()
    {
        var state = RequirementVerification.Read();
        IsVerified = RequirementVerification.IsVerified(Dataset, state);
        VerificationText = RequirementVerification.Text(Dataset, state);
    }

    /// <summary>Reloads the suites, the verification and the matrix.</summary>
    [RelayCommand]
    public Task Refresh() => Loading.Run("the test suites",
        () => (Suites: SuiteManager.GetSuites(), Verification: RequirementVerification.Read()),
        loaded =>
        {
            IsVerified = RequirementVerification.IsVerified(Dataset, loaded.Verification);
            VerificationText = RequirementVerification.Text(Dataset, loaded.Verification);
            var keep = SelectedSuite?.Suite.Id;
            Suites.ReplaceAll(loaded.Suites.Select(s => new CoverageSuiteChoice(s)));
            SelectedSuite = Suites.FirstOrDefault(s => s.Suite.Id == keep) ?? SuiteForSet();
            Rebuild();
        });

    partial void OnSelectedSetChanged(CoverageSetChoice? value)
    {
        Confirmation = null;
        var fitting = SuiteForSet();
        if (fitting is not null && fitting != SelectedSuite) SelectedSuite = fitting;
        else Rebuild();
    }

    partial void OnSelectedSuiteChanged(CoverageSuiteChoice? value) => Rebuild();

    partial void OnSelectedRowChanged(CoverageRowItem? value) => RebuildSelection();

    private CoverageSuiteChoice? SuiteForSet() =>
        SelectedSet?.Set.Modality is { } m ? Suites.FirstOrDefault(s => Modalities.Is(s.Suite.Modality, m)) ?? SelectedSuite : SelectedSuite;

    /// <summary>Reads the suite's definition (the open draft as edited, the stored draft, or the newest published version) and rebuilds the rows.</summary>
    public void Rebuild()
    {
        var keep = SelectedRow?.Row.Requirement.Id;
        _definition = new SuiteDefinition();
        _draftVersionId = null;
        VersionText = "No test suite selected";
        if (SelectedSuite is { } choice)
        {
            var error = Attempt(() =>
            {
                var draft = SuiteManager.GetDraft(choice.Suite.Id);
                if (draft is not null && _openDraft() is { } open && open.VersionId == draft.Id)
                {
                    _definition = open.Definition;
                    _draftVersionId = draft.Id;
                    VersionText = "Draft (open in the designer)";
                }
                else if (draft is not null)
                {
                    _definition = SuiteDefinition.FromJson(draft.Definition);
                    _draftVersionId = draft.Id;
                    VersionText = "Draft";
                }
                else if (SuiteManager.GetLatestPublished(choice.Suite.Id) is { } published)
                {
                    _definition = SuiteDefinition.FromJson(published.Definition);
                    VersionText = $"Published v{published.VersionNumber}";
                }
                else VersionText = "No version yet";
            }, "The test suite could not be read.");
            if (error is not null) Message = error;
        }
        var rows = SelectedSet is { } set ? SuiteCoverage.Build(_definition, Dataset.In(set.Set.Id)) : [];
        Rows.ReplaceAll(rows.Select(r => new CoverageRowItem(r)));
        SummaryText = SuiteCoverage.Summarise(rows).Text;
        TestOptions.ReplaceAll(_definition.Tests.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase));
        SelectedRow = Rows.FirstOrDefault(r => r.Row.Requirement.Id == keep);
        RebuildSelection();
    }

    private void RebuildSelection()
    {
        if (SelectedRow is not { } row)
        {
            MappedTests.ReplaceAll([]);
            Suggestions.ReplaceAll([]);
        }
        else
        {
            MappedTests.ReplaceAll(row.Row.Tests);
            Suggestions.ReplaceAll(SuiteCoverage.Suggest(row.Row.Requirement, _definition.Tests));
        }
        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(HasMappedTests));
    }

    /// <summary>Maps the test picked in the box (or passed) to the selected requirement, in the suite's draft.</summary>
    [RelayCommand]
    public void MapTest(SuiteTest? test) => Edit(test ?? TestToMap, (t, id) => SuiteCoverage.Map(t, id), "Mapped");

    /// <summary>Maps a suggested test to the selected requirement.</summary>
    [RelayCommand]
    public void MapSuggestion(CoverageSuggestion? suggestion) => MapTest(suggestion?.Test);

    /// <summary>Removes the selected requirement from a test's mapping, in the suite's draft.</summary>
    [RelayCommand]
    public void UnmapTest(SuiteTest? test) => Edit(test, (t, id) => SuiteCoverage.Unmap(t, id), "Removed");

    /// <summary>
    /// Changes the mapping of one test in the suite's draft: the open draft in place (one undo step), else the stored draft, else a new draft
    /// made from the newest published version.
    /// </summary>
    private void Edit(SuiteTest? test, Func<SuiteTest, string, bool> change, string verb)
    {
        if (test is null || SelectedRow is not { } row || SelectedSuite is not { } choice) return;
        var requirementId = row.Row.Requirement.Id;
        Message = Attempt(() =>
        {
            ClientAccess.EnsureAdministrator("Only an administrator can change a suite's requirement mapping.");
            var open = _openDraft();
            var draft = SuiteManager.GetDraft(choice.Suite.Id)
                        ?? SuiteManager.CreateDraft(choice.Suite.Id, SuiteManager.GetLatestPublished(choice.Suite.Id)?.Id);
            if (open is not null && open.VersionId == draft.Id)
            {
                if (open.Definition.Find(test.Id) is { } inDraft && change(inDraft, requirementId)) open.AcceptOutsideEdit();
                return;
            }
            var definition = SuiteDefinition.FromJson(draft.Definition);
            if (definition.Find(test.Id) is { } stored && change(stored, requirementId)) SuiteManager.SaveDraft(draft.Id, definition);
        }, "The mapping could not be saved.") ?? $"{verb}: {test.Name} · {row.Name} (in the draft; publish it to keep the change).";
        Rebuild();
    }

    /// <summary>Asks before writing the selected set's starter pack into its modality suite's draft.</summary>
    [RelayCommand]
    public void InstallAsDraft()
    {
        if (SelectedSet?.Set is not { Modality: not null } set) return;
        Ask($"Add the {set.Name} starter pack to the {set.Modality} suite's draft? Tests that cover the same requirements are left as they are.",
            () => Install(() => InstallDraft(set)));
    }

    /// <summary>The draft open in the designer takes the pack in its working copy (one undo step); any other suite's draft is written directly.</summary>
    private StarterPackResult InstallDraft(RequirementSet set)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can install a starter pack.");
        if (_openDraft() is { } open && SuiteManager.GetSuiteByModality(set.Modality) is { } suite && SuiteManager.GetDraft(suite.Id)?.Id == open.VersionId)
        {
            var (added, skipped) = StarterPacks.AddTo(open.Definition, Dataset, set);
            if (added > 0)
            {
                open.AcceptOutsideEdit();
                open.Flush();
            }
            return new StarterPackResult(suite.Name, open.VersionId, added, skipped, false);
        }
        return StarterPacks.InstallAsDraft(Dataset, set.Id);
    }

    /// <summary>Asks before saving the selected set's starter pack in the test library.</summary>
    [RelayCommand]
    public void InstallInLibrary()
    {
        if (SelectedSet?.Set is not { } set) return;
        Ask($"Save the {set.Name} starter pack in the test library ({Dataset.In(set.Id).Count.Plural("test")})?",
            () =>
            {
                Install(() => StarterPacks.InstallInLibrary(Dataset, set.Id));
                LibraryChanged?.Invoke();
            });
    }

    /// <summary>Called after a pack was saved in the test library, so the Test Library tab reloads.</summary>
    public Action? LibraryChanged { get; set; }

    private void Install(Func<StarterPackResult> install)
    {
        StarterPackResult? result = null;
        Message = Attempt(() => result = install(), "The starter pack could not be installed.") ?? result?.Message;
        _ = Refresh();
    }

    private void Ask(string question, Action action)
    {
        Confirmation = question;
        _confirmAction = action;
    }

    [RelayCommand]
    public void Confirm()
    {
        var action = _confirmAction;
        Confirmation = null;
        _confirmAction = null;
        action?.Invoke();
    }

    [RelayCommand]
    public void CancelConfirmation()
    {
        Confirmation = null;
        _confirmAction = null;
    }

    /// <summary>Records that a physicist verified this dataset version (administrators only).</summary>
    [RelayCommand]
    public void MarkVerified()
    {
        Message = Attempt(() => RequirementVerification.MarkVerified(Dataset), "The dataset could not be marked verified.");
        ReadVerification();
    }

    /// <summary>Takes the verification back.</summary>
    [RelayCommand]
    public void MarkDraft()
    {
        Message = Attempt(RequirementVerification.MarkDraft, "The dataset could not be marked as a draft.");
        ReadVerification();
    }

    /// <summary>The export of the matrix on screen; null when no set or suite is selected.</summary>
    public CoverageDocument? Document() =>
        SelectedSet is { } set && SelectedSuite is { } suite && Dataset.Source(set.Set.SourceId) is { } source
            ? new CoverageDocument(suite.Suite.Name, VersionText, set.Set, source, VerificationText, Rows.Select(r => r.Row).ToList(), DateTime.Now)
            : null;

    /// <summary>Test seam: shows the save dialog and writes what the last argument makes.</summary>
    internal Func<Control?, string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveFile { get; set; } = ExportService.SaveAsync;

    [RelayCommand]
    private async Task ExportPdf(Control? anchor)
    {
        if (Document() is not { } d) return;
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await SaveFile(anchor, "Export Coverage", CoverageExport.FileName(d, "pdf"), ExportService.PdfFile,
            () => Task.Run(() => CoverageExport.GeneratePdf(d with { Letterhead = PracticeBrandManager.LoadLetterhead() }))),
            "Could not make the coverage PDF.") ?? (saved is null ? null : $"Saved {System.IO.Path.GetFileName(saved)}.");
    }

    [RelayCommand]
    private async Task ExportCsv(Control? anchor)
    {
        if (Document() is not { } d) return;
        string? saved = null;
        Message = await AttemptAsync(async () => saved = await SaveFile(anchor, "Export Coverage", CoverageExport.FileName(d, "csv"), ExportService.CsvFile,
            () => Task.FromResult(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(CoverageExport.BuildCsv(d))).ToArray())),
            "Could not save the coverage CSV.") ?? (saved is null ? null : $"Saved {System.IO.Path.GetFileName(saved)}.");
    }
}
