using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

public partial class TestSessionEditorViewModel
{
    public static Func<IDraftTimer?>? TimerFactory { get; set; }
    private readonly Dictionary<string, LoadedPage> _pageRevisions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PageSlots> _pageSlots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _pageReaders = new(StringComparer.Ordinal);
    private IDraftTimer? _pageTimer;
    private bool _pagePending;
    private bool _previewPagesReadOnly;
    private Action? _pageUndo;
    private string _staticSuiteNotices = string.Empty;
    public ObservableCollection<InputPageViewModel> InputPages { get; } = new();
    public ObservableCollection<PageConflictViewModel> PageConflicts { get; } = new();
    public bool HasPageConflicts => PageConflicts.Count > 0;
    public IEnumerable<RecordedPageData> ArchivedPageData => _archived.Where(r => !r.LeftOutByRules && r.Inputs.Keys.Any(k => k.StartsWith('@')))
        .Select(r => new RecordedPageData(r.TestName, string.Join("\n", r.Inputs.Where(p => p.Key.StartsWith('@')).Select(p => p.Key + ": " + p.Value))));
    private bool CanCompletePages() => !HasPageConflicts;

    private void InitPages(TestSession session)
    {
        if (_suite is null || _suite.Pages.Count == 0 && _suite.TestList.All(t => string.IsNullOrWhiteSpace(t.Applies))) return;
        _staticSuiteNotices = string.Join("\n", _suiteNoticeLines);
        var analysis = PageReadAnalysis.Analyze(_suite.Pages, _suite.TestList);
        _readAnalysis = analysis;
        foreach (var entry in Tests)
            if (session.Results.FirstOrDefault(r => r.TestId == entry.Definition.Id) is { } stored)
                foreach (var (key, value) in stored.Inputs.Where(p => p.Key.StartsWith('@'))) entry.StoredPageKeys[key] = value;
        foreach (var definition in _suite.Pages)
        {
            var loaded = PageRevisions.Load(session.CountedResults.ToList(), definition.Id);   // not a row kept for a left-out test
            var page = new InputPageViewModel(definition, loaded.Keys, IsReadOnly || loaded.Conflict);
            _pageRevisions[definition.Id] = loaded;
            InputPages.Add(page);
            var readers = definition.Test is { } owner ? new HashSet<string>(new[] { owner }, StringComparer.Ordinal) : analysis.Readers[definition.Id];
            _pageReaders[definition.Id] = new HashSet<string>(analysis.Readers[definition.Id], StringComparer.Ordinal);
            _pageReaders[definition.Id].UnionWith(readers);
            foreach (var entry in Tests.Where(t => readers.Contains(t.Definition.Id))) entry.Pages.Add(page);
            // Data Entry lists only the pages a test of this session reads: an edit to any other page would be saved under no test.
            var read = Tests.Any(t => readers.Contains(t.Definition.Id));
            if (read) DataEntryPages.Add(page);
            page.Changed += PageChanged;
            page.UndoRecorded += undo => _pageUndo = undo;
            page.SessionUndo = () => { var undo = _pageUndo; _pageUndo = null; undo?.Invoke(); };
            if (loaded.Conflict && read)
            {
                var conflict = new PageConflictViewModel(page, loaded, index => ResolvePageConflict(page, index));
                PageConflicts.Add(conflict);
            }
        }
        foreach (var entry in Tests) entry.RefreshPageVisibility();
        foreach (var page in InputPages)
            foreach (var table in page.Tables) { table.ExportTestId = ExportTestId(page); table.ExportPageId = page.Definition.Id; }
        _pageTimer =(TimerFactory ?? SuiteDraftViewModel.TimerFactory)?.Invoke();
        if (_pageTimer is not null) _pageTimer.Tick += PageTimerTick;
        RebuildPageSlots();
        foreach (var entry in Tests.Where(t => t.NotPerformed && t.SuiteTest is not null &&
                     session.Results.FirstOrDefault(r => r.TestId == t.Definition.Id)?.Inputs.GetValueOrDefault(":markedNotPerformed") != "true"))
        {
            var computed = SuiteTestEvaluator.Evaluate(entry.SuiteTest!, entry.Values(), _suite.Constants,
                unit: _unitAttributes, leftOut: _suite.LeftOutIds, pages: _pageSlots, evaluatePages: false, rules: Rules);
            if (computed.NotApplicable) entry.NotPerformed = false;
        }
        RefreshPageLocks();
        InitDataEntry();
    }
    public bool HasInputPages => InputPages.Count > 0;

    /// <summary>A test was marked or unmarked Not performed: its own pages lock or unlock.</summary>
    internal void RefreshAllPageVisibility()
    {
        foreach (var entry in Tests) entry.RaisePageVisibility();
        RefreshPageLocks();
    }
    /// <summary>Picks the export folder (full path, or null to cancel). Set by the view.</summary>
    public Func<Task<string?>>? FolderPicker { get; set; }
    /// <summary>Asks once what to do with CSV files that already exist (argument = their names). Set by the view; null counts as Cancel.</summary>
    public Func<IReadOnlyList<string>, Task<ExistingFileChoice>>? ExistingFilesChooser { get; set; }

    // A shared page is exported under the first test (suite order) that reads it (E§5.7).
    private string ExportTestId(InputPageViewModel page) =>
        page.Definition.Test ?? Tests.FirstOrDefault(t => t.Pages.Contains(page))?.Definition.Id ?? "page";

    /// <summary>Writes every table of every input page into a folder, one file per table (E§5.7). Works when read-only; no audit row.</summary>
    [RelayCommand]
    private async Task ExportInputPages()
    {
        if (FolderPicker is null || InputPages.Count == 0) return;
        var written = new List<string>();
        var failure = await AttemptAsync(async () =>
        {
            var folder = await FolderPicker();
            if (string.IsNullOrEmpty(folder)) return;
            var names = new List<string>();
            var contents = new List<byte[]>();
            foreach (var page in InputPages)
            {
                var testId = ExportTestId(page);
                foreach (var table in page.Tables)
                {
                    names.Add(PageCsvFiles.FileName(testId, page.Definition.Id, table.Definition.Id));
                    contents.Add(PageCsvText.ToBytes(PageCsvText.Build(PageCsvRows.Table(table))));
                }
                if (page.Cells.Count > 0)
                {
                    names.Add(PageCsvFiles.CellsFileName(testId, page.Definition.Id));
                    contents.Add(PageCsvText.ToBytes(PageCsvText.Build(PageCsvRows.PageCells(page))));
                }
            }
            var unique = PageCsvFiles.MakeUnique(names);
            var files = unique.Select((n, i) => (Name: n, Bytes: contents[i])).ToList();
            var replace = false;
            if (PageCsvFiles.Existing(folder, unique) is { Count: > 0 } existing)
            {
                var choice = ExistingFilesChooser is null ? ExistingFileChoice.Cancel : await ExistingFilesChooser(existing);
                if (choice == ExistingFileChoice.Cancel) return;
                replace = choice == ExistingFileChoice.ReplaceAll;
            }
            // One file per call, so a failure part-way still reports the files already written.
            foreach (var file in files) written.AddRange(PageCsvFiles.WriteAll(folder, new[] { file }, replace));
        }, "Could not save the CSV files.");
        if (failure is not null)
        {
            InfoMessage = written.Count == 0 ? failure : failure + " Files saved before the error: " + string.Join(", ", written.Select(System.IO.Path.GetFileName));
            NotifyUser("Export Input Pages", InfoMessage, success: false);
        }
        else if (written.Count > 0)
        {
            InfoMessage = written.Count.Plural("file saved", "files saved");
            NotifyUser("Export Input Pages", InfoMessage);
        }
    }

    private void PageChanged()
    {
        _pagePending = true;
        if (_pageTimer is null) PageTimerTick();
        else _pageTimer.Start(TimeSpan.FromMilliseconds(100));
    }
    private void PageTimerTick()
    {
        _pageTimer?.Stop();
        if (!_pagePending) return;
        _pagePending = false;
        EvaluateAll();
        if (HasMissingFeatures) RefreshMissingFeatures();   // the readings of a test that does not apply may have gone or come
    }

    /// <summary>Works out every test again, in dependency order, from what is entered now.</summary>
    private void EvaluateAll()
    {
        RebuildPageSlots();
        if (_graph is not null) foreach (var id in _graph.Order.Concat(_graph.Unordered)) EvaluateSuiteEntry(id);
        UpdatePageDisplay(); UpdateSummary();
    }
    private void RebuildPageSlots()
    {
        _pageSlots.Clear();
        foreach (var page in InputPages) if (!_pageRevisions[page.Definition.Id].Conflict)
            _pageSlots[page.Definition.Id] = PageSlots.From(page.Definition, page.Entries());
        if (_suite is not null) PageEvaluator.Evaluate(_pageSlots, _suite.TestList, _suite.Constants, _unitAttributes, Rules, everyItem: true);
    }
    /// <summary>Shows the page values and the results again; <paramref name="changedTests"/> as <see cref="RefreshCardData"/>.</summary>
    private void UpdatePageDisplay(IReadOnlyCollection<string>? changedTests = null)
    {
        foreach (var page in InputPages)
            if (_pageSlots.TryGetValue(page.Definition.Id, out var slots)) page.Show(slots);
        foreach (var entry in Tests)
            foreach (var page in entry.Pages) page.Mark(entry.SuiteResult?.Error);
        RefreshCardData(changedTests);
        RefreshUncertainty(changedTests);
        if (InputPages.Count == 0 && Tests.All(t => string.IsNullOrWhiteSpace(t.SuiteTest?.Applies))) return;
        SetSuiteNotices(_staticSuiteNotices.Split('\n').Concat(Tests.Select(t => t.SuiteResult?.Notice ?? string.Empty)));
    }
    internal void ResolvePageConflict(InputPageViewModel page, int versionIndex)
    {
        if (IsReadOnly || !_pageRevisions[page.Definition.Id].Conflict) return;
        var keys = _pageRevisions[page.Definition.Id].Resolve(versionIndex);
        page.IsReadOnly = IsReadOnly;   // unlocked just to take the chosen content; the locks are applied again below
        page.SetContent(keys);
        var conflict = PageConflicts.First(c => ReferenceEquals(c.Page, page));
        PageConflicts.Remove(conflict);
        RefreshPageLocks();   // the other locks (Not performed, preview) still apply
        OnPropertyChanged(nameof(HasPageConflicts)); OnPropertyChanged(nameof(ShowPageConflictHint)); CompleteCommand.NotifyCanExecuteChanged(); FinishCommand.NotifyCanExecuteChanged();
        PageChanged();
    }
    internal void AppendPageValues(TestEntryViewModel entry, Dictionary<string, string?> values)
    {
        foreach (var pair in entry.StoredPageKeys) values[pair.Key] = pair.Value;
        foreach (var page in entry.Pages)
        {
            if (_pageRevisions[page.Definition.Id].Conflict) continue;
            foreach (var key in values.Keys.Where(page.KnownKey).ToArray()) values.Remove(key);
            foreach (var pair in page.ToKeys()) values[pair.Key] = pair.Value;
        }
        if (entry.Pages.Count > 0 || entry.SuiteTest?.Applies is not null)
            if (entry.NotPerformed) values[":markedNotPerformed"] = "true";
    }
    internal void RefreshPageLocks()
    {
        foreach (var page in InputPages)
        {
            var owner = Tests.FirstOrDefault(t => t.Definition.Id == page.Definition.Test);
            page.IsReadOnly = IsReadOnly || _previewPagesReadOnly || _pageRevisions[page.Definition.Id].Conflict || owner?.NotPerformed == true;
            page.NotPerformedNote = owner?.NotPerformed == true ? $"Not performed: {owner.Name}" : string.Empty;
        }
    }
    internal void MakePreviewPagesReadOnly()
    {
        _previewPagesReadOnly = true;
        RefreshPageLocks();
        OnPropertyChanged(nameof(CanUseFocusMode));
    }
    private void PreparePageSave(TestSession session)
    {
        if (IsTrial) return;
        foreach (var page in InputPages)
        {
            var loaded = _pageRevisions[page.Definition.Id];
            if (loaded.Conflict) continue;
            var owner = Tests.FirstOrDefault(t => t.Definition.Id == page.Definition.Test);
            var hidden = owner?.NotPerformed == true;
            var content = page.ToKeys();
            foreach (var entry in Tests.Where(t => t.Pages.Contains(page)))
            {
                var result = session.Results.First(r => r.TestId == entry.Definition.Id);
                foreach (var key in result.Inputs.Keys.Where(page.KnownKey).ToArray()) result.Inputs.Remove(key);
                foreach (var (key, value) in content) result.Inputs[key] = value;
                if (!hidden) result.Inputs[PageKeys.Revision(page.Definition.Id)] = PageRevisions.NextRevision(loaded).ToString(CultureInfo.InvariantCulture);
            }
        }
    }
    private void RecordPageSave(TestSession session)
    {
        foreach (var page in InputPages)
        {
            var owner = Tests.FirstOrDefault(t => t.Definition.Id == page.Definition.Test);
            if (Tests.Any(t => t.Pages.Contains(page))) _pageRevisions[page.Definition.Id].Written(
                page.ToKeys(), owner?.NotPerformed == true);
        }
        foreach (var entry in Tests)
        {
            entry.StoredPageKeys.Clear();
            foreach (var pair in session.Results.First(r => r.TestId == entry.Definition.Id).Inputs.Where(p => p.Key.StartsWith('@')))
                entry.StoredPageKeys[pair.Key] = pair.Value;
        }
    }
    /// <summary>Fills the empty page cells as Start from last copies pages; returns the count, the notice and the tests copied from.</summary>
    private (int Count, string Notice, IReadOnlyList<TestSession> Sources) FillPreviousPages(LatestResults latest)
    {
        if (_suite is null || InputPages.Count == 0) return (0, string.Empty, Array.Empty<TestSession>());
        var target = new TestSession { Results = Tests.Select(t => new TestResult { TestId = t.Definition.Id }).ToList() };
        var copiedFrom = TestSessionFactory.CopyPages(latest.PageSources, target, _suite);
        var keys = target.Results.SelectMany(r => r.Inputs).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First().Value);
        var count = 0;
        var sources = new List<TestSession>();
        foreach (var page in InputPages)
        {
            var before = page.ToKeys();
            page.Replace(keys, emptyOnly: true);
            var added = page.ToKeys().Count(p => !before.ContainsKey(p.Key));
            count += added;
            if (added > 0 && copiedFrom.TryGetValue(page.Definition.Id, out var pageSources)) sources.AddRange(pageSources);
        }
        return (count, target.StartNotice ?? string.Empty, sources);
    }
    private void StopPageTimer()
    {
        _pageTimer?.Stop();
        if (_pageTimer is not null) _pageTimer.Tick -= PageTimerTick;
    }
}

public sealed record RecordedPageData(string Name, string Text);

public sealed class PageConflictViewModel
{
    public PageConflictViewModel(InputPageViewModel page, LoadedPage loaded, Action<int> resolve)
    {
        Page = page;
        Versions = loaded.Versions.Select((v, i) => new PageConflictVersion(i, v,
            loaded.Versions.Count == 2 ? (i == 0 ? "Keep This" : "Keep Other") : "Keep Version " + (i + 1), resolve)).ToList();
    }
    public InputPageViewModel Page { get; }
    public string Name => Page.Name;
    public IReadOnlyList<PageConflictVersion> Versions { get; }
}

public sealed class PageConflictVersion
{
    public PageConflictVersion(int index, PageVersion version, string label, Action<int> resolve)
    {
        Label = label;
        Source = string.Join(" · ", new[] { version.Time?.ToString("g", CultureInfo.CurrentCulture), version.Computer }.Where(s => !string.IsNullOrEmpty(s)));
        Content = string.Join("\n", version.Keys.Where(p => PageKeys.TryParse(p.Key, out var k) && !k.IsRevision).Select(p => p.Key + ": " + p.Value));
        KeepCommand = new RelayCommand(() => resolve(index));
    }
    public string Label { get; }
    public string Source { get; }
    public string Content { get; }
    public IRelayCommand KeepCommand { get; }
}

public partial class TestEntryViewModel
{
    public ObservableCollection<InputPageViewModel> Pages { get; } = new();
    internal Dictionary<string, string?> StoredPageKeys { get; } = new(StringComparer.Ordinal);
    public string RecordedPageText => string.Join("\n", RecordedPageData.Select(p => ReadablePageKey(p.Key) + " = " + p.Value));

    /// <summary>A stored page key in plain words: "@page.table.value#1" becomes "page › table › value (row 1)".</summary>
    public static string ReadablePageKey(string key)
    {
        var text = key.TrimStart('@');
        string? row = null;
        var hash = text.LastIndexOf('#');
        if (hash >= 0)
        {
            row = text[(hash + 1)..];
            text = text[..hash];
        }
        var path = string.Join(" › ", text.Split('.', StringSplitOptions.RemoveEmptyEntries));
        return row is { Length: > 0 } ? $"{path} (row {row})" : path;
    }
    public string AppliesNotice => SuiteResult?.NotApplicable != true ? SuiteResult?.Notice ?? string.Empty : string.Empty;
    public IEnumerable<KeyValuePair<string, string?>> RecordedPageData => StoredPageKeys.Where(p =>
        !Pages.Any(page => page.KnownKey(p.Key) || p.Key == PageKeys.Revision(page.Definition.Id)));
    public bool HasRecordedPageData => RecordedPageData.Any();
    internal void RefreshPageVisibility()
    {
        _owner.RefreshPageLocks();
        RaisePageVisibility();
    }

    internal void RaisePageVisibility()
    {
        OnPropertyChanged(nameof(RecordedPageData)); OnPropertyChanged(nameof(HasRecordedPageData)); OnPropertyChanged(nameof(RecordedPageText));
    }
}
