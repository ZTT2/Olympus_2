using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using ShadUI;
using ContentImageStore = Olympus_2.Services.ContentImageStore;
using Units = Olympus_2.Models.Units;

namespace Olympus_2.ViewModels;

/// <summary>
/// One choice in the walkthrough preview's unit picker: a make and model whose manufacturer notes the preview shows as the
/// physicist will see them. <see cref="NoUnit"/> has neither, so every manufacturer note shows under "Other manufacturers".
/// </summary>
/// <param name="Make">The make; empty for <see cref="NoUnit"/>.</param>
/// <param name="Model">The model; empty when only the make is known.</param>
/// <param name="Label">The text the picker shows.</param>
public sealed record WalkthroughPreviewUnit(string Make, string Model, string Label)
{
    /// <summary>The "No unit" choice.</summary>
    public static WalkthroughPreviewUnit NoUnit { get; } = new(string.Empty, string.Empty, "No unit");

    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>
/// What the test form needs to know about its draft: the definition (suite constants and the other tests), the suite's modality
/// (the unit attributes a condition may read), which tests exist in a published suite version, and how to count stored results.
/// </summary>
public sealed class TestEditorContext
{
    /// <summary>The draft suite definition the test belongs to; null checks a condition against the test alone.</summary>
    public SuiteDefinition? Definition { get; init; }

    /// <summary>The suite's modality, for the unit attribute keys; null allows only make, model and serial.</summary>
    public string? Modality { get; init; }

    /// <summary>True when the test exists in a published (or retired) suite version, so its id is locked and Rename… applies.</summary>
    public Func<SuiteTest, bool> IsPublished { get; init; } = _ => false;

    /// <summary>Counts the stored results and units that carry any id of an id set; null counts through <see cref="TestManager.CountStoredResults"/> for the suite's <see cref="Modality"/>.</summary>
    public Func<IReadOnlyCollection<string>, (int Results, int Units)>? CountResults { get; init; }

    /// <summary>
    /// The timer that delays the Problems strip until 300 ms after the last change (supplied by the page; tests inject a fake).
    /// Null refreshes the strip immediately after every change.
    /// </summary>
    public IDraftTimer? ProblemsTimer { get; init; }

    /// <summary>The makes the walkthrough editor's make boxes offer; null takes the makes of existing units of the suite's modality and of the draft's override layers.</summary>
    public IReadOnlyList<string>? KnownMakes { get; init; }

    /// <summary>The models the walkthrough editor's model boxes offer for a make; null takes the models of existing units of the suite's modality and of the draft's override layers.</summary>
    public Func<string, IReadOnlyList<string>>? ModelsForMake { get; init; }

    /// <summary>The store the walkthrough editor writes step images to; null means the store for <c>TestSuites/images</c>.</summary>
    public ContentImageStore? ImageStore { get; init; }

    /// <summary>The existing units of the suite's modality (their makes and models feed the walkthrough editor's suggestions and its preview's unit picker); null lists them from the database.</summary>
    public Func<IReadOnlyList<Units>>? UnitSource { get; init; }

    /// <summary>the page's dialog manager; null disables the expand command.</summary>
    public Func<ShadUI.DialogManager?>? DialogProvider { get; init; }
}

/// <summary>
/// The test form: edits one <see cref="SuiteTest"/> in place. The same form serves the base draft and, later, a test of a
/// resolved suite edited in an override layer: pass the base values as <see cref="BaseTest"/> and the form shows
/// them beside each field (<see cref="ShowBase"/>, <see cref="IsChanged"/>).
/// </summary>
public sealed partial class TestEditorViewModel : ObservableObject, IDisposable
{
    private IDraftTimer? _previewTimer;
    private bool _disposed;

    /// <summary>True once the page has replaced this form and called <see cref="Dispose"/> (for tests).</summary>
    internal bool IsDisposed => _disposed;
    private readonly List<Task> _previewReads = new();
    private static readonly Regex IdPattern = new("^[a-z][A-Za-z0-9]*$", RegexOptions.Compiled);
    private readonly Action _changed;
    private readonly TestEditorContext? _context;

    /// <summary>How long after the last change the Problems strip is refreshed.</summary>
    private static readonly TimeSpan ProblemsDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>The suite test being edited (the model object, edited in place).</summary>
    public SuiteTest Test { get; }

    /// <summary>The base values of the same test, or null when there is nothing to compare with.</summary>
    public SuiteTest? BaseTest { get; }

    /// <summary>The inputs grid rows.</summary>
    public ObservableCollection<InputRowViewModel> Inputs { get; } = new();

    /// <summary>The input selected in the grid, for Remove Input.</summary>
    [ObservableProperty] private InputRowViewModel? _selectedInput;

    /// <summary>
    /// Creates the form; <paramref name="changed"/> runs after every edit. <paramref name="previewTimer"/> debounces the walkthrough
    /// preview by 300 ms for a form that has no page Problems timer (a layer scope or library form); null rebuilds it after every edit.
    /// </summary>
    public TestEditorViewModel(SuiteTest test, Action changed, SuiteTest? baseTest = null, TestEditorContext? context = null, IDraftTimer? previewTimer = null)
    {
        Test = test;
        BaseTest = baseTest;
        _changed = changed;
        _context = context;
        foreach (var i in test.Inputs) Inputs.Add(new InputRowViewModel(i, InputEdited));
        QuickFillInput = Inputs.FirstOrDefault();
        Preview = new LivePreviewViewModel(test, context?.Definition, context?.Modality);
        test.Walkthrough ??= new TestWalkthrough();
        Walkthrough = new WalkthroughEditorViewModel(test.Walkthrough, WalkthroughEdited, new WalkthroughEditorContext
        {
            KnownMakes = context?.KnownMakes ?? new LazyList<string>(MakesOfUnits),
            ModelsForMake = context?.ModelsForMake ?? ModelsOfUnits,
            ImageStore = context?.ImageStore
        });
        _previewUnits = new LazyList<WalkthroughPreviewUnit>(BuildPreviewUnits);
        RebuildWalkthroughPreview();
        if (context?.ProblemsTimer is { } timer) timer.Tick += OnProblemsTick;
        else if (previewTimer != null)
        {
            // No page timer (a layer scope or library editor): the preview gets its own 300 ms debounce, as the Problems strip has.
            _previewTimer = previewTimer;
            previewTimer.Tick += OnPreviewTick;
        }
        RefreshProblems();
    }

    /// <summary>
    /// Stops the form's timers and lets go of the preview's pictures. The page that owns the form calls this when it replaces the form
    /// (another test selected, an Undo, a new scope), so a pending tick or picture read never touches a form that is gone.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_context?.ProblemsTimer is { } timer)
        {
            timer.Stop();
            timer.Tick -= OnProblemsTick;
        }
        if (_previewTimer is { } own)
        {
            own.Stop();
            own.Tick -= OnPreviewTick;
        }
        _walkthroughPreview?.ReleaseImages();
        Walkthrough.ReleaseImages();
    }

    /// <summary>Every picture file read the form has started on the thread pool, as one task (finished when none is running); pure pool work, so tests may wait on it.</summary>
    internal Task PoolReads
    {
        get
        {
            var reads = _previewReads.ToList();
            reads.AddRange(Walkthrough.Steps.Select(s => s.PoolRead));
            return Task.WhenAll(reads.Select(r => r.ContinueWith(_ => { }, TaskScheduler.Default)));
        }
    }

    // ------------------------------------------------------------------ walkthrough

    private readonly LazyList<WalkthroughPreviewUnit> _previewUnits;
    private IReadOnlyList<Units>? _unitCatalog;
    private WalkthroughEntryViewModel? _walkthroughPreview;

    /// <summary>The walkthrough editor over the test's walkthrough: purpose, equipment, steps with step images, notes and manufacturer notes.</summary>
    public WalkthroughEditorViewModel Walkthrough { get; }

    /// <summary>The testing dialog's own walkthrough entry for this test, as the physicist will see it for the chosen unit; rebuilt after every edit, and when the unit changes.</summary>
    public WalkthroughEntryViewModel? WalkthroughPreview => _walkthroughPreview;

    /// <summary>The choices of the preview's unit picker: "No unit", then each make and model of existing units of the suite's modality (and of the draft's override layers).</summary>
    public IReadOnlyList<WalkthroughPreviewUnit> PreviewUnits => _previewUnits;

    /// <summary>The unit whose manufacturer notes the preview shows; "No unit" lists every manufacturer note under "Other manufacturers".</summary>
    [ObservableProperty] private WalkthroughPreviewUnit? _selectedPreviewUnit = WalkthroughPreviewUnit.NoUnit;

    /// <summary>The Fit To Tablet Width toggle: when on, the preview is <see cref="PreviewWidth"/> wide, so the physicist's tablet layout can be checked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewWidth))]
    private bool _fitToTabletWidth;

    /// <summary>The width of the preview in pixels: 768 when Fit To Tablet Width is on, otherwise NaN (as wide as the form).</summary>
    public double PreviewWidth => FitToTabletWidth ? TabletWidth : double.NaN;

    /// <summary>The width of the preview with Fit To Tablet Width on.</summary>
    public const double TabletWidth = 768;

    partial void OnSelectedPreviewUnitChanged(WalkthroughPreviewUnit? value) => RebuildWalkthroughPreview();

    private void WalkthroughEdited()
    {
        LastEditedField = "Walkthrough";
        Edited();
    }

    /// <summary>Rebuilds the preview entry from the test, the chosen unit and the draft's suite constants, and starts loading its step images.</summary>
    private void RebuildWalkthroughPreview()
    {
        if (_disposed) return;
        var chosen = SelectedPreviewUnit ?? WalkthroughPreviewUnit.NoUnit;
        var unit = new Units { Make = Blank(chosen.Make), Model = Blank(chosen.Model), Modality = _context?.Modality };
        var entry = WalkthroughEntryViewModel.ForPreview(Test, unit, _context?.Definition?.Constants ?? new List<SuiteConstant>(), Walkthrough.ImageStore);
        var old = _walkthroughPreview;
        _walkthroughPreview = entry;
        old?.ReleaseImages();
        OnPropertyChanged(nameof(WalkthroughPreview));
        _ = entry.LoadImagesAsync();
        _previewReads.RemoveAll(r => r.IsCompleted);
        _previewReads.Add(entry.PoolRead);
    }

    /// <summary>The existing units of the suite's modality (listed once, only when asked for; none when they cannot be listed).</summary>
    private IReadOnlyList<Units> UnitCatalog()
    {
        if (_unitCatalog != null) return _unitCatalog;
        IReadOnlyList<Units> units = _context?.UnitSource is { } source ? source() : (Preview?.UnitChoices.Select(c => c.Unit).ToList() ?? new List<Units>());
        return _unitCatalog = units;
    }

    /// <summary>The make and model pairs the walkthrough editor offers: those of existing units and those named by the draft's override layers.</summary>
    private IEnumerable<(string Make, string Model)> KnownMakeModels()
    {
        foreach (var u in UnitCatalog())
            if (!string.IsNullOrWhiteSpace(u.Make)) yield return (u.Make.Trim(), u.Model?.Trim() ?? string.Empty);
        foreach (var layer in _context?.Definition?.Overrides ?? new List<OverrideLayer>())
            if (!string.IsNullOrWhiteSpace(layer.Make)) yield return (layer.Make.Trim(), layer.Model?.Trim() ?? string.Empty);
    }

    private IReadOnlyList<string> MakesOfUnits() => KnownMakeModels().Select(p => p.Make)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();

    private IReadOnlyList<string> ModelsOfUnits(string make) => KnownMakeModels()
        .Where(p => p.Model.Length > 0 && string.Equals(p.Make, make.Trim(), StringComparison.OrdinalIgnoreCase)).Select(p => p.Model)
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.CurrentCultureIgnoreCase).ToList();

    private IReadOnlyList<WalkthroughPreviewUnit> BuildPreviewUnits()
    {
        var list = new List<WalkthroughPreviewUnit> { WalkthroughPreviewUnit.NoUnit };
        list.AddRange(KnownMakeModels().Distinct()
            .Select(p => new WalkthroughPreviewUnit(p.Make, p.Model, p.Model.Length == 0 ? p.Make : $"{p.Make} {p.Model}"))
            .GroupBy(u => u.Label, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(u => u.Label, StringComparer.CurrentCultureIgnoreCase));
        return list;
    }

    /// <summary>A list whose items are worked out the first time it is read, so a form that never looks at the suggestions never lists the units.</summary>
    private sealed class LazyList<T> : IReadOnlyList<T>
    {
        private readonly Func<IReadOnlyList<T>> _load;
        private IReadOnlyList<T>? _items;

        public LazyList(Func<IReadOnlyList<T>> load) => _load = load;

        private IReadOnlyList<T> Items => _items ??= _load();

        public int Count => Items.Count;

        public T this[int index] => Items[index];

        public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>The property name of the last edit made through the form (for example "Formula"), "Inputs" for an input grid edit; null before any edit. The draft editor coalesces undo entries by it.</summary>
    public string? LastEditedField { get; private set; }

    /// <summary>The live preview of the test: its entry form with sample values and the result it gives.</summary>
    public LivePreviewViewModel? Preview { get; }

    /// <summary>The problems of the draft that concern this test, errors first; refreshed 300 ms after the last change.</summary>
    public ObservableCollection<SuiteProblem> Problems { get; } = new();

    /// <summary>True when <see cref="Problems"/> is not empty.</summary>
    public bool HasProblems => Problems.Count > 0;

    /// <summary>
    /// Validates the draft and lists the problems that concern this test, errors first. Only clears the list when the
    /// form has no draft definition (a test edited in an override layer).
    /// </summary>
    public void RefreshProblems()
    {
        Problems.Clear();
        if (_context?.Definition is { } definition)
        {
            var all = SuiteValidator.Validate(definition, null, null, _context.Modality, null, SuiteManager.StepImageExists);
            foreach (var p in all
                         .Where(p => p.TestId != null && string.Equals(p.TestId, Test.Id, StringComparison.OrdinalIgnoreCase))
                         .OrderBy(p => p.Severity == ProblemSeverity.Error ? 0 : p.Severity == ProblemSeverity.Warning ? 1 : 2))
                Problems.Add(p);
        }
        OnPropertyChanged(nameof(HasProblems));
    }

    private void OnProblemsTick()
    {
        _context?.ProblemsTimer?.Stop();
        if (_disposed) return;
        RefreshProblems();
        RebuildWalkthroughPreview();
    }

    private void OnPreviewTick()
    {
        _previewTimer?.Stop();
        RebuildWalkthroughPreview();
    }

    private void InputEdited()
    {
        LastEditedField = "Inputs";
        Edited();
    }

    /// <summary>True when base values are shown beside the fields.</summary>
    public bool ShowBase => BaseTest != null;

    private void Edited()
    {
        OnPropertyChanged(string.Empty);
        QuickFillCommand.NotifyCanExecuteChanged();
        AddInputPageCommand.NotifyCanExecuteChanged();
        RemoveOwnedPageCommand.NotifyCanExecuteChanged();
        _changed();
        if (_context?.ProblemsTimer is { } timer) timer.Start(ProblemsDelay);
        else
        {
            RefreshProblems();
            if (_previewTimer is { } own) own.Start(ProblemsDelay);   // debounced like the Problems strip
            else RebuildWalkthroughPreview();
        }
        Preview?.Refresh();
    }

    private void Set<T>(T current, T value, Action<T> apply, [CallerMemberName] string? field = null)
    {
        if (Equals(current, value)) return;
        apply(value);
        LastEditedField = field;
        Edited();
    }

    private SuiteLimits Limits() => Test.Limits ??= new SuiteLimits();

    private static string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;

    /// <summary>The test id (identity across suite versions). Locked once the test is in a published suite version: use Rename….</summary>
    public string Id { get => Test.Id; set { if (!IsIdLocked) Set(Test.Id, value ?? string.Empty, v => Test.Id = v); } }

    /// <summary>True when the test exists in a published suite version, so its id changes only through <see cref="RenameCommand"/>.</summary>
    public bool IsIdLocked => _context?.IsPublished(Test) == true;

    /// <summary>True when the id box is editable (the test was never published).</summary>
    public bool IsIdEditable => !IsIdLocked;

    /// <summary>The test name.</summary>
    public string Name { get => Test.Name; set => Set(Test.Name, value ?? string.Empty, v => Test.Name = v); }

    /// <summary>The section the test is listed under.</summary>
    public string Section { get => Test.Section; set => Set(Test.Section, value ?? string.Empty, v => Test.Section = v); }

    /// <summary>True for a checklist, false for a numeric test.</summary>
    public bool IsChecklist
    {
        get => Test.IsChecklist;
        set => Set(Test.IsChecklist, value, v => Test.Kind = v ? SuiteTest.Checklist : SuiteTest.Numeric);
    }

    /// <summary>The kinds the Kind box offers.</summary>
    public static IReadOnlyList<string> KindChoices { get; } = new[] { "Numeric", "Informational", "Checklist" };

    /// <summary>
    /// The test kind as shown ("Numeric", "Informational", "Checklist"); the stored kind is the lower-case word. Choosing
    /// Informational clears the limits, because an informational test has none.
    /// </summary>
    public string Kind
    {
        get => Test.Kind.Length == 0 ? "Numeric" : char.ToUpperInvariant(Test.Kind[0]) + Test.Kind[1..].ToLowerInvariant();
        set
        {
            var stored = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (stored is not (SuiteTest.Numeric or SuiteTest.Informational or SuiteTest.Checklist)) return;
            if (string.Equals(Test.Kind, stored, StringComparison.OrdinalIgnoreCase)) return;
            Test.Kind = stored;
            if (stored == SuiteTest.Informational) Test.Limits = null;
            LastEditedField = nameof(Kind);
            Edited();
        }
    }

    /// <summary>True for a numeric or informational test (shows the formula, unit and decimals).</summary>
    public bool IsNumeric => !Test.IsChecklist;

    /// <summary>True for an informational test (inputs and a formula, no limits; its result is Recorded).</summary>
    public bool IsInformational => Test.IsInformational;

    /// <summary>True when the limits fields are shown: a numeric test only.</summary>
    public bool HasLimits => !Test.IsChecklist && !Test.IsInformational;

    /// <summary>The condition (<c>when</c>): a yes or no formula over unit attributes and suite constants; empty means always included.</summary>
    public string Condition { get => Test.When ?? string.Empty; set => Set(Condition, value, v => Test.When = Blank(v)); }


    public string ConditionProblem
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Test.When)) return string.Empty;
            return FormulaValidator.Validate(Test.When, ConditionContext).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;
        }
    }

    /// <summary>What the condition editor checks against: unit attributes and suite constants (rebuilt on every read, so it follows the inputs).</summary>
    public ValidationContext ConditionContext => ContextFor(FormulaPart.When);
    public ValidationContext AppliesContext => ContextFor(FormulaPart.Applies);

    // ------------------------------------------------------------------ input page panel

    private PageEditorViewModel? _ownedPageEditor;
    private string? _ownedPageEditorId;

    /// <summary>The Applies when formula (<c>applies</c>): a yes or no formula over choice cells, unit attributes and suite constants; empty means always applies.</summary>
    public string AppliesWhen { get => Test.Applies ?? string.Empty; set => Set(AppliesWhen, value, v => Test.Applies = Blank(v)); }

    /// <summary>The first problem of <see cref="AppliesWhen"/> ("F225 …" for a reading, calculated or text cell), or empty.</summary>
    public string AppliesProblem
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Test.Applies)) return string.Empty;
            return FormulaValidator.Validate(Test.Applies, AppliesContext).Errors.FirstOrDefault() is { } e ? $"{e.Code} {e.Message}" : string.Empty;
        }
    }

    /// <summary>The input page this test owns (its <c>test</c> is this test's id), or null. The editor is created once per page.</summary>
    public PageEditorViewModel? OwnedPage
    {
        get
        {
            var page = _context?.Definition is { } d ? PageGuard.OwnedBy(d, Test.Id).FirstOrDefault() : null;
            if (page is null) { _ownedPageEditor = null; _ownedPageEditorId = null; return null; }
            if (_ownedPageEditor is null || !string.Equals(_ownedPageEditorId, page.Id, StringComparison.Ordinal))
            {
                _ownedPageEditor = CreatePageEditor(page);
                _ownedPageEditorId = page.Id;
            }
            return _ownedPageEditor;
        }
    }

    // The one place that builds the page editor view model of the owned page.
    private PageEditorViewModel CreatePageEditor(SuitePage page) =>
        new(page, Edited, new PageEditorContext { Definition = _context?.Definition });

    /// <summary>The shared pages (no owner) this test reads in a formula, limit, condition or Applies when, in definition order.</summary>
    public IReadOnlyList<SuitePage> SharedPagesRead
    {
        get
        {
            var texts = new[] { Test.Formula, Test.When, Test.Applies, Test.Limits?.Min, Test.Limits?.Max, Test.Limits?.Pass };
            return (_context?.Definition?.Pages ?? new List<SuitePage>())
                .Where(p => string.IsNullOrEmpty(p.Test) && texts.Any(t => t?.Contains("{data." + p.Id + ".", StringComparison.OrdinalIgnoreCase) == true))
                .ToList();
        }
    }

    /// <summary>Raised by Edit In Input Pages with the id of the shared page; the page that hosts the form opens the Input Pages screen on it.</summary>
    public event Action<string>? EditSharedPageRequested;

    /// <summary>Adds an input page owned by this test (its <c>test</c> is this test's id); one owned page per test.</summary>
    [RelayCommand(CanExecute = nameof(CanAddInputPage))]
    private void AddInputPage()
    {
        if (_context?.Definition is not { } d || OwnedPage is not null) return;
        var taken = d.Pages.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (taken.Contains($"page{n}")) n++;
        d.Pages.Add(new SuitePage { Id = $"page{n}", Name = $"{(string.IsNullOrWhiteSpace(Test.Name) ? Test.Id : Test.Name)} page", Test = Test.Id });
        LastEditedField = nameof(OwnedPage);
        Edited();
    }

    private bool CanAddInputPage() => _context?.Definition is not null && OwnedPage is null;

    /// <summary>Removes the owned input page from the draft.</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveOwnedPage))]
    private void RemoveOwnedPage()
    {
        if (_context?.Definition is not { } d) return;
        d.Pages.RemoveAll(p => string.Equals(p.Test, Test.Id, StringComparison.OrdinalIgnoreCase));
        LastEditedField = nameof(OwnedPage);
        Edited();
    }

    private bool CanRemoveOwnedPage() => OwnedPage is not null;

    /// <summary>The "Edit in Input Pages" link of a shared page: raises <see cref="EditSharedPageRequested"/>.</summary>
    [RelayCommand]
    private void EditSharedPage(string? pageId)
    {
        if (!string.IsNullOrEmpty(pageId)) EditSharedPageRequested?.Invoke(pageId);
    }

    /// <summary>What the result formula editor checks against: this test's inputs, the suite constants, the other tests and the unit attributes.</summary>
    public ValidationContext FormulaContext => ContextFor(FormulaPart.Formula);

    /// <summary>What the minimum and maximum limit editors check against (the same rules apply to both).</summary>
    public ValidationContext LimitContext => ContextFor(FormulaPart.Min);

    /// <summary>What the pass condition editor checks against.</summary>
    public ValidationContext LimitPassContext => ContextFor(FormulaPart.Pass);

    private ValidationContext ContextFor(FormulaPart part)
    {
        var tests = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var t in _context?.Definition?.Tests ?? new List<SuiteTest>()) tests[t.Id] = t.IsChecklist;
        tests[Test.Id] = Test.IsChecklist;
        var readings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var i in Test.Inputs) readings[i.Id] = i.ReadingRule;
        return new ValidationContext(part, Test.Id, Test.Inputs.Select(i => i.Id),
            (_context?.Definition?.Constants ?? new List<SuiteConstant>()).Select(c => c.Id), tests)
        {
            InputReadings = readings,
            UnitAttributes = UnitAttributeReader.KeysFor(_context?.Modality),
            Pages = PageContext.From(_context?.Definition?.Pages ?? new List<SuitePage>())
        };
    }

    /// <summary>The symbols the typeset preview shows: each input's and suite constant's Symbol field (rebuilt on every read, so it follows edits).</summary>
    public IFormulaSymbols FormulaSymbols => new SymbolSource(Test.Inputs.ToList(), (_context?.Definition?.Constants ?? new List<SuiteConstant>()).ToList(),_context?.Definition?.Pages ?? new List<SuitePage>());

    /// <summary>The Formula Reference text (the formula guide).</summary>
    public string FormulaReferenceText => FormulaGuide.Markdown;

    private sealed class SymbolSource : IFormulaSymbols
    {
        private readonly List<SuiteInput> _inputs;
        private readonly List<SuiteConstant> _constants;
        private readonly IReadOnlyDictionary<string,PageContext> _pages;

        public SymbolSource(List<SuiteInput> inputs, List<SuiteConstant> constants, IReadOnlyList<SuitePage> pages)
        {
            _inputs = inputs;
            _constants = constants;
            _pages = PageContext.From(pages);
        }

        public string? SymbolFor(ReferencePath path) => path.Kind switch
        {
            VariableKind.Input => Blank(_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol),
            VariableKind.Const => Blank(_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol),
            VariableKind.Data => PageSymbol(path),
            _ => null
        };

        private string? PageSymbol(ReferencePath path)
        {
            var parts = path.Id.Split('.'); if (parts.Length < 2 || !_pages.TryGetValue(parts[0],out var page)) return null;
            var item = parts.Length == 2 ? page.Cells.GetValueOrDefault(parts[1]) : page.Tables.GetValueOrDefault(parts[1])?.Columns.GetValueOrDefault(parts[2]);
            return item?.Symbol;
        }

        public string? ValueTextFor(ReferencePath path) => path.Kind switch
        {
            VariableKind.Input => _inputs.FirstOrDefault(i => i.Id == path.Id)?.Nominal?.ToString("R", CultureInfo.InvariantCulture),
            VariableKind.Const => _constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture),
            _ => null
        };
    }

    /// <summary>The percent of the target the "Within ± % Of Target" quick-fill allows, as text (default "5").</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(QuickFillCommand))]
    private string _quickFillPercent = "5";

    /// <summary>The input whose target the quick-fill uses; <see cref="Inputs"/> lists the choices.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(QuickFillCommand))]
    private InputRowViewModel? _quickFillInput;

    private bool CanQuickFill() =>
        QuickFillInput != null && Inputs.Contains(QuickFillInput) && TryQuickFillPercent(out _);

    private bool TryQuickFillPercent(out double percent) =>
        double.TryParse((QuickFillPercent ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out percent)
        && percent > 0 && !double.IsInfinity(percent);

    /// <summary>Fills the limits with "within ± percent of the target": for 5 percent of input x the minimum is -0.05 times {x.target} and the maximum 0.05 times {x.target}; clears the pass condition.</summary>
    [RelayCommand(CanExecute = nameof(CanQuickFill))]
    private void QuickFill()
    {
        if (QuickFillInput is not { } input || !CanQuickFill() || !TryQuickFillPercent(out var percent)) return;
        var factor = (percent / 100).ToString("R", CultureInfo.InvariantCulture);
        var limits = Limits();
        limits.Min = $"-{factor} times {{{input.Id}.target}}";
        limits.Max = $"{factor} times {{{input.Id}.target}}";
        limits.Pass = null;
        LastEditedField = nameof(QuickFill);
        Edited();
    }


    /// <summary>The reference text (standard or protocol).</summary>
    public string Reference { get => Test.Reference ?? string.Empty; set => Set(Reference, value, v => Test.Reference = Blank(v)); }

    /// <summary>The criteria text.</summary>
    public string Criteria { get => Test.Criteria ?? string.Empty; set => Set(Criteria, value, v => Test.Criteria = Blank(v)); }

    /// <summary>The result formula text.</summary>
    public string Formula { get => Test.Formula ?? string.Empty; set => Set(Formula, value, v => Test.Formula = Blank(v)); }

    /// <summary>The result unit.</summary>
    public string ResultUnit { get => Test.ResultUnit ?? string.Empty; set => Set(ResultUnit, value, v => Test.ResultUnit = Blank(v)); }

    /// <summary>The decimals of the result, 0 to 6 (the validator reports others).</summary>
    public int Decimals { get => Test.Decimals; set => Set(Test.Decimals, value, v => Test.Decimals = v); }

    /// <summary>The minimum limit formula.</summary>
    public string LimitMin { get => Test.Limits?.Min ?? string.Empty; set => Set(LimitMin, value, v => Limits().Min = Blank(v)); }

    /// <summary>The maximum limit formula.</summary>
    public string LimitMax { get => Test.Limits?.Max ?? string.Empty; set => Set(LimitMax, value, v => Limits().Max = Blank(v)); }

    /// <summary>The pass condition (a yes or no formula).</summary>
    public string LimitPass { get => Test.Limits?.Pass ?? string.Empty; set => Set(LimitPass, value, v => Limits().Pass = Blank(v)); }

    /// <summary>Opens the Edit Formula dialog on one of the five formula fields: "Condition", "Formula", "LimitMin", "LimitMax" or "LimitPass".</summary>
    [RelayCommand]
    private void ExpandFormula(string? which)
    {
        if (_context?.DialogProvider?.Invoke() is not { } dialog) return;
        OpenFormulaDialog(dialog, which);
    }

    /// <summary>Shows the Edit Formula dialog for one formula field; Apply writes the text back through that field's setter. Unknown names do nothing.</summary>
    internal void OpenFormulaDialog(ShadUI.DialogManager dialog, string? which)
    {
        var name = string.IsNullOrWhiteSpace(Test.Name) ? Test.Id : Test.Name;
        string label;
        string text;
        ValidationContext context;
        Action<string> apply;
        switch (which)
        {
            case "Condition":
                label = "Condition"; text = Condition; context = ConditionContext; apply = v => Condition = v; break;
            case "Formula":
                label = "Formula"; text = Formula; context = FormulaContext; apply = v => Formula = v; break;
            case "LimitMin":
                label = "Minimum limit"; text = LimitMin; context = LimitContext; apply = v => LimitMin = v; break;
            case "LimitMax":
                label = "Maximum limit"; text = LimitMax; context = LimitContext; apply = v => LimitMax = v; break;
            case "LimitPass":
                label = "Pass condition"; text = LimitPass; context = LimitPassContext; apply = v => LimitPass = v; break;
            default:
                return;
        }
        dialog.CreateDialog(new FormulaDialogViewModel(dialog, $"{label} of {name}", text, context, apply)).Dismissible().Show();
    }

    /// <summary>The base test's formula, for display beside the field; empty without a base.</summary>
    public string BaseFormula => BaseTest?.Formula ?? string.Empty;

    /// <summary>The base minimum limit.</summary>
    public string BaseLimitMin => BaseTest?.Limits?.Min ?? string.Empty;

    /// <summary>The base maximum limit.</summary>
    public string BaseLimitMax => BaseTest?.Limits?.Max ?? string.Empty;

    /// <summary>The base pass condition.</summary>
    public string BaseLimitPass => BaseTest?.Limits?.Pass ?? string.Empty;

    /// <summary>The base test's name; empty without a base.</summary>
    public string BaseName => BaseTest?.Name ?? string.Empty;

    /// <summary>The base result unit.</summary>
    public string BaseResultUnit => BaseTest?.ResultUnit ?? string.Empty;

    /// <summary>The base decimals.</summary>
    public int BaseDecimals => BaseTest?.Decimals ?? 0;

    /// <summary>True when a base exists and the name differs from it.</summary>
    public bool IsNameChanged => BaseTest != null && !string.Equals(Name, BaseName, StringComparison.Ordinal);

    /// <summary>True when a base exists and the result unit differs from it.</summary>
    public bool IsResultUnitChanged => BaseTest != null && !string.Equals(ResultUnit, BaseResultUnit, StringComparison.Ordinal);

    /// <summary>True when a base exists and the decimals differ from it.</summary>
    public bool IsDecimalsChanged => BaseTest != null && Decimals != BaseDecimals;

    /// <summary>True when a base exists and the formula differs from it.</summary>
    public bool IsFormulaChanged => BaseTest != null && !string.Equals(Formula, BaseFormula, StringComparison.Ordinal);

    /// <summary>True when a base exists and any limit differs from it.</summary>
    public bool IsLimitsChanged => BaseTest != null &&
        (LimitMin != BaseLimitMin || LimitMax != BaseLimitMax || LimitPass != BaseLimitPass);

    /// <summary>True when a base exists and any compared field differs from it.</summary>
    public bool IsChanged => BaseTest != null &&
        (IsFormulaChanged || IsLimitsChanged || Name != BaseTest.Name || Section != BaseTest.Section || Decimals != BaseTest.Decimals
         || ResultUnit != (BaseTest.ResultUnit ?? string.Empty) || Criteria != (BaseTest.Criteria ?? string.Empty)
         || Test.Inputs.Count != BaseTest.Inputs.Count);

    /// <summary>Adds an empty input at the end of the grid.</summary>
    [RelayCommand]
    private void AddInput()
    {
        var n = Test.Inputs.Count + 1;
        var input = new SuiteInput { Id = $"input{n}", Label = $"Input {n}" };
        Test.Inputs.Add(input);
        var row = new InputRowViewModel(input, InputEdited);
        Inputs.Add(row);
        SelectedInput = row;
        QuickFillInput ??= row;
        InputEdited();
    }

    /// <summary>Removes the selected input.</summary>
    [RelayCommand]
    private void RemoveInput()
    {
        if (SelectedInput is not { } row) return;
        Test.Inputs.Remove(row.Input);
        Inputs.Remove(row);
        SelectedInput = Inputs.FirstOrDefault();
        if (QuickFillInput == row) QuickFillInput = Inputs.FirstOrDefault();
        InputEdited();
    }

    /// <summary>True while the rename panel is open.</summary>
    [ObservableProperty] private bool _isRenaming;

    /// <summary>The new id typed in the rename panel.</summary>
    [ObservableProperty] private string _newId = string.Empty;

    /// <summary>Why the rename is refused (the id rule or a duplicate); empty when there is no problem.</summary>
    [ObservableProperty] private string _renameError = string.Empty;

    /// <summary>The count text of the rename panel: "214 results across 31 units stay linked through the previous id".</summary>
    [ObservableProperty] private string _renameCountText = string.Empty;

    /// <summary>True when Rename… is offered: the test exists in a published suite version.</summary>
    public bool CanRename => IsIdLocked;

    /// <summary>Opens the rename panel for a published test, with the count of stored results that stay linked through the previous id.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (!IsIdLocked) return;
        var ids = ResolvedSuite.IdSet(Test);
        var (results, units) = _context?.CountResults is { } count ? count(ids) : TestManager.CountStoredResults(ids, _context?.Modality);
        RenameCountText = $"{results} result{(results == 1 ? "" : "s")} across {units} unit{(units == 1 ? "" : "s")} {(results == 1 ? "stays" : "stay")} linked through the previous id";
        NewId = Test.Id;
        RenameError = string.Empty;
        IsRenaming = true;
    }

    /// <summary>
    /// Applies the rename: the id becomes <see cref="NewId"/> and the old id is appended to the previous ids. A new id that
    /// breaks the id rule or is already used (as an id or a previous id) is refused with <see cref="RenameError"/>.
    /// </summary>
    [RelayCommand]
    private void ApplyRename()
    {
        var id = (NewId ?? string.Empty).Trim();
        var problem = RenameProblem(id);
        if (problem.Length > 0)
        {
            RenameError = problem;
            return;
        }
        var old = Test.Id;
        var previous = Test.PreviousIds ??= new List<string>();
        if (!previous.Contains(old, StringComparer.OrdinalIgnoreCase)) previous.Add(old);
        Test.Id = id;
        if (_context?.Definition is { } definition)
            foreach (var page in definition.Pages.Concat(definition.Overrides.SelectMany(l => l.Ops).Where(o => o.Op == OverrideOp.AddPage && o.Page is not null).Select(o => o.Page!)))
                if (string.Equals(page.Test, old, StringComparison.OrdinalIgnoreCase)) page.Test = id;
        RenameError = string.Empty;
        IsRenaming = false;
        LastEditedField = null;
        Edited();
    }

    /// <summary>Closes the rename panel without changing anything.</summary>
    [RelayCommand]
    private void CancelRename()
    {
        IsRenaming = false;
        RenameError = string.Empty;
    }

    private string RenameProblem(string id)
    {
        if (id.Length == 0) return "The new id is empty.";
        if (id.Length > 40 || !IdPattern.IsMatch(id))
            return $"The test id '{id}' must start with a lowercase letter, use only letters and digits, and be at most 40 characters.";
        if (string.Equals(id, Test.Id, StringComparison.OrdinalIgnoreCase)) return "The new id is the same as the current id.";
        foreach (var other in _context?.Definition?.Tests ?? new List<SuiteTest>())
        {
            if (ReferenceEquals(other, Test)) continue;
            if (string.Equals(other.Id, id, StringComparison.OrdinalIgnoreCase)) return $"The id '{id}' is already used by another test.";
            if (other.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true)
                return $"The id '{id}' is a previous id of '{other.Id}'.";
        }
        if (Test.PreviousIds?.Contains(id, StringComparer.OrdinalIgnoreCase) == true) return $"The id '{id}' is one of this test's previous ids.";
        return string.Empty;
    }
}
