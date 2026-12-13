using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One row of the suite list: a test suite, its latest published version and whether a draft is open.</summary>
public sealed class SuiteListRow
{
    /// <summary>Wraps a test suite; <paramref name="published"/> is its latest published version (null when none).</summary>
    public SuiteListRow(TestSuite suite, SuiteVersion? published, bool hasDraft)
    {
        Suite = suite;
        Published = published;
        HasDraft = hasDraft;
    }

    /// <summary>The test suite.</summary>
    public TestSuite Suite { get; }

    /// <summary>The latest published suite version, or null.</summary>
    public SuiteVersion? Published { get; }

    /// <summary>True when the suite has a draft.</summary>
    public bool HasDraft { get; }

    /// <summary>The suite's name.</summary>
    public string Name => Suite.Name;

    /// <summary>The suite's modality (shown muted).</summary>
    public string Modality => Suite.Modality;

    /// <summary>"Version 3", or "No version yet" when nothing is published.</summary>
    public string VersionLabel => Published?.VersionNumber is { } n ? $"Version {n}" : "No version yet";

    /// <summary>The row's state pill (TST-06): "Draft" (info) or "Published v3" (ok).</summary>
    public string StatePillText => IsDraft ? SuiteStates.Draft : Published?.VersionNumber is { } n ? $"Published v{n}" : SuiteStates.Published;

    /// <summary>The state pill's tone: Info for a draft, Ok for a published suite.</summary>
    public string StatePillTone => IsDraft ? Olympus_2.Controls.StatusBadgeCell.Info : Olympus_2.Controls.StatusBadgeCell.Ok;

    /// <summary>Suite status: Draft while a draft is open or nothing is published, otherwise Published.</summary>
    public string StatusLabel => IsDraft ? SuiteStates.Draft : SuiteStates.Published;

    /// <summary>True when the status badge shows Draft.</summary>
    public bool IsDraft => HasDraft || Published is null;

    /// <summary>True when the status badge shows Published.</summary>
    public bool IsPublished => !IsDraft;

    /// <summary>The icon of the status badge: a pencil for Draft, a check for Published.</summary>
    public LucideIconKind StatusIcon => IsDraft ? LucideIconKind.Pencil : LucideIconKind.CircleCheck;

    /// <summary>The Resources-page modality group this suite belongs to (null when none).</summary>
    public string? GroupName => ModalityGroup.ForModality(Modality)?.Name;

    /// <summary>The text the filter box matches against: name and modality.</summary>
    public string SearchText => $"{Name} {Modality}";
}

/// <summary>One suite version in the version list: its label, state and note.</summary>
public sealed class SuiteVersionRow : IVersionRow
{
    /// <summary>Wraps a suite version.</summary>
    public SuiteVersionRow(SuiteVersion version) => Version = version;

    /// <summary>The stored suite version.</summary>
    public SuiteVersion Version { get; }

    /// <summary>The stored suite version's id.</summary>
    public int VersionId => Version.Id;

    /// <summary>"Version 3" or "Draft".</summary>
    public string Label => Version.VersionNumber is { } n ? $"Version {n}" : "Draft";

    /// <summary>Draft, Published or Retired.</summary>
    public string State => Version.State;

    /// <summary>The change note, or the source for a draft.</summary>
    public string Note => Version.ChangeNote ?? Version.Source ?? "";

    /// <summary>"Published 12 Mar 2026", "Retired ..." or "Saved ..." (local date), or empty.</summary>
    public string DateText
    {
        get
        {
            var (word, date) = Version.State switch
            {
                SuiteStates.Published => ("Published", Version.PublishedDate),
                SuiteStates.Retired => ("Retired", Version.RetiredDate),
                _ => ("Saved", Version.ModifiedDate ?? Version.CreatedDate)
            };
            return date is { } d ? $"{word} {d.ToLocalTime():d MMM yyyy}" : string.Empty;
        }
    }
}

/// <summary>One button of the suite list's modality filter row: "All 14", "X-Ray 2".</summary>
public sealed partial class ModalityFilterOption : ObservableObject
{
    /// <summary>Creates an option; <paramref name="group"/> null means All.</summary>
    public ModalityFilterOption(string? group, int count)
    {
        Group = group;
        Count = count;
    }

    /// <summary>The modality group name, or null for All.</summary>
    public string? Group { get; }

    /// <summary>The number of suites in the group.</summary>
    public int Count { get; }

    /// <summary>The button text: "CT 1".</summary>
    public string Label => $"{Group ?? "All"} {Count}";

    /// <summary>True for the chosen button.</summary>
    [ObservableProperty] private bool _isActive;
}

/// <summary>
/// The Suites tab's suite list and version list: New Draft From..., Delete Draft, Retire, Export, Import and Compare.
/// The version list part is the shared <see cref="VersionListViewModel"/>; this class supplies the suite behaviour.
/// File and confirmation dialogs are supplied by the view as delegates, so this class holds no control.
/// </summary>
public partial class SuiteListViewModel : VersionListViewModel
{
    /// <summary>Creates the list and loads it.</summary>
    public SuiteListViewModel()
    {
        Loading.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(LoadState.HasError)) RaiseFlags(); };
        _draftsChip = Filters.AddToggle(DraftsKey, "Has a draft");
        Filters.AddChoice(ModalityKey, "Modality", ModalityGroup.All.Select(g => g.Name));
        Filters.Changed += (_, _) => FromFilterBar();
        Reload();
    }

    private const string DraftsKey = "Drafts", ModalityKey = "Modality";
    private readonly FilterChip _draftsChip;

    /// <summary>
    /// The standard filter bar over the suite list (TST-07, S2): search (Ctrl+F), the "Has a draft" chip and the Modality chip, with Clear
    /// all. It drives <see cref="FilterText"/>, <see cref="DraftsOnly"/> and <see cref="SelectedGroup"/>.
    /// </summary>
    public FilterBarState Filters { get; } = new();

    /// <summary>True: only suites with a draft (or no published version) are listed (the "Has a draft" chip).</summary>
    [ObservableProperty] private bool _draftsOnly;

    partial void OnDraftsOnlyChanged(bool value) => ApplyFilter();

    private void FromFilterBar()
    {
        FilterText = Filters.Search;
        SelectedGroup = Filters.ValueOf(ModalityKey);
        DraftsOnly = Filters.IsOn(DraftsKey);
    }

    /// <summary>The New suite form shows above the list (the page header's New suite, Ctrl+N).</summary>
    [ObservableProperty] private bool _isNewSuiteOpen;

    /// <summary>Cancel on the New suite form.</summary>
    [RelayCommand]
    private void CancelNewSuite() => IsNewSuiteOpen = false;

    /// <summary>Opens the suite of a row (the row's Open button): selects it, then runs <see cref="OpenCommand"/>.</summary>
    [RelayCommand]
    private void OpenRow(SuiteListRow? row) => RunOnRow(row, OpenCommand);

    /// <summary>Shows the versions of a row's suite (the row's ⋯ › Versions): selects it, then runs <see cref="VersionsCommand"/>.</summary>
    [RelayCommand]
    private void ShowRowVersions(SuiteListRow? row) => RunOnRow(row, VersionsCommand);

    /// <summary>The page's Versions screen for the selected suite; set by the page.</summary>
    [ObservableProperty] private ICommand? _versionsCommand;

    private void RunOnRow(SuiteListRow? row, ICommand? command)
    {
        if (row is null) return;
        SelectedSuiteRow = row;
        if (command is not null && command.CanExecute(null)) command.Execute(null);
    }

    /// <summary>Every test suite, by modality.</summary>
    public ObservableCollection<TestSuite> Suites { get; } = new();

    /// <summary>The suite rows the list shows: every test suite that matches <see cref="FilterText"/>.</summary>
    public ObservableCollection<SuiteListRow> FilteredSuites { get; } = new();

    /// <summary>The filter box text: each word must appear in a suite's name or modality. Empty shows every suite.</summary>
    [ObservableProperty] private string _filterText = string.Empty;

    /// <summary>The row selected in the suite list; selecting it selects its test suite.</summary>
    [ObservableProperty] private SuiteListRow? _selectedSuiteRow;

    /// <summary>Opens the selected suite (double-click or Enter on a row): the page's Open Suite command, set by the page; null does nothing.</summary>
    [ObservableProperty] private ICommand? _openCommand;

    private List<SuiteListRow> _allRows = new();

    /// <summary>The modality filter buttons: All, then each modality group with its suite count.</summary>
    public ObservableCollection<ModalityFilterOption> ModalityFilters { get; } = new();

    /// <summary>The chosen modality group name; null shows every modality.</summary>
    [ObservableProperty] private string? _selectedGroup;

    /// <summary>"14 suites · 6 drafts" (from all suites, ignoring the filters).</summary>
    public string SummaryText
    {
        get
        {
            var drafts = _allRows.Count(r => r.IsDraft);
            return $"{_allRows.Count.Plural("suite")} · {drafts.Plural("draft")}";
        }
    }

    /// <summary>Chooses a modality filter button (null or empty = All).</summary>
    [RelayCommand]
    public void SelectGroup(string? group) => SelectedGroup = string.IsNullOrEmpty(group) ? null : group;

    partial void OnSelectedGroupChanged(string? value) => ApplyFilter();

    /// <summary>Clear Filter (the filtered-empty state's recovery action): empties the filter box and chooses All modalities.</summary>
    [RelayCommand]
    public void ClearFilter()
    {
        Filters.ClearAll();
        FilterText = string.Empty;
        SelectedGroup = null;
        DraftsOnly = false;
    }

    private List<ModalityFilterOption> BuildModalityFilters(List<SuiteListRow> rows)
    {
        var options = new List<ModalityFilterOption> { new(null, rows.Count) };
        foreach (var g in ModalityGroup.All) options.Add(new ModalityFilterOption(g.Name, rows.Count(r => r.GroupName == g.Name)));
        foreach (var o in options) o.IsActive = o.Group == SelectedGroup;
        return options;
    }

    private void MarkActiveFilter()
    {
        foreach (var o in ModalityFilters) o.IsActive = o.Group == SelectedGroup;
    }

    /// <summary>Modalities that have no test suite yet (the choices of New Suite).</summary>
    public ObservableCollection<string> NewSuiteModalities { get; } = new();

    /// <summary>
    ///     Every modality as a New Suite choice, in <see cref="Modalities.All"/> order; a modality that already has its test suite
    ///     (one suite per modality) is listed but cannot be picked, so the list is never empty.
    /// </summary>
    public ObservableCollection<NewSuiteModalityChoice> NewSuiteChoices { get; } = new();

    /// <summary>The modality chosen in New Suite.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanCreateSuite)), NotifyPropertyChangedFor(nameof(NewSuiteChoice))] private string? _newSuiteModality;

    /// <summary>The Modality list's selection: the choice of <see cref="NewSuiteModality"/>; picking a modality that has a suite is ignored.</summary>
    public NewSuiteModalityChoice? NewSuiteChoice
    {
        get => NewSuiteChoices.FirstOrDefault(c => c.Modality == NewSuiteModality);
        set
        {
            if (value is { IsFree: true }) NewSuiteModality = value.Modality;
            else OnPropertyChanged();
        }
    }

    /// <summary>The prompt the Modality list shows when nothing is chosen: every modality already has its suite.</summary>
    public string NewSuiteModalityPrompt => NewSuiteModalities.Count == 0 ? "Every modality has a suite" : "Choose a modality";

    /// <summary>The name typed in New Suite.</summary>
    [ObservableProperty] private string _newSuiteName = string.Empty;

    /// <summary>Copy From in New Suite (SUI.10): "Empty suite", then every published or retired version of any suite.</summary>
    public ObservableCollection<NewSuiteStart> NewSuiteStarts { get; } = new();

    /// <summary>The Copy From choice; null or "Empty suite" makes an empty suite.</summary>
    [ObservableProperty] private NewSuiteStart? _newSuiteStart;

    partial void OnIsNewSuiteOpenChanged(bool value)
    {
        if (value) LoadNewSuiteStarts();
    }

    /// <summary>Fills <see cref="NewSuiteStarts"/> (the New Suite form opening does it).</summary>
    public void LoadNewSuiteStarts()
    {
        var keep = NewSuiteStart?.VersionId;
        List<SuiteCopySource> sources;
        try { sources = SuiteCopy.Sources(); }
        catch (Microsoft.Data.Sqlite.SqliteException) { sources = new List<SuiteCopySource>(); }
        NewSuiteStarts.Clear();
        NewSuiteStarts.Add(NewSuiteStart.Empty);
        foreach (var s in sources) NewSuiteStarts.Add(new NewSuiteStart(s.Display, s.Version.Id));
        NewSuiteStart = NewSuiteStarts.FirstOrDefault(c => c.VersionId == keep) ?? NewSuiteStart.Empty;
    }

    /// <summary>True when the chosen modality has no suite yet, so New Suite has something to create.</summary>
    public bool CanCreateSuite => NewSuiteModality is { } m && NewSuiteModalities.Contains(m);

    /// <summary>New Suite: creates the empty suite for the chosen modality (administrators only; one suite per modality) and selects it.</summary>
    [RelayCommand]
    public void CreateSuite()
    {
        if (NewSuiteModality is not { } modality) return;
        var name = string.IsNullOrWhiteSpace(NewSuiteName) ? $"{modality} annual survey" : NewSuiteName.Trim();
        TestSuite? created = null;
        if (!Try("Test Suites", () => created = SuiteManager.CreateSuite(modality, name, null),
                failure: "The suite could not be created. Try again in a moment.")) return;
        var copy = NewSuiteStart?.VersionId is not null ? NewSuiteStart : null;
        var copied = copy is not null && Try("Test Suites", () => SuiteCopy.CreateDraftFrom(created!.Id, copy.VersionId!.Value),
            failure: "The suite was created, but the copy could not be made. Open the suite to start its draft.");
        NewSuiteName = string.Empty;
        IsNewSuiteOpen = false;
        SelectedSuite = null;
        Reload();
        SelectedSuite = Suites.FirstOrDefault(s => s.Id == created!.Id) ?? SelectedSuite;
        Message = copied ? $"Suite \"{name}\" created as a copy of {copy!.Display}." : $"Suite \"{name}\" created.";
    }

    /// <summary>True when there are no test suites at all.</summary>
    public bool IsNoSuitesVisible => Suites.Count == 0;

    /// <summary>True when there are test suites but the filter hides them all.</summary>
    public bool IsNoMatchVisible => Suites.Count > 0 && FilteredSuites.Count == 0;

    /// <summary>The selected test suite's suite versions, newest first (the same rows as <see cref="VersionListViewModel.Rows"/>).</summary>
    public ObservableCollection<SuiteVersionRow> Versions { get; } = new();

    /// <summary>The selected test suite.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSuite))] private TestSuite? _selectedSuite;

    /// <summary>The selected suite version.</summary>
    public SuiteVersionRow? SelectedVersion
    {
        get => SelectedRow as SuiteVersionRow;
        set => SelectedRow = value;
    }

    /// <summary>The suite version picked as the other side of a comparison.</summary>
    public SuiteVersionRow? CompareWith
    {
        get => CompareWithRow as SuiteVersionRow;
        set => CompareWithRow = value;
    }

    /// <summary>The open diff dialog's content, or null.</summary>
    public SuiteDiffViewModel? Diff
    {
        get => DiffContent as SuiteDiffViewModel;
        set => DiffContent = value;
    }

    /// <summary>The pane's title: "Suite Versions".</summary>
    public override string VersionsTitle => "Suite Versions";

    /// <summary>The title of the toasts shown when an action fails.</summary>
    protected override string ActionTitle => "Test Suites";

    /// <summary>True when a test suite is selected.</summary>
    public bool HasSuite => SelectedSuite is not null;

    /// <summary>True when a test suite is selected, so its suite versions can be acted on.</summary>
    protected override bool HasOwner => HasSuite;

    private bool _reloading;

    /// <summary>True while <see cref="Reload"/> is applying a load: the selection moves once, at its end, and <see cref="Reloaded"/> follows.</summary>
    public bool IsReloading => _reloading;

    /// <summary>Raised once after a reload was applied (the lists are rebuilt and the selection restored); not raised when the read failed.</summary>
    public event EventHandler? Reloaded;

    private sealed record ListRead(List<TestSuite> Suites, List<SuiteListRow> Rows, int? SuiteId, List<SuiteVersion> Versions);

    /// <summary>
    /// Reloads the lists, keeping the selected suite and suite version where they still exist. The selection is restored once, at the end,
    /// and <see cref="Reloaded"/> tells the page; a failed read keeps what is shown and sets <see cref="ViewModelBase.Loading"/>.
    /// </summary>
    public override void Reload() => _ = ReloadAsync();

    /// <summary><see cref="Reload"/> that can be awaited: done when the rows and the selection are in place (or the read failed).</summary>
    public Task ReloadAsync() => Loading.Run("the test suites", ReadList, ApplyList);

    private ListRead ReadList()
    {
        // Run on the UI thread (D48), so reading the selection here is safe; a Retry reads the selection as it is by then.
        var keep = SelectedSuite?.Id;
        var suites = SuiteManager.GetSuites();
        var rows = suites.Select(s => new SuiteListRow(s, SuiteManager.GetLatestPublished(s.Id), SuiteManager.GetDraft(s.Id) is not null)).ToList();
        var id = suites.FirstOrDefault(s => s.Id == keep)?.Id ?? suites.FirstOrDefault()?.Id;
        var versions = id is { } suiteId ? SuiteManager.GetVersions(suiteId) : new List<SuiteVersion>();
        return new ListRead(suites, rows, id, versions);
    }

    private const string VersionsWhat = "the suite's versions";

    private void ApplyList(ListRead read)
    {
        // Everything is built first and swapped in afterwards, so an exception here leaves what was shown.
        var keepVersion = SelectedVersion?.Version.Id;
        var suite = read.Suites.FirstOrDefault(s => s.Id == read.SuiteId);
        var filters = BuildModalityFilters(read.Rows);
        var freeModalities = Modalities.All.Where(m => !read.Suites.Any(s => string.Equals(s.Modality, m, StringComparison.OrdinalIgnoreCase))).ToList();
        var versionRows = read.Versions.Select(v => new SuiteVersionRow(v)).ToList();
        var selected = versionRows.FirstOrDefault(v => v.Version.Id == keepVersion) ?? versionRows.FirstOrDefault();
        Loading.Forget(VersionsWhat); // a versions read still failed or running is for a selection this reload replaces
        _reloading = true;
        try
        {
            Suites.Clear();
            foreach (var s in read.Suites) Suites.Add(s);
            _allRows = read.Rows;
            ModalityFilters.Clear();
            foreach (var f in filters) ModalityFilters.Add(f);
            NewSuiteModalities.Clear();
            foreach (var m in freeModalities) NewSuiteModalities.Add(m);
            NewSuiteChoices.Clear();
            foreach (var m in Modalities.All) NewSuiteChoices.Add(new NewSuiteModalityChoice(m, !freeModalities.Contains(m)));
            NewSuiteModality = NewSuiteModalities.FirstOrDefault();
            OnPropertyChanged(nameof(CanCreateSuite));
            OnPropertyChanged(nameof(NewSuiteModalityPrompt));
            OnPropertyChanged(nameof(NewSuiteChoice));
            OnPropertyChanged(nameof(SummaryText));
            SelectedSuite = suite;
            Versions.Clear();
            Rows.Clear();
            foreach (var row in versionRows)
            {
                Versions.Add(row);
                Rows.Add(row);
            }
            ApplyFilter();
            CompareWith = null;
            SelectedVersion = selected;
        }
        finally
        {
            _reloading = false;
        }
        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedSuiteChanged(TestSuite? value)
    {
        if (_reloading) return; // Reload sets the versions and the selected version itself, once
        var id = value?.Id;
        _ = Loading.Run(VersionsWhat, () => id is { } suiteId ? SuiteManager.GetVersions(suiteId) : new List<SuiteVersion>(), versions =>
        {
            if (SelectedSuite?.Id != id) return; // the selection moved on (a Retry after a reload, say): these rows are not for it
            FillVersions(versions);
            SelectedVersion = Versions.FirstOrDefault();
            CompareWith = null;
            SyncSelectedRow();
        });
        // A failed read leaves the previous suite's rows; never show or act on a version of another suite.
        if (Versions.Any(v => v.Version.SuiteId != id))
        {
            Versions.Clear();
            Rows.Clear();
            SelectedVersion = null;
        }
    }

    /// <summary>Version commands are off while a list load has failed: what is shown may be out of date (a published draft, a deleted one).</summary>
    protected override bool IsStale => Loading.HasError;

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnSelectedSuiteRowChanged(SuiteListRow? value)
    {
        if (value is not null && value.Suite.Id != SelectedSuite?.Id) SelectedSuite = value.Suite;
    }

    /// <summary>Refills <see cref="FilteredSuites"/> with the rows that match <see cref="FilterText"/>.</summary>
    private void ApplyFilter()
    {
        var words = (FilterText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        FilteredSuites.Clear();
        MarkActiveFilter();
        foreach (var row in _allRows.Where(r => (SelectedGroup is null || r.GroupName == SelectedGroup) && (!DraftsOnly || r.IsDraft) &&
                                                words.All(w => r.SearchText.Contains(w, StringComparison.OrdinalIgnoreCase)))) FilteredSuites.Add(row);
        _draftsChip.Count = _allRows.Count(r => r.IsDraft);
        OnPropertyChanged(nameof(IsNoSuitesVisible));
        OnPropertyChanged(nameof(IsNoMatchVisible));
        SyncSelectedRow();
    }

    /// <summary>Points <see cref="SelectedSuiteRow"/> at the row of the selected test suite (null when it is filtered out).</summary>
    private void SyncSelectedRow() => SelectedSuiteRow = FilteredSuites.FirstOrDefault(r => r.Suite.Id == SelectedSuite?.Id);

    /// <summary>Tells the view that <see cref="SelectedVersion"/> changed.</summary>
    protected override void OnSelectedRowReplaced(IVersionRow? value) => OnPropertyChanged(nameof(SelectedVersion));

    /// <summary>Tells the view that <see cref="CompareWith"/> changed.</summary>
    protected override void OnCompareWithRowReplaced(IVersionRow? value) => OnPropertyChanged(nameof(CompareWith));

    /// <summary>Tells the view that <see cref="Diff"/> changed.</summary>
    protected override void OnDiffContentReplaced(object? value) => OnPropertyChanged(nameof(Diff));

    private void FillVersions(IEnumerable<SuiteVersion> versions)
    {
        Versions.Clear();
        Rows.Clear();
        foreach (var v in versions)
        {
            var row = new SuiteVersionRow(v);
            Versions.Add(row);
            Rows.Add(row);
        }
    }

    /// <summary>The question asked before an existing draft is replaced.</summary>
    protected override string ReplaceDraftQuestion(IVersionRow row) =>
        "This test suite already has a draft. Delete it and start a new draft from " + row.Label + "?";

    /// <summary>The question asked before a suite version is retired.</summary>
    protected override string RetireQuestion(IVersionRow row) =>
        $"Retire {row.Label}? It stays readable for test sessions already on it but is never offered for new releases, and cannot be un-retired.";

    /// <summary>True when the selected test suite has a draft.</summary>
    protected override bool OwnerHasDraft() => SelectedSuite is { } suite && SuiteManager.GetDraft(suite.Id) is not null;

    /// <summary>Copies the given suite version into the test suite's draft (replacing the existing draft when asked).</summary>
    protected override void CreateDraftFrom(IVersionRow row, bool replaceExisting) =>
        SuiteManager.CreateDraft(SelectedSuite!.Id, ((SuiteVersionRow)row).Version.Id, replaceExisting);

    /// <summary>Deletes the given draft suite version.</summary>
    protected override void DeleteDraftVersion(IVersionRow row) => SuiteManager.DeleteDraft(((SuiteVersionRow)row).Version.Id);

    /// <summary>Retires the given published suite version.</summary>
    protected override void RetireVersion(IVersionRow row) => SuiteManager.Retire(((SuiteVersionRow)row).Version.Id);

    /// <summary>Builds the suite file (a zip when it has step pictures) of the given suite version.</summary>
    protected override VersionExport BuildExport(IVersionRow row)
    {
        var suite = SelectedSuite!;
        var bytes = SuiteManager.ExportVersionFile(((SuiteVersionRow)row).Version.Id, out var isZip, out var missing);
        var name = $"{suite.Modality} {suite.Name} {row.Label}{(isZip ? ".olympus-suite.zip" : ".olympus-suite.json")}".Replace(' ', '-');
        var notice = missing.Count > 0
            ? $" {missing.Count} step picture(s) are missing from the Assets folder and are not in the file."
            : string.Empty;
        return new VersionExport(bytes, name, notice);
    }

    /// <summary>Print Procedure Book is offered for a published or retired suite version (SUI.17).</summary>
    public override bool CanPrintBook => CanExport && SelectedRow?.State is SuiteStates.Published or SuiteStates.Retired;

    /// <inheritdoc />
    public override bool HasPrintBook => true;

    /// <summary>The procedure book PDF of the given suite version, on the practice letterhead (SUI.17).</summary>
    protected override VersionExport BuildBook(IVersionRow row)
    {
        var suite = SelectedSuite!;
        var version = ((SuiteVersionRow)row).Version;
        var definition = version.ParseDefinition();

        var book = ProcedureBook.For(definition, suite.Name, version.VersionNumber, suite.Modality, PracticeBrandManager.LoadLetterhead(),
            SuiteViewerTest.LimitsOf, t => Olympus_2.Models.Documents.DocumentReference.Readable(t.Reference),
            SuiteManager.ReadStepImage, DateTime.Now);
        return new VersionExport(SuiteProcedureBookService.GeneratePdf(book), SuiteProcedureBookService.FileName(book), string.Empty);
    }

    /// <summary>Builds the <see cref="SuiteDiffViewModel"/> of two suite versions.</summary>
    protected override object BuildDiff(IVersionRow older, IVersionRow newer)
    {
        var a = (SuiteVersionRow)older;
        var b = (SuiteVersionRow)newer;
        return new SuiteDiffViewModel(a.Label, SuiteDefinition.FromJson(a.Version.Definition),
            b.Label, SuiteDefinition.FromJson(b.Version.Definition));
    }

    /// <summary>Import: reads a file and makes it the suite's draft (asks before replacing an existing draft; an unreadable file lists its problems and nothing is imported).</summary>
    [RelayCommand]
    public async Task ImportAsync()
    {
        if (PickOpenPath is null) return;
        var path = await PickOpenPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        byte[] fileBytes;
        try
        {
            fileBytes = await File.ReadAllBytesAsync(path);
        }
        catch (SystemException e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Error("SuiteListViewModel: the import file could not be opened.", e);
            Message = "The file could not be opened. Check that you can read it, then try again.";
            return;
        }
        var file = SuiteJson.ReadFile(fileBytes);
        var read = file.Result;
        if (!read.Ok)
        {
            Message = "Nothing was imported. " + string.Join(" ", read.Errors.Take(3).Select(e => $"{e.Path}: {e.Message}"));
            return;
        }
        TestSuite? suite = null;
        var hasDraft = false;
        if (Attempt(() =>
            {
                suite = SuiteManager.GetSuiteByModality(read.Modality);
                hasDraft = suite is not null && SuiteManager.GetDraft(suite.Id) is not null;
            }, "The test suite could not be read, so nothing was imported. Try again in a moment.") is { } lookupError)
        {
            Message = lookupError;
            return;
        }
        var replace = false;
        if (hasDraft)
        {
            if (!await AskAsync("This test suite already has a draft. Replace it with the imported file?", "Replace Draft")) return;
            replace = true;
        }
        // Pictures are stored before the draft that names them is saved, so a saved draft never names a file that was not written.
        var pictureWarnings = new List<string>();
        if (SuiteJson.ImagesOf(read.Definition!).Count > 0)
        {
            var stored = new ImageImportResult(Array.Empty<string>(), Array.Empty<string>());
            if (!Try("Test Suites", () => stored = SuiteManager.StoreImportedImages(read.Definition!, file.Images),
                    failure: "The step pictures could not be stored, so nothing was imported. Try again in a moment.")) return;
            if (!stored.Ok)
            {
                Message = "Nothing was imported. " + string.Join(" ", stored.Errors.Take(3));
                return;
            }
            pictureWarnings.AddRange(stored.Warnings);
        }
        if (Try("Test Suites", () => SuiteManager.ImportDraft(read, "Imported from " + Path.GetFileName(path), replace),
                failure: "The file could not be imported, and nothing was changed. Try again in a moment."))
        {
            Message = "Imported as a draft." + (pictureWarnings.Count > 0 ? " " + string.Join(" ", pictureWarnings.Take(3)) : string.Empty);
            Reload();
        }
    }
}

/// <summary>One Modality choice of New Suite: the modality, and whether it already has its test suite (then it cannot be picked).</summary>
/// <param name="Modality">The canonical modality name.</param>
/// <param name="HasSuite">True when the modality already has a test suite.</param>
public sealed record NewSuiteModalityChoice(string Modality, bool HasSuite)
{
    /// <summary>True when the modality can be picked (it has no suite yet).</summary>
    public bool IsFree => !HasSuite;

    /// <summary>The text in the list: the modality, with "has a suite" after a taken one.</summary>
    public string Display => HasSuite ? Modality + " (has a suite)" : Modality;

    /// <inheritdoc />
    public override string ToString() => Display;
}

/// <summary>One Copy From choice of New Suite (SUI.10): the empty suite, or a published or retired suite version of any suite.</summary>
/// <param name="Display">The text in the list.</param>
/// <param name="VersionId">The suite version to copy; null for the empty suite.</param>
public sealed record NewSuiteStart(string Display, int? VersionId)
{
    /// <summary>The "Empty suite" choice.</summary>
    public static readonly NewSuiteStart Empty = new("Empty suite", null);

    /// <inheritdoc />
    public override string ToString() => Display;
}
