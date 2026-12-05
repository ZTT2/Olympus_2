using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>How Tests and Outline shows the draft (the View switch, redesign C1 stage 3; the one-View-switch rule).</summary>
public enum DesignerView
{
    /// <summary>The selected test in the editor beside the outline.</summary>
    Editor,

    /// <summary>The formula dependency graph: what each test reads and what reads it.</summary>
    Graph,

    /// <summary>The suite as text, the selected test's formula and limits editable with completions.</summary>
    Code
}

/// <summary>The Test Suites page: the View switch of Tests and Outline and the Graph and Code views. The selection is the draft's selected test in every view.</summary>
public partial class TestSuitesViewModel
{
    /// <summary>The view shown on Tests and Outline.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEditorView), nameof(IsGraphView), nameof(IsCodeView), nameof(ShowsPreviewSwitch))]
    private DesignerView _designerView = DesignerView.Editor;

    /// <summary>True in the Editor view.</summary>
    public bool IsEditorView { get => DesignerView == DesignerView.Editor; set { if (value) DesignerView = DesignerView.Editor; } }

    /// <summary>True in the Graph view.</summary>
    public bool IsGraphView { get => DesignerView == DesignerView.Graph; set { if (value) DesignerView = DesignerView.Graph; } }

    /// <summary>True in the Code view.</summary>
    public bool IsCodeView { get => DesignerView == DesignerView.Code; set { if (value) DesignerView = DesignerView.Code; } }

    /// <summary>The formula graph of the open draft (built when the Graph view shows, and again after each validation there).</summary>
    [ObservableProperty] private SuiteFormulaGraph? _formulaGraph;

    /// <summary>The suite as code, one block per test in outline order (built when the Code view shows).</summary>
    public ObservableCollection<CodeBlock> CodeBlocks { get; } = new();

    private string? _graphData;   // a selected page value in the graph (tests are the draft's selection)

    /// <summary>The node selected in the graph: the draft's selected test, or a page value picked in the graph.</summary>
    public string? GraphSelectedId
    {
        get => _graphData ?? Draft?.SelectedTest?.Id;
        set
        {
            if (Draft?.Definition.Find(value ?? string.Empty) is { } test)
            {
                _graphData = null;
                if (!ReferenceEquals(Draft.SelectedTest, test)) Draft.SelectedTest = test;
            }
            else _graphData = value;
            RefreshGraphSelection();
        }
    }

    /// <summary>The selected node's name, for the graph's side panel.</summary>
    public string GraphSelectedLabel => GraphSelectedId is { } id && FormulaGraph?.Node(id) is { } node ? node.Label : "Nothing selected";

    /// <summary>What the selected node reads.</summary>
    public IReadOnlyList<GraphNode> GraphReadsFrom => GraphSelectedId is { } id && FormulaGraph is { } g ? g.ReadsFrom(id).ToList() : new List<GraphNode>();

    /// <summary>What reads the selected node.</summary>
    public IReadOnlyList<GraphNode> GraphUsedBy => GraphSelectedId is { } id && FormulaGraph is { } g ? g.UsedBy(id).ToList() : new List<GraphNode>();

    /// <summary>True when the selected graph node is a test (Open In Editor applies).</summary>
    public bool GraphSelectionIsTest => _graphData is null && Draft?.SelectedTest is not null;

    partial void OnDesignerViewChanged(DesignerView value) => RefreshDesignerView();

    /// <summary>Selects a test from the Graph or Code view (the shared selection).</summary>
    [RelayCommand]
    private void SelectTest(SuiteTest? test)
    {
        if (Draft is { } draft && test is not null && !ReferenceEquals(draft.SelectedTest, test)) draft.SelectedTest = test;
    }

    /// <summary>Open In Editor (Graph view): the Editor view with the same test.</summary>
    [RelayCommand]
    private void OpenInEditor() => DesignerView = DesignerView.Editor;

    /// <summary>True on Tests and Outline, where the View switch shows.</summary>
    public bool ShowsViewSwitch => Screen == SuiteScreen.Outline;

    /// <summary>
    /// Builds what the Graph or Code view shows from the draft as it is now. Only while that view is on screen (Tests and Outline on the
    /// Suites tab): every other screen leaves it until the outline shows again.
    /// </summary>
    private void RefreshDesignerView()
    {
        if (Draft is not { } draft || Screen != SuiteScreen.Outline || !IsSuitesTab) return;
        if (DesignerView == DesignerView.Graph) FormulaGraph = SuiteFormulaGraph.Build(draft.Definition);
        if (DesignerView == DesignerView.Code)
        {
            var selected = draft.SelectedTest;
            var blocks = draft.OutlineOrder().Select(t => new CodeBlock(t, ReferenceEquals(t, selected))).ToList();
            CodeBlocks.Clear();
            foreach (var b in blocks) CodeBlocks.Add(b);
        }
        RefreshGraphSelection();
    }

    partial void OnFormulaGraphChanged(SuiteFormulaGraph? value) => RefreshGraphSelection();

    private void RefreshGraphSelection()
    {
        OnPropertyChanged(nameof(GraphSelectedId));
        OnPropertyChanged(nameof(GraphSelectedLabel));
        OnPropertyChanged(nameof(GraphReadsFrom));
        OnPropertyChanged(nameof(GraphUsedBy));
        OnPropertyChanged(nameof(GraphSelectionIsTest));
        foreach (var block in CodeBlocks) block.IsSelected = ReferenceEquals(block.Test, Draft?.SelectedTest);
    }

    /// <summary>A new draft (or none) is open: a page value picked in the old draft's graph does not carry over.</summary>
    private void ResetDesignerViewForDraft()
    {
        _graphData = null;
        RefreshDesignerView();
    }

    /// <summary>The draft changed (an edit was validated, or its selection moved): the Graph and Code views follow.</summary>
    private void OnDraftChangedForViews(PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteDraftViewModel.SelectedTest))
        {
            _graphData = null;
            RefreshGraphSelection();
        }
        else if (e.PropertyName == nameof(SuiteDraftViewModel.ProblemsChipText) && DesignerView != DesignerView.Editor) RefreshDesignerView();
    }
}

/// <summary>One test of the Code view: its header line and its body lines, the suite's text form of the test.</summary>
public sealed partial class CodeBlock : ObservableObject
{
    /// <summary>Creates the block of <paramref name="test"/>.</summary>
    public CodeBlock(SuiteTest test, bool selected)
    {
        Test = test;
        _isSelected = selected;
        Header = $"test {test.Id} \"{test.Name}\"" + (string.IsNullOrWhiteSpace(test.Section) ? string.Empty : $"   # {test.Section}");
        IsEditable = !test.IsChecklist && !test.IsInformational;
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(test.Applies)) lines.Add($"  when {test.Applies}");
        if (!string.IsNullOrWhiteSpace(test.Formula)) lines.Add($"  result = {test.Formula}" + (string.IsNullOrWhiteSpace(test.ResultUnit) ? string.Empty : $"   # {test.ResultUnit}"));
        if (test.Limits is { } l)
        {
            if (!string.IsNullOrWhiteSpace(l.Min)) lines.Add($"  pass when result {(l.MinExclusive ? ">" : ">=")} {l.Min}");
            if (!string.IsNullOrWhiteSpace(l.Max)) lines.Add($"  pass when result {(l.MaxExclusive ? "<" : "<=")} {l.Max}");
            if (!string.IsNullOrWhiteSpace(l.Pass)) lines.Add($"  pass when {l.Pass}");
        }
        if (lines.Count == 0) lines.Add(test.IsInformational ? "  report only" : "  # no formula yet");
        Body = string.Join("\n", lines);
    }

    /// <summary>The suite test.</summary>
    public SuiteTest Test { get; }

    /// <summary>False for a checklist or informational test: it has no result formula and limits to edit here.</summary>
    public bool IsEditable { get; }

    /// <summary>"test id "Name"   # Group".</summary>
    public string Header { get; }

    /// <summary>The when, result and pass lines.</summary>
    public string Body { get; }

    /// <summary>True for the selected test: its block shows the formula and limit editors.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsNotSelected))] private bool _isSelected;

    /// <summary>True for every other test (its block is read-only text).</summary>
    public bool IsNotSelected => !IsSelected;
}
