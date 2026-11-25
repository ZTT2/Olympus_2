using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>The walkthrough for one test, with the notes for this unit's make and model.</summary>
public sealed partial class WalkthroughEntryViewModel : ObservableObject
{
    /// <summary>What a walkthrough entry shows of its test when it has no <see cref="TestEntryViewModel"/> (the designer preview and View Suite).</summary>
    private sealed record PreviewData(string Number, string Name, bool IsFirstInSection, string Section, string? Criteria,
        string LimitText, string? Reference, string? ResultUnit);

    private readonly TestSessionEditorViewModel? _owner;
    private readonly TestEntryViewModel? _test;
    private readonly PreviewData? _preview;
    private readonly TestWalkthrough _walkthrough;
    private readonly SuiteTest? _suiteTest;
    private readonly Func<ContentImageStore> _store;
    private readonly Olympus_2.Models.Imaging.LatestOnly<byte[]?[]> _latest = new();
    private Task _poolRead = Task.CompletedTask;

    /// <summary>The latest pool read of the step image files (finished when none is running); a pure pool task, so tests may wait on it.</summary>
    internal Task PoolRead => _poolRead;
    private Action<string, string>? _imageOpener;
    private int _loadVersion;

    /// <summary>The walkthrough entry of a test in the testing dialog.</summary>
    public WalkthroughEntryViewModel(TestSessionEditorViewModel owner, TestEntryViewModel test, Units unit)
        : this(owner, test, null, test.Definition.Walkthrough, test.SuiteTest, unit, owner.SuiteConstants,
            () => owner.StepImageStore, owner.OpenStepImage)
    {
    }

    private WalkthroughEntryViewModel(TestSessionEditorViewModel? owner, TestEntryViewModel? test, PreviewData? preview,
        TestWalkthrough walkthrough, SuiteTest? suiteTest, Units unit, IReadOnlyList<SuiteConstant> constants,
        Func<ContentImageStore> store, Action<string, string>? imageOpener)
    {
        _owner = owner;
        _test = test;
        _preview = preview;
        _walkthrough = walkthrough;
        _suiteTest = suiteTest;
        _store = store;
        _imageOpener = imageOpener;
        var steps = new List<WalkthroughStepDisplay>();
        for (var i = 0; i < walkthrough.Steps.Count; i++)
        {
            var step = walkthrough.Steps[i];
            var display = new WalkthroughStepDisplay(i + 1, step?.Text, step?.Image, step?.Caption);
            display.Attach(store, imageOpener);
            steps.Add(display);
        }
        Steps = steps;
        UnitNotes = walkthrough.ManufacturerNotes.Where(n => n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        OtherNotes = walkthrough.ManufacturerNotes.Where(n => !n.AppliesTo(unit.Make, unit.Model))
            .Select(n => $"{n.Heading}: {n.Note}").ToList();
        UnitNotesHeader = $"FOR THIS UNIT ({ExportService.UnitLabel(unit).ToUpperInvariant()})";
        CalculationSymbols = new SuiteTestSymbols(suiteTest?.Inputs ?? new List<SuiteInput>(), constants);
        // The limits follow the test's result, so the block's limits line follows LimitText.
        if (test is not null)
            test.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(TestEntryViewModel.LimitText)) return;
                OnPropertyChanged(nameof(CalculationLimits));
                OnPropertyChanged(nameof(HasCalculationLimits));
            };
    }

    /// <summary>
    /// The walkthrough entry of a suite test shown without a testing dialog (the test designer's preview and View Suite): it has no
    /// Back to test button (<see cref="CanGoBack"/> is false), and the number, name and section header come from the test.
    /// </summary>
    /// <param name="test">The suite test whose walkthrough is shown.</param>
    /// <param name="unit">The unit whose make and model pick the manufacturer notes that apply.</param>
    /// <param name="constants">The suite constants, for the symbols of the typeset formula.</param>
    /// <param name="store">Where the step images are read from; null for the walkthrough step image folder.</param>
    /// <param name="number">The test's number, counting from 1.</param>
    /// <param name="showSectionHeader">True to show the section header above the entry (the first test of a section).</param>
    public static WalkthroughEntryViewModel ForPreview(SuiteTest test, Units unit, IReadOnlyList<SuiteConstant> constants,
        ContentImageStore? store = null, int number = 1, bool showSectionHeader = false)
    {
        var images = store ?? new ContentImageStore(TestSessionEditorViewModel.StepImageFolder);
        var preview = new PreviewData(number.ToString(CultureInfo.CurrentCulture), test.Name, showSectionHeader,
            (test.Section ?? string.Empty).ToUpperInvariant(), test.Criteria, test.IsInformational ? string.Empty : test.Criteria ?? string.Empty,
            test.Reference, test.ResultUnit);
        return new WalkthroughEntryViewModel(null, null, preview, test.Walkthrough ?? new TestWalkthrough(), test, unit, constants,
            () => images, null);
    }

    /// <summary>The test's entry on the Tests tab; null for a preview made with <see cref="ForPreview"/>, which has no testing dialog.</summary>
    public TestEntryViewModel Test => _test!;

    /// <summary>True when the entry has a testing dialog to go back to, so the Back to test button shows.</summary>
    public bool CanGoBack => _owner is not null;

    /// <summary>Opens a step image full size, given a title and the picture's file; the testing dialog sets it to the document viewer. Null: pictures don't open.</summary>
    public Action<string, string>? ImageOpener
    {
        get => _imageOpener;
        set
        {
            _imageOpener = value;
            foreach (var step in Steps) step.SetOpener(value);
        }
    }

    public string Number => _test?.Number ?? _preview!.Number;
    public string Name => _test?.Name ?? _preview!.Name;
    public bool IsFirstInSection => _test?.IsFirstInSection ?? _preview!.IsFirstInSection;
    public string SectionHeader => _test?.SectionHeader ?? _preview!.Section;
    public string? Purpose => _walkthrough.Purpose;
    public bool HasPurpose => !string.IsNullOrWhiteSpace(Purpose);
    public IReadOnlyList<string> Equipment => _walkthrough.Equipment;
    public bool HasEquipment => Equipment.Count > 0;
    public string EquipmentText => string.Join(" · ", Equipment);

    /// <summary>The numbered steps: number, text, step image and caption.</summary>
    public IReadOnlyList<WalkthroughStepDisplay> Steps { get; }
    public bool HasSteps => Steps.Count > 0;
    public IReadOnlyList<string> Notes => _walkthrough.Notes;
    public bool HasNotes => Notes.Count > 0;
    public string UnitNotesHeader { get; }
    public IReadOnlyList<string> UnitNotes { get; }
    public bool HasUnitNotes => UnitNotes.Count > 0;
    public IReadOnlyList<string> OtherNotes { get; }
    public bool HasOtherNotes => OtherNotes.Count > 0;

    private string? CriteriaOrNull => _test is not null ? _test.Criteria : _preview!.Criteria;
    private string LimitTextNow => _test is not null ? _test.LimitText : _preview!.LimitText;
    public string CriteriaText => $"Pass criteria: {CriteriaOrNull ?? LimitTextNow}";

    /// <summary>False when the test has no criteria to show (an Informational test), so the walkthrough hides the line.</summary>
    public bool HasCriteria => !string.IsNullOrWhiteSpace(CriteriaOrNull ?? LimitTextNow);
    public string? Reference => _test is not null ? _test.Reference : _preview!.Reference;
    public bool HasReference => !string.IsNullOrWhiteSpace(Reference);

    /// <summary>True when the walkthrough shows a Calculation block: a numeric suite test that has a formula. False for a checklist or any test with no formula, so the whole block is hidden.</summary>
    public bool HasCalculation => _suiteTest is { IsChecklist: false } suiteTest && !string.IsNullOrWhiteSpace(suiteTest.Formula);

    /// <summary>The formula of the resolved suite test (override layers already applied), for the typeset Calculation block; empty when there is none.</summary>
    public string CalculationFormula => HasCalculation ? _suiteTest!.Formula! : string.Empty;

    /// <summary>The symbols the typeset formula shows: each input's and suite constant's Symbol field.</summary>
    public IFormulaSymbols CalculationSymbols { get; }

    /// <summary>The result unit line of the Calculation block, such as "Result unit: mm Al"; empty when the test has no result unit.</summary>
    public string CalculationResultUnit
    {
        get
        {
            var unit = _test is not null ? _test.Definition.ResultUnit : _preview!.ResultUnit;
            return string.IsNullOrWhiteSpace(unit) ? string.Empty : $"Result unit: {unit}";
        }
    }

    /// <summary>True when the Calculation block shows a result unit line.</summary>
    public bool HasCalculationResultUnit => CalculationResultUnit.Length > 0;

    /// <summary>The limits line of the Calculation block, in the Tests tab's wording (for example "Limits: 2.5 to 3.5 mm Al"); empty for an Informational test, which has no limits.</summary>
    public string CalculationLimits => string.IsNullOrWhiteSpace(LimitTextNow) ? string.Empty : $"Limits: {LimitTextNow}";

    /// <summary>True when the Calculation block shows a limits line.</summary>
    public bool HasCalculationLimits => CalculationLimits.Length > 0;

    [RelayCommand]
    private void BackToTest()
    {
        if (_owner is not null && _test is not null) _owner.ShowTest(_test.Index);
    }

    // ------------------------------------------------------------------ step images

    /// <summary>How many times <see cref="LoadImagesAsync"/> was called (for tests).</summary>
    internal int ImageLoadRequests { get; private set; }

    /// <summary>How many loads got as far as showing their pictures; a load that a newer one replaced is not counted (for tests).</summary>
    internal int ImageLoadsApplied { get; private set; }

    /// <summary>
    /// Loads the step images: the files are read on the thread pool and each picture is made on the UI thread. A step whose file is
    /// missing (or whose folder is missing, or that can't be decoded) shows "Image missing"; nothing here throws. A second call replaces
    /// a load that is still running, so only the newest request shows its pictures.
    /// </summary>
    public async Task LoadImagesAsync()
    {
        ImageLoadRequests++;
        var version = Interlocked.Increment(ref _loadVersion);
        var pending = Steps.Where(s => s.HasImage).ToList();
        if (pending.Count == 0) return;

        var store = _store();
        var paths = pending.Select(s => s.ImagePath).ToList();
        bool isCurrent;
        byte[]?[] bytes;
        try
        {
            (isCurrent, bytes) = await _latest.Run(ct =>
            {
                var pool = Task.Run(() =>
                {
                    var read = new byte[]?[paths.Count];
                    for (var i = 0; i < paths.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        read[i] = store.ReadBytes(paths[i]);
                    }
                    return read;
                }, ct);
                _poolRead = pool;
                return pool;
            });
        }
        catch (OperationCanceledException)
        {
            return;   // a newer request replaced this one
        }

        // A newer request, or a close, may have come in while the files were being read.
        if (!isCurrent || version != Volatile.Read(ref _loadVersion)) return;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Show(pending, bytes, version);
        else await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => Show(pending, bytes, version));
    }

    private void Show(IReadOnlyList<WalkthroughStepDisplay> steps, byte[]?[] bytes, int version)
    {
        if (version != Volatile.Read(ref _loadVersion)) return;
        ImageLoadsApplied++;
        for (var i = 0; i < steps.Count; i++) steps[i].ShowImage(PictureOf(bytes[i]));
    }

    private static Bitmap? PictureOf(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            return new Bitmap(new MemoryStream(bytes));
        }
        catch (ArgumentException)
        {
            return null;   // not a picture Avalonia can decode: shown as missing
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Lets go of the loaded pictures and discards the result of a load that is still running (the testing dialog has closed).</summary>
    public void ReleaseImages()
    {
        Interlocked.Increment(ref _loadVersion);
        _latest.Cancel();
        foreach (var step in Steps) step.ReleaseImage();
    }
}
