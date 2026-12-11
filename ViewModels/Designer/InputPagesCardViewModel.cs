using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Models;
namespace Olympus_2.ViewModels;

/// <summary>One row of the Input Pages card list.</summary>
public sealed record PageCardRow(ScopedPage Item, string Name, string Owner, IReadOnlyList<string> Readers, int TableCount, int CellCount, string OriginTag, bool IsRemoved = false)
{
    /// <summary>"1 table", "2 tables".</summary>
    public string TableText => TableCount.Plural("table");

    /// <summary>"1 cell", "2 cells".</summary>
    public string CellText => CellCount.Plural("cell");

    /// <summary>"2 tables · 1 cell".</summary>
    public string CountText => TableText + " · " + CellText;

    /// <summary>True when no test owns the page.</summary>
    public bool IsShared => Owner == "Shared";

    /// <summary>"Shared" or "Owned by <test>".</summary>
    public string OwnerText => IsShared ? "Shared" : "Owned by " + Owner;

    /// <summary>True when the page has no cells and no tables with columns (the detail shows its empty state).</summary>
    public bool HasNoCells => CellCount == 0;

    /// <summary>The count of tests that read the page.</summary>
    public int ReaderCount => Readers.Count;
}

/// <summary>One entry of the scope picker: the base suite (<see cref="Layer"/> null) or an override layer.</summary>
public sealed record ScopeChoice(string Name, OverrideLayer? Layer);

/// <summary>The Input Pages card for a scope: the pages, Add Input Page, Open, Duplicate, Remove, Make Shared and Make Owned By.</summary>
public partial class InputPagesCardViewModel : ViewModelBase
{
    private readonly SuiteDefinition? _definition;
    private readonly string? _modality;
    private string? _removeId;

    /// <summary>Creates an empty card (no scope).</summary>
    public InputPagesCardViewModel() { }

    /// <summary>
    /// Creates the card for a scope; <paramref name="definition"/> gives the tests that read the pages; <paramref name="modality"/> is the suite's,
    /// for the unit attributes a page formula may use. <paramref name="timers"/> makes the timers of the validation pause (D129): the card's
    /// list and Problems strip, and the open page editor's, refresh <see cref="SuiteDraftViewModel.ValidationDelay"/> after the last edit in
    /// the page editor; null refreshes them after every edit.
    /// </summary>
    public InputPagesCardViewModel(IPageScope scope, SuiteDefinition definition, ScopeViewModel? layers = null, string? modality = null,
        Func<IDraftTimer?>? timers = null)
    {
        _definition = definition;
        _timers = timers;
        _refreshTimer = timers?.Invoke();
        if (_refreshTimer is not null) _refreshTimer.Tick += OnRefreshTick;
        _modality = modality;
        _baseScope = scope;
        _layers = layers;
        Scope = scope;
        ScopeChoices.Add(new ScopeChoice("Base suite", null));
        if (layers is not null)
            foreach (var layer in layers.Layers)
                ScopeChoices.Add(new ScopeChoice(string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : layer.Make + " / " + layer.Model, layer));
        _selectedScopeChoice = ScopeChoices[0];
        Refresh();
    }

    private readonly IPageScope? _baseScope;
    private readonly ScopeViewModel? _layers;
    private readonly Func<IDraftTimer?>? _timers;
    private readonly IDraftTimer? _refreshTimer;
    private bool _refreshPending;
    private bool _stopped;

    /// <summary>
    /// The draft's own problems (<see cref="SuiteDraftViewModel.CurrentProblems"/>): the detail and the page editor filter them instead of
    /// validating the suite again (D129). Null: the card validates its definition itself.
    /// </summary>
    public Func<IReadOnlyList<SuiteProblem>>? DraftProblems { get; init; }

    /// <summary>The suite's published versions, oldest first (<see cref="SuiteDraftViewModel.PublishedDefinitions"/>): the page editor locks ids and compares choice items against them. Null: none.</summary>
    public IReadOnlyCollection<SuiteDefinition>? Published { get; init; }

    /// <summary>Stops the refresh timer and the open page editor's; the page calls it when it replaces or drops the card.</summary>
    public void Stop()
    {
        _stopped = true;
        _refreshPending = false;
        if (_refreshTimer is { } timer) { timer.Stop(); timer.Tick -= OnRefreshTick; }
        Editor?.Dispose();
    }

    private void OnRefreshTick()
    {
        _refreshTimer?.Stop();
        if (_stopped || !_refreshPending) return;
        _refreshPending = false;
        Refresh();
    }

    /// <summary>The page being replaced is disposed, so its Problems timer stops.</summary>
    partial void OnEditorChanging(PageEditorViewModel? oldValue, PageEditorViewModel? newValue) => oldValue?.Dispose();

    /// <summary>The scope the card lists and writes through.</summary>
    public IPageScope? Scope { get; set; }

    /// <summary>The scopes the picker offers: the base suite, then each make and model layer.</summary>
    public ObservableCollection<ScopeChoice> ScopeChoices { get; } = new();

    /// <summary>The scope picked; changing it swaps <see cref="Scope"/> (the base scope or the layer's scope) and reloads the list.</summary>
    [ObservableProperty] private ScopeChoice? _selectedScopeChoice;

    /// <summary>Back To Suite; the page sets it (its leave check applies).</summary>
    [ObservableProperty] private System.Windows.Input.ICommand? _backToSuiteCommand;

    /// <summary>Opens the Problems screen; the page sets it.</summary>
    [ObservableProperty] private System.Windows.Input.ICommand? _openProblemsCommand;

    /// <summary>The row of <see cref="SelectedPage"/>, or null.</summary>
    public PageCardRow? SelectedRow => SelectedPage is null ? null : Rows.FirstOrDefault(r => Equals(r.Item, SelectedPage));

    /// <summary>The problems of the selected page (F218 to F227, S414 to S424, W509 to W512), errors first.</summary>
    public ObservableCollection<SuiteProblem> PageProblems { get; } = new();

    /// <summary>True when the selected page has problems.</summary>
    public bool HasPageProblems => PageProblems.Count > 0;

    /// <summary>The problem texts of the selected page, joined for the warning strip.</summary>
    public string PageProblemText => string.Join(" ", PageProblems.Select(p => p.Message.TrimEnd('.') + " (" + p.Code + ")."));

    /// <summary>True when a page is selected and no editor is open (the detail shows).</summary>
    public bool ShowDetail => SelectedRow is not null && Editor is null;

    /// <summary>True when a page is selected, has no cells, and no editor is open.</summary>
    public bool ShowNoCells => ShowDetail && SelectedRow!.HasNoCells;

    /// <summary>True when pages exist but none is selected.</summary>
    public bool ShowNoSelection => Rows.Count > 0 && SelectedRow is null && Editor is null;

    /// <summary>True when the scope has no pages.</summary>
    public bool HasNoPages => Rows.Count == 0;

    /// <summary>"0 pages", "1 page", "2 pages".</summary>
    public string PageCountText => Rows.Count.Plural("page");

    partial void OnEditorChanged(PageEditorViewModel? value)
    {
        // Closing the editor while a refresh waits for the pause: the list shows the edits at once.
        if (_refreshPending) { _refreshPending = false; _refreshTimer?.Stop(); Refresh(); }
        else NotifyDetail();
        // The form editor wrote into the page: the grid shows it once the form closes.
        if (value is null) SyncStudio();
    }

    private void NotifyDetail()
    {
        PageProblems.Clear();
        if (SelectedPage is { } item && _definition is not null)
        {
            var id = item.Page.Id;
            var rx = new System.Text.RegularExpressions.Regex("(?<![A-Za-z0-9_])" + System.Text.RegularExpressions.Regex.Escape(id) + "(?![A-Za-z0-9_])");
            try
            {
                var all = DraftProblems?.Invoke().ToList() ?? SuiteValidator.Validate(_definition);
                foreach (var p in all.Where(p => p.IsPageProblem && (rx.IsMatch(p.Message) || item.Page.Test is { } t && p.TestId == t))
                             .OrderBy(p => p.IsError ? 0 : 1))
                    PageProblems.Add(p);
            }
            catch (InvalidOperationException) { PageProblems.Clear(); }
            catch (ArgumentException) { PageProblems.Clear(); }
        }
        foreach (var name in new[] { nameof(SelectedRow), nameof(ShowStudio), nameof(HasPageProblems), nameof(PageProblemText), nameof(ShowDetail), nameof(ShowNoCells), nameof(ShowNoSelection), nameof(HasNoPages), nameof(ShowPageTabs), nameof(PageCountText) })
            OnPropertyChanged(name);
    }

    partial void OnSelectedScopeChoiceChanged(ScopeChoice? value)
    {
        if (value is null) return;
        if (value.Layer is { } layer && _layers is not null)
        {
            if (!ReferenceEquals(_layers.SelectedLayer, layer)) _layers.SelectedLayer = layer;
            Scope = _layers;
        }
        else Scope = _baseScope;
        Editor = null; IsConfirmingRemove = false; _removeId = null; Notice = string.Empty;
        // The studio keeps the page (and its selected cell) on view across the layer bar: Refresh picks the same page id in the new
        // scope, or none when the scope does not have it.
        Refresh();
        SyncStudio();
        EditLayerCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Selects the page with the id in the list (the base scope is picked first when the page is not in the current scope).</summary>
    public void SelectPage(string pageId)
    {
        if (Pages.All(p => p.Page.Id != pageId) && ScopeChoices.Count > 0) SelectedScopeChoice = ScopeChoices[0];
        SelectedPage = Pages.FirstOrDefault(p => p.Page.Id == pageId);
    }

    /// <summary>The pages of the scope.</summary>
    public ObservableCollection<ScopedPage> Pages { get; } = new();

    /// <summary>The rows (name, owner, readers, counts, tag), in the order of <see cref="Pages"/>.</summary>
    public ObservableCollection<PageCardRow> Rows { get; } = new();

    /// <summary>The page selected in the list.</summary>
    [ObservableProperty] private ScopedPage? _selectedPage;

    /// <summary>The page editor of an opened shared page.</summary>
    [ObservableProperty] private PageEditorViewModel? _editor;

    /// <summary>True while Remove waits for an answer.</summary>
    [ObservableProperty] private bool _isConfirmingRemove;

    /// <summary>The question Remove asks.</summary>
    [ObservableProperty] private string _removeConfirmText = string.Empty;

    /// <summary>The last refusal or hint, empty when none.</summary>
    [ObservableProperty] private string _notice = string.Empty;

    /// <summary>The tests a page can be made owned by.</summary>
    public IReadOnlyList<string> OwnerChoices => Scope?.TestIds ?? Array.Empty<string>();

    /// <summary>Counts the stored results and units that carry any of the test ids a page is used by. Null counts through <see cref="TestManager.CountStoredResults"/>.</summary>
    public Func<IReadOnlyCollection<string>, (int Results, int Units)>? CountPageResults { get; set; }

    /// <summary>Raised when an owned page is opened: the page asks the shell to open the owning test (E§4.2). The value is the test id.</summary>
    public event Action<string>? OpenTestRequested;

    private (int Results, int Units) Count(IReadOnlyCollection<string> ids) =>
        CountPageResults is { } count ? count(ids) : TestManager.CountStoredResults(ids);

    /// <summary>Reloads the list from the scope.</summary>
    public void Refresh()
    {
        var keep = SelectedPage?.Page.Id;
        Pages.Clear(); Rows.Clear();
        if (Scope is null) return;
        var items = Scope.Pages;
        var tests = _definition?.Tests ?? new List<SuiteTest>();
        var readers = PageReadAnalysis.Analyze(items.Select(i => i.Page).ToList(), tests).Readers;
        foreach (var item in items)
        {
            Pages.Add(item);
            var page = item.Page;
            var who = page.Test is { } owner ? new List<string> { owner } : readers.GetValueOrDefault(page.Id)?.OrderBy(r => r, StringComparer.Ordinal).ToList() ?? new List<string>();
            Rows.Add(new(item, page.Name, page.Test ?? "Shared", who, page.Tables.Count, page.Cells.Count, Tag(item.Origin), item.Origin == PageOrigin.RemovedInLayer));
        }
        SelectedPage = keep is null ? null : Pages.FirstOrDefault(p => p.Page.Id == keep);
        // The rows are new: the list highlights the selected page again even when it is the same (equal) page.
        OnPropertyChanged(nameof(SelectedPage));
        OnPropertyChanged(nameof(OwnerChoices));
        NotifyDetail();
    }

    private static string Tag(PageOrigin origin) => origin switch
    {
        PageOrigin.AddedInLayer => "Added in this layer",
        PageOrigin.RemovedInLayer => "Removed in this layer",
        _ => string.Empty,
    };

    private IReadOnlyCollection<string> Readers(SuitePage page)
    {
        var tests = _definition?.Tests ?? new List<SuiteTest>();
        var found = PageReadAnalysis.Analyze((Scope?.Pages ?? Array.Empty<ScopedPage>()).Select(i => i.Page).ToList(), tests).Readers.GetValueOrDefault(page.Id);
        return found?.ToList() ?? new List<string>();
    }

    private bool Write(string id, SuitePage? edited)
    {
        try { Scope!.Write(id, edited); }
        catch (UnauthorizedAccessException ex) { Notice = ex.Message; return false; }
        Notice = string.Empty;
        Refresh();
        return true;
    }

    /// <summary>
    /// The page editor's write: the edit goes into the scope (and the draft's Undo and dirty flag) at once; the list and the Problems strip,
    /// which validate the whole suite, wait for the pause when the card has a timer.
    /// </summary>
    private void WriteFromEditor(string id, SuitePage edited)
    {
        try { Scope!.Write(id, edited); }
        catch (UnauthorizedAccessException ex)
        {
            Notice = ex.Message;
            _layers?.ForgetResolved();   // a refused write must not keep showing through the layer's cached pages
            return;
        }
        Notice = string.Empty;
        if (_refreshTimer is null) { Refresh(); return; }
        _refreshPending = true;
        _refreshTimer.Start(SuiteDraftViewModel.ValidationDelay);
    }

    private bool HasSelection() => SelectedPage is not null && Scope is not null;

    private bool CanChangeOwner() => HasSelection() && Scope is { IsLayer: false };

    partial void OnSelectedPageChanged(ScopedPage? value)
    {
        NotifyDetail();
        SyncStudio();
        RemoveCommand.NotifyCanExecuteChanged(); DuplicateCommand.NotifyCanExecuteChanged(); OpenCommand.NotifyCanExecuteChanged();
        MakeSharedCommand.NotifyCanExecuteChanged(); MakeOwnedByCommand.NotifyCanExecuteChanged(); RevertToBaseCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Adds a new shared page.</summary>
    [RelayCommand]
    private void AddInputPage()
    {
        if (Scope is null) return;
        var id = TestPageCopier.Unique("page", Scope.Pages.Select(p => p.Page.Id));
        var page = new SuitePage { Id = id, Name = "New input page" };
        if (!Write(id, page)) return;
        SelectedPage = Pages.FirstOrDefault(p => p.Page.Id == id);
    }

    /// <summary>A shared page opens the page editor; an owned page asks for its test to open.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Open()
    {
        if (SelectedPage is not { } item) return;
        if (item.Page.Test is { } owner) { OpenTestRequested?.Invoke(owner); return; }
        var id = item.Page.Id;
        Editor = new PageEditorViewModel(item.Page, () => WriteFromEditor(id, item.Page),
            new PageEditorContext { Definition = _definition, Modality = _modality, ProblemsTimer = _timers?.Invoke(), DraftProblems = DraftProblems, Published = Published },
            Scope?.IsLayer == true && item.Origin == PageOrigin.RemovedInLayer,
            Scope?.IsLayer == true ? Scope.BasePage(id) : null, Scope?.IsLayer == true);
    }

    /// <summary>Copies the page under a new unique id; formulas that name the old id are rewritten.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate()
    {
        if (SelectedPage is not { } item || Scope is null) return;
        var copy = TestPageCopier.Clone(item.Page);
        copy.Id = TestPageCopier.Unique(item.Page.Id, Scope.Pages.Select(p => p.Page.Id));
        copy.Name = item.Page.Name + " copy";
        TestPageCopier.Rewrite(new SuiteTest(), new[] { copy }, new Dictionary<string, string> { ["data." + item.Page.Id] = "data." + copy.Id });
        if (!Write(copy.Id, copy)) return;
        SelectedPage = Pages.FirstOrDefault(p => p.Page.Id == copy.Id);
    }

    /// <summary>Removes the page. A page whose tests have stored results asks first.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Remove()
    {
        if (SelectedPage is not { } item || Scope is null) return;
        var tests = _definition?.Tests ?? new List<SuiteTest>();
        var users = Readers(item.Page).Concat(item.Page.Test is { } owner ? new[] { owner } : Array.Empty<string>()).Distinct(StringComparer.Ordinal).ToList();
        var ids = tests.Where(t => users.Contains(t.Id, StringComparer.Ordinal)).SelectMany(t => ResolvedSuite.IdSet(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var (results, units) = ids.Count == 0 ? (0, 0) : Count(ids);
        if (results > 0)
        {
            RemoveConfirmText = $"{results.Plural("result")} across {units.Plural("unit")} have stored values on this page; they stay readable in the versions they were made under.";
            _removeId = item.Page.Id;
            IsConfirmingRemove = true;
            return;
        }
        Write(item.Page.Id, null);
    }

    /// <summary>Answers the Remove question with yes.</summary>
    [RelayCommand]
    private void ConfirmRemove()
    {
        var id = _removeId;
        IsConfirmingRemove = false; _removeId = null;
        if (id is not null) Write(id, null);
    }

    /// <summary>Answers the Remove question with no.</summary>
    [RelayCommand]
    private void CancelRemove() { IsConfirmingRemove = false; _removeId = null; }

    /// <summary>Clears the owner (<c>test</c>) so every test can read the page. Not in a layer (S420).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeOwner))]
    private void MakeShared()
    {
        if (SelectedPage is not { } item || item.Page.Test is null) return;
        var edited = TestPageCopier.Clone(item.Page); edited.Test = null;
        Write(item.Page.Id, edited);
    }

    /// <summary>Makes the page owned by a test. Allowed when no test reads it or the owner is the only reader; else F221. Not in a layer (S420).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeOwner))]
    private void MakeOwnedBy(string? testId)
    {
        if (SelectedPage is not { } item || string.IsNullOrWhiteSpace(testId)) return;
        var other = Readers(item.Page).Where(r => !string.Equals(r, testId, StringComparison.Ordinal)).OrderBy(r => r, StringComparer.Ordinal).FirstOrDefault();
        if (other is not null) { Notice = FormulaError.OwnedPage(item.Page.Id, testId, other, 0, 0).Message; return; }
        var edited = TestPageCopier.Clone(item.Page); edited.Test = testId;
        Write(item.Page.Id, edited);
    }

    /// <summary>In a layer: drops the layer's change to the page (the base page returns).</summary>
    [RelayCommand(CanExecute = nameof(CanRevert))]
    private void RevertToBase()
    {
        if (SelectedPage is not { } item || Scope?.BasePage(item.Page.Id) is not { } basePage) return;
        Write(item.Page.Id, TestPageCopier.Clone(basePage));
    }

    private bool CanRevert() => HasSelection() && Scope is { IsLayer: true };
}
