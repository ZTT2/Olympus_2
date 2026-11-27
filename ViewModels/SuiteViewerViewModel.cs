using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One input of a suite test as the View Suite dialog lists it: label, unit, target and how many readings it takes.</summary>
public sealed class SuiteViewerInput
{
    /// <summary>Creates the line for one suite input.</summary>
    public SuiteViewerInput(SuiteInput input)
    {
        Label = string.IsNullOrWhiteSpace(input.Label) ? input.Id : input.Label;
        Unit = input.Unit ?? string.Empty;
        TargetText = input.Nominal is { } nominal ? nominal.ToString("G", CultureInfo.CurrentCulture) : string.Empty;
        ReadingsText = input.ReadingRule switch
        {
            "1" => string.Empty,
            "n" or "N" => "as many readings as are taken",
            var count => $"{count} readings"
        };
        var parts = new List<string> { string.IsNullOrEmpty(Unit) ? Label : $"{Label} ({Unit})" };
        if (TargetText.Length > 0) parts.Add($"target {TargetText}");
        if (ReadingsText.Length > 0) parts.Add(ReadingsText);
        Text = string.Join(" · ", parts);
    }

    /// <summary>The input's label (its id when it has none).</summary>
    public string Label { get; }

    /// <summary>The unit of the readings, or empty.</summary>
    public string Unit { get; }

    /// <summary>The target as text, or empty when the input has none.</summary>
    public string TargetText { get; }

    /// <summary>How many readings the input takes ("3 readings", "as many readings as are taken"), or empty for the single reading.</summary>
    public string ReadingsText { get; }

    /// <summary>The whole line the dialog shows, such as "Tube voltage (kV) · target 80".</summary>
    public string Text { get; }
}

/// <summary>One suite test as the View Suite dialog shows it: its inputs, typeset formula, limits and walkthrough.</summary>
public sealed class SuiteViewerTest
{
    /// <summary>Creates the entry for a resolved suite test.</summary>
    /// <param name="number">The test's position in the order shown (sections in order of first appearance), counting from 1.</param>
    /// <param name="resolved">The suite test with the override layer that last set it.</param>
    /// <param name="constants">The resolved suite's suite constants, used for formula symbols.</param>
    /// <param name="make">The make that selects the manufacturer notes shown, or null.</param>
    /// <param name="model">The model that selects the manufacturer notes shown, or null.</param>
    /// <param name="store">Where the step images are read from when they are opened full size; null for the walkthrough step image folder.</param>
    /// <param name="suite">The resolved suite; when given without <paramref name="pageSet"/>, its pages are built for this test alone.</param>
    /// <param name="pageSet">The pages already built for the dialog, shared by all its tests; null to build them from <paramref name="suite"/>.</param>
    public SuiteViewerTest(int number, ResolvedTest resolved, IReadOnlyList<SuiteConstant> constants, string? make, string? model,
        Func<ContentImageStore>? store = null, ResolvedSuite? suite = null, SuiteViewerPageSet? pageSet = null)
    {
        var test = resolved.Test;
        Test = test;
        Number = number.ToString(CultureInfo.CurrentCulture);
        Name = test.Name;
        Id = test.Id;
        IsInformational = test.IsInformational;
        KindText = test.IsChecklist ? "Checklist" : test.IsInformational ? "Informational · Recorded" : string.Empty;
        LayerText = resolved.Origin switch
        {
            ResolvedOrigin.Make => "From the make override layer",
            ResolvedOrigin.Model => "From the model override layer",
            _ => string.Empty
        };
        Reference = test.Reference ?? string.Empty;
        Inputs = test.Inputs.Select(i => new SuiteViewerInput(i)).ToList();
        if (pageSet is not null || suite is not null) Pages = (pageSet ?? new SuiteViewerPageSet(suite!)).PagesFor(test.Id);
        Formula = test.Formula ?? string.Empty;
        FormulaSymbols = new ViewerSymbols(test.Inputs.ToList(), constants.ToList());
        ResultUnit = test.ResultUnit ?? string.Empty;
        LimitText = LimitsOf(test);
        var criteria = test.Criteria ?? string.Empty;
        CriteriaText = criteria.Trim().Length > 0 && !string.Equals(criteria.Trim(), LimitText, StringComparison.Ordinal) ? $"Pass criteria: {criteria.Trim()}" : string.Empty;

        var w = test.Walkthrough;
        Purpose = w.Purpose ?? string.Empty;
        EquipmentText = string.Join(" · ", w.Equipment);
        var images = store ?? (() => new ContentImageStore(TestSessionEditorViewModel.StepImageFolder));
        Steps = w.Steps.Select((s, i) =>
        {
            var display = new WalkthroughStepDisplay(i + 1, s?.Text, s?.Image, s?.Caption);
            display.Attach(images, null);
            return display;
        }).ToList();
        Notes = w.Notes.ToList();
        UnitNotes = w.ManufacturerNotes.Where(n => n.AppliesTo(make, model)).Select(n => $"{n.Heading}: {n.Note}").ToList();
    }

    /// <summary>The suite test.</summary>
    public SuiteTest Test { get; }

    /// <summary>The read-only demo pages this test shows; a shared page is the same view model under every test that reads it.</summary>
    public IReadOnlyList<InputPageViewModel> Pages { get; } = Array.Empty<InputPageViewModel>();

    /// <summary>The test's number in the resolved suite, as text.</summary>
    public string Number { get; }

    /// <summary>The test's name.</summary>
    public string Name { get; }

    /// <summary>The test's id, which is its identity across suite versions.</summary>
    public string Id { get; }

    /// <summary>The id as the dialog shows it ("id: ct-kvp").</summary>
    public string IdText => $"id: {Id}";

    /// <summary>True for an informational test, whose result is Recorded and which has no limits.</summary>
    public bool IsInformational { get; }

    /// <summary>"Checklist", "Informational · Recorded", or empty for an ordinary numeric test.</summary>
    public string KindText { get; }

    /// <summary>True when <see cref="KindText"/> has something to show.</summary>
    public bool HasKindText => KindText.Length > 0;

    /// <summary>Which override layer set the test, or empty when it comes from the base suite.</summary>
    public string LayerText { get; }

    /// <summary>True when an override layer set the test.</summary>
    public bool HasLayerText => LayerText.Length > 0;

    /// <summary>The standard or report the test comes from, or empty.</summary>
    public string Reference { get; }

    /// <summary>True when the test has a reference.</summary>
    public bool HasReference => Reference.Length > 0;

    /// <summary>The test's inputs, in order.</summary>
    public IReadOnlyList<SuiteViewerInput> Inputs { get; }

    /// <summary>True when the test has inputs.</summary>
    public bool HasInputs => Inputs.Count > 0;

    /// <summary>The result formula source; empty for a checklist or a test without one, which then shows no formula block.</summary>
    public string Formula { get; }

    /// <summary>True when the test has a formula to typeset.</summary>
    public bool HasFormula => !string.IsNullOrWhiteSpace(Formula);

    /// <summary>The symbols the typeset formula shows for each formula variable and suite constant.</summary>
    public IFormulaSymbols FormulaSymbols { get; }

    /// <summary>The result unit, or empty.</summary>
    public string ResultUnit { get; }

    /// <summary>The result unit as the dialog shows it ("Result unit: mm").</summary>
    public string ResultUnitText => $"Result unit: {ResultUnit}";

    /// <summary>True when the test has a result unit.</summary>
    public bool HasResultUnit => ResultUnit.Length > 0;

    /// <summary>The limits in words, as the testing dialog shows them: "± 5 %", "≥ 2.9 mm Al", "All items pass", or the limit formulas when they are not plain numbers. Empty for an informational test.</summary>
    public string LimitText { get; }

    /// <summary>The limits as the dialog shows them ("Limits: ± 5 %").</summary>
    public string LimitsLine => $"Limits: {LimitText}";

    /// <summary>True when the test has limits to show (not an informational test).</summary>
    public bool HasLimits => LimitText.Length > 0;

    /// <summary>The criteria text ("Pass criteria: ..."), or empty when there is none or it repeats the limits.</summary>
    public string CriteriaText { get; }

    /// <summary>True when there are criteria to show.</summary>
    public bool HasCriteria => CriteriaText.Length > 0;

    /// <summary>The walkthrough's purpose, or empty.</summary>
    public string Purpose { get; }

    /// <summary>True when the walkthrough has a purpose.</summary>
    public bool HasPurpose => Purpose.Trim().Length > 0;

    /// <summary>The walkthrough's equipment, joined with " · ".</summary>
    public string EquipmentText { get; }

    /// <summary>The equipment as the dialog shows it ("Equipment: ...").</summary>
    public string EquipmentLine => $"Equipment: {EquipmentText}";

    /// <summary>True when the walkthrough lists equipment.</summary>
    public bool HasEquipment => EquipmentText.Length > 0;

    /// <summary>The walkthrough steps: number, text, step image and caption, as the testing dialog shows them.</summary>
    public IReadOnlyList<WalkthroughStepDisplay> Steps { get; }

    /// <summary>True when the walkthrough has steps.</summary>
    public bool HasSteps => Steps.Count > 0;

    /// <summary>The walkthrough notes.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>True when the walkthrough has notes.</summary>
    public bool HasNotes => Notes.Count > 0;

    /// <summary>The manufacturer notes that apply to this unit's make and model.</summary>
    public IReadOnlyList<string> UnitNotes { get; }

    /// <summary>True when a manufacturer note applies to this unit.</summary>
    public bool HasUnitNotes => UnitNotes.Count > 0;

    /// <summary>
    /// The limits in words. Plain-number limits read as the testing dialog shows them; a limit that is a formula of the
    /// readings is shown as its formula, because it can only be worked out once readings are entered.
    /// </summary>
    internal static string LimitsOf(SuiteTest test)
    {
        if (test.IsChecklist) return "All items pass";
        if (test.IsInformational) return string.Empty;
        var limits = test.Limits;
        if (limits is null) return TestFormat.Limits(null, null, test.Decimals, test.ResultUnit);
        if (!string.IsNullOrWhiteSpace(limits.Pass))
            return !string.IsNullOrWhiteSpace(test.Criteria) ? test.Criteria!.Trim() : $"Pass when: {limits.Pass!.Trim()}";

        var minText = limits.Min?.Trim();
        var maxText = limits.Max?.Trim();
        var minLiteral = TryLiteral(minText, out var min);
        var maxLiteral = TryLiteral(maxText, out var max);
        if (minLiteral && maxLiteral) return TestFormat.Limits(min, max, test.Decimals, test.ResultUnit);

        var parts = new List<string>();
        if (!string.IsNullOrEmpty(minText)) parts.Add($"minimum {minText}");
        if (!string.IsNullOrEmpty(maxText)) parts.Add($"maximum {maxText}");
        return string.Join(" · ", parts);
    }

    /// <summary>True when the text is empty (no limit, value null) or a plain number.</summary>
    private static bool TryLiteral(string? text, out double? value)
    {
        value = null;
        if (string.IsNullOrEmpty(text)) return true;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)) return false;
        value = parsed;
        return true;
    }

    /// <summary>The symbols of one test's inputs and the suite constants for the typeset formula.</summary>
    private sealed class ViewerSymbols : IFormulaSymbols
    {
        private readonly List<SuiteInput> _inputs;
        private readonly List<SuiteConstant> _constants;

        public ViewerSymbols(List<SuiteInput> inputs, List<SuiteConstant> constants)
        {
            _inputs = inputs;
            _constants = constants;
        }

        public string? SymbolFor(ReferencePath path) => path.Kind switch
        {
            VariableKind.Input => Blank(_inputs.FirstOrDefault(i => i.Id == path.Id)?.Symbol),
            VariableKind.Const => Blank(_constants.FirstOrDefault(c => c.Id == path.Id)?.Symbol),
            _ => null
        };

        public string? ValueTextFor(ReferencePath path) => path.Kind switch
        {
            VariableKind.Input => _inputs.FirstOrDefault(i => i.Id == path.Id)?.Nominal?.ToString("R", CultureInfo.InvariantCulture),
            VariableKind.Const => _constants.FirstOrDefault(c => c.Id == path.Id)?.Value.ToString("R", CultureInfo.InvariantCulture),
            _ => null
        };

        private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
    }
}

/// <summary>One section of the View Suite dialog: its heading and its tests in order.</summary>
public sealed class SuiteViewerSection
{
    /// <summary>Creates a section.</summary>
    public SuiteViewerSection(string name, IReadOnlyList<SuiteViewerTest> tests)
    {
        Name = name;
        Tests = tests;
    }

    /// <summary>The section's name.</summary>
    public string Name { get; }

    /// <summary>The section's name in capitals, as a heading.</summary>
    public string Heading => Name.ToUpperInvariant();

    /// <summary>The section's tests, in suite order.</summary>
    public IReadOnlyList<SuiteViewerTest> Tests { get; }
}

/// <summary>
/// The read-only View Suite dialog: the resolved suite (the suite version with the matching make and model override layers
/// applied) that a unit gets for the signed-in user, with its sections, tests, typeset formulas, limits, criteria and
/// walkthroughs. It holds no readings and changes nothing.
/// </summary>
public sealed partial class SuiteViewerViewModel : ViewModelBase, IDisposable
{
    private readonly DialogManager _dialog;
    private readonly Olympus_2.Models.Imaging.LatestOnly<byte[]?[]> _latest = new();
    private ContentImageStore _stepImageStore;
    private Action<string, string>? _imageOpener;
    private int _loadVersion;
    private bool _imagesRequested;

    /// <summary>Creates the dialog for a suite assignment.</summary>
    /// <param name="dialog">The dialog manager that shows this dialog.</param>
    /// <param name="assignment">The unit's suite assignment, from <see cref="ReleaseManager.ResolveFor(int?, Olympus_2.Models.Units)"/>.</param>
    /// <param name="assignmentText">The suite assignment line exactly as the Testing tab shows it (suite, version, release, overrides).</param>
    /// <param name="noticeText">The release pin fallback notice the tab shows beside it, or empty.</param>
    /// <param name="stepImageStore">Where the step images are read from; null for the walkthrough step image folder.</param>
    public SuiteViewerViewModel(DialogManager dialog, SuiteAssignment assignment, string assignmentText, string noticeText = "",
        ContentImageStore? stepImageStore = null)
    {
        _dialog = dialog;
        _stepImageStore = stepImageStore ?? new ContentImageStore(TestSessionEditorViewModel.StepImageFolder);
        _imageOpener = OpenStepImage;
        Assignment = assignment;
        AssignmentText = assignmentText;
        NoticeText = noticeText;
        Title = string.IsNullOrWhiteSpace(assignment.SuiteName) ? "Test suite" : assignment.SuiteName;
        VersionText = $"Version {assignment.SuiteVersion.VersionNumber}";
        ReleaseName = assignment.Release?.Name ?? string.Empty;

        var resolved = assignment.Resolved;
        Equipment = resolved?.Equipment.ToList() ?? new List<string>();
        GeneralNotes = resolved?.GeneralNotes.ToList() ?? new List<string>();
        Constants = (resolved?.Constants ?? Array.Empty<SuiteConstant>())
            .Select(c => $"{(string.IsNullOrWhiteSpace(c.Label) ? c.Id : c.Label)} = {c.Value.ToString("G", CultureInfo.CurrentCulture)}{(string.IsNullOrWhiteSpace(c.Unit) ? "" : " " + c.Unit)}")
            .ToList();

        var sections = new List<SuiteViewerSection>();
        if (resolved is not null)
        {
            // Tests sit under their section; they are numbered in the order shown, so a layer that adds a test to an earlier section still reads 1, 2, 3.
            var number = 0;
            var pageSet = new SuiteViewerPageSet(resolved);
            foreach (var group in resolved.Tests.GroupBy(t => t.Test.Section,StringComparer.OrdinalIgnoreCase))
                sections.Add(new SuiteViewerSection(group.Key,
                    group.Select(t => new SuiteViewerTest(++number, t, resolved.Constants, resolved.Make, resolved.Model, () => _stepImageStore, pageSet: pageSet)).ToList()));
        }

        Sections = sections;
        TestCount = sections.Sum(s => s.Tests.Count);
        foreach (var step in AllSteps) step.SetOpener(_imageOpener);
    }

    /// <summary>The suite assignment shown.</summary>
    public SuiteAssignment Assignment { get; }

    /// <summary>The suite name (or "Test suite" when it is not loaded).</summary>
    public string Title { get; }

    /// <summary>The suite version, such as "Version 3".</summary>
    public string VersionText { get; }

    /// <summary>The release the suite version came from, or empty for a retest or a legacy assignment.</summary>
    public string ReleaseName { get; }

    /// <summary>True when there is a release name to show.</summary>
    public bool HasRelease => ReleaseName.Length > 0;

    /// <summary>The version and release line under the title ("Version 3 · Release 'Spring 2027'").</summary>
    public string SubtitleText => HasRelease ? $"{VersionText} · Release '{ReleaseName}'" : VersionText;

    /// <summary>The suite assignment line exactly as the unit's Testing tab shows it.</summary>
    public string AssignmentText { get; }

    /// <summary>The release pin fallback notice, or empty.</summary>
    public string NoticeText { get; }

    /// <summary>True when there is a notice.</summary>
    public bool HasNotice => NoticeText.Length > 0;

    /// <summary>The equipment the whole suite needs.</summary>
    public IReadOnlyList<string> Equipment { get; }

    /// <summary>The equipment as one line ("Equipment: ...").</summary>
    public string EquipmentLine => $"Equipment: {string.Join(" · ", Equipment)}";

    /// <summary>True when the suite lists equipment.</summary>
    public bool HasEquipment => Equipment.Count > 0;

    /// <summary>The suite's general notes.</summary>
    public IReadOnlyList<string> GeneralNotes { get; }

    /// <summary>True when the suite has general notes.</summary>
    public bool HasGeneralNotes => GeneralNotes.Count > 0;

    /// <summary>The suite constants, one line each ("Name = value unit").</summary>
    public IReadOnlyList<string> Constants { get; }

    /// <summary>The suite constants as one line ("Constants: ...").</summary>
    public string ConstantsLine => $"Constants: {string.Join(" · ", Constants)}";

    /// <summary>True when the suite has constants.</summary>
    public bool HasConstants => Constants.Count > 0;

    /// <summary>The sections in suite order, each with its tests.</summary>
    public IReadOnlyList<SuiteViewerSection> Sections { get; }

    /// <summary>How many tests the resolved suite has.</summary>
    public int TestCount { get; }

    /// <summary>The count as text ("12 tests in 4 sections").</summary>
    public string CountText => $"{TestCount} test{(TestCount == 1 ? "" : "s")} in {Sections.Count} section{(Sections.Count == 1 ? "" : "s")}";

    /// <summary>Closes the dialog and lets go of the loaded step images.</summary>
    [RelayCommand]
    private void Close()
    {
        ReleaseImages();
        _dialog.Close(this);
    }

    // ------------------------------------------------------------------ step images

    /// <summary>Where the step images are read from; a test points it at a temporary folder. Set it before the pictures are loaded.</summary>
    internal ContentImageStore StepImageStore
    {
        get => _stepImageStore;
        set => _stepImageStore = value;
    }

    /// <summary>Every walkthrough step of every test shown, in the order shown.</summary>
    private IEnumerable<WalkthroughStepDisplay> AllSteps => Sections.SelectMany(s => s.Tests).SelectMany(t => t.Steps);

    /// <summary>Opens a step image full size, given a title and the picture's file; by default it opens in the document viewer. Null: pictures don't open.</summary>
    public Action<string, string>? ImageOpener
    {
        get => _imageOpener;
        set
        {
            _imageOpener = value;
            foreach (var step in AllSteps) step.SetOpener(value);
        }
    }

    /// <summary>The dialog layer inside View Suite, where a step picture opens full size over the suite (the same pattern as the testing dialog).</summary>
    public DialogManager InnerDialog { get; } = CreateInnerDialog();

    private static DialogManager CreateInnerDialog()
    {
        var manager = new DialogManager();
        manager.Register<Olympus_2.Views.DocumentViewerView, DocumentViewerViewModel>();
        return manager;
    }

    /// <summary>Opens a step image full size in the document viewer, on <see cref="InnerDialog"/> over this dialog.</summary>
    internal void OpenStepImage(string title, string file)
    {
        var viewer = new DocumentViewerViewModel(InnerDialog, title, file);
        InnerDialog.CreateDialog(viewer).Dismissible().Show();
        _ = viewer.LoadAsync();
    }

    /// <summary>The load that <see cref="EnsureImagesLoading"/> started (completed when none has started).</summary>
    internal Task ImagesLoad { get; private set; } = Task.CompletedTask;

    /// <summary>How many times <see cref="LoadImagesAsync"/> was called (for tests).</summary>
    internal int ImageLoadRequests { get; private set; }

    /// <summary>How many loads got as far as showing their pictures; a load that a newer one replaced is not counted (for tests).</summary>
    internal int ImageLoadsApplied { get; private set; }

    /// <summary>Starts loading the step images when the dialog is first shown; later calls do nothing.</summary>
    public void EnsureImagesLoading()
    {
        if (_imagesRequested) return;
        ImagesLoad = LoadImagesAsync();
    }

    /// <summary>
    /// Loads the step images of every test shown: the files are read on the thread pool and each picture is made on the UI thread. A step
    /// whose file is missing (or whose folder is missing, or that can't be decoded) shows "Image missing"; nothing here throws. A second
    /// call replaces a load that is still running, so only the newest request shows its pictures.
    /// </summary>
    public async Task LoadImagesAsync()
    {
        _imagesRequested = true;
        ImageLoadRequests++;
        var version = Interlocked.Increment(ref _loadVersion);
        var pending = AllSteps.Where(s => s.HasImage).ToList();
        if (pending.Count == 0) return;

        var store = _stepImageStore;
        var paths = pending.Select(s => s.ImagePath).ToList();
        bool isCurrent;
        byte[]?[] bytes;
        try
        {
            (isCurrent, bytes) = await _latest.Run(ct => Task.Run(() =>
            {
                var read = new byte[]?[paths.Count];
                for (var i = 0; i < paths.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    read[i] = store.ReadBytes(paths[i]);
                }
                return read;
            }, ct));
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

    /// <summary>Lets go of the loaded pictures and discards the result of a load that is still running (the dialog has closed).</summary>
    public void ReleaseImages()
    {
        _imagesRequested = false;
        Interlocked.Increment(ref _loadVersion);
        _latest.Cancel();
        foreach (var step in AllSteps) step.ReleaseImage();
    }

    /// <summary>Lets go of the loaded step images.</summary>
    public void Dispose() => ReleaseImages();
}
