using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation.Workspaces;

/// <summary>
/// The Pipeline canvas (step 6.12c): the acquisition as a left-to-right graph of nodes (phantom → unit and technique → primary →
/// scatter → detector → noise → reconstruct → image), each with its status, key value and stage preview; the selected node's
/// Set-up in the inspector; Reconstructions, Ground truth and Details in the bottom drawer. Its own state is presentation only (the
/// selected node, whether the inspector shows, the drawer's tab, which is the study's side-panel tab); every setting and command stays
/// on <see cref="StudyScreenViewModel"/>. The view calls <see cref="Activate"/> while it is on screen and <see cref="Deactivate"/>
/// when it leaves, so a workspace switched away is not kept alive by the study screen.
/// </summary>
public sealed partial class PipelineWorkspaceViewModel : WorkspaceViewModel
{
    /// <summary>The section names of the Set-up panel that have no recipe part (a ribbon button may ask for them).</summary>
    private const string PlacementSection = "Placement", GeometrySection = "Geometry", DetectorSection = "Detector";

    private bool _active;
    private int _previewGeneration;
    private string? _previewKey;

    public PipelineWorkspaceViewModel(StudyScreenViewModel study) : base(study)
    {
        // The study screen makes its first workspace before its own Set-up exists: the nodes are filled in by Activate.
        Nodes = PipelineNode.CreateAll();
        _selectedNode = NodeForSection(study.RequestedSetupSection) ?? Node(PipelineStage.Technique);
    }

    public override SimulationLayout Layout => SimulationLayout.Pipeline;

    /// <summary>The viewer's ribbon tabs sit in the canvas toolbar over the image, the row of tool groups hidden at first.</summary>
    public override bool HostsViewerRibbon => true;

    /// <inheritdoc />
    public override bool StartsViewerRibbonMinimised => true;

    /// <summary>The stage graph's nodes in graph order.</summary>
    public IReadOnlyList<PipelineNode> Nodes { get; }

    /// <summary>The node whose inspector is shown (one is always selected).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPhantomPart), nameof(ShowsTechniquePart), nameof(ShowsPrimaryPart), nameof(ShowsScatterPart))]
    [NotifyPropertyChangedFor(nameof(ShowsDetectorPart), nameof(ShowsNoisePart), nameof(ShowsReconstructPart), nameof(ShowsImagePart))]
    private PipelineNode _selectedNode;

    // Which part of the inspector shows: the selected node's.
    public bool ShowsPhantomPart => Shows(PipelineStage.Phantom);
    public bool ShowsTechniquePart => Shows(PipelineStage.Technique);
    public bool ShowsPrimaryPart => Shows(PipelineStage.Primary);
    public bool ShowsScatterPart => Shows(PipelineStage.Scatter);
    public bool ShowsDetectorPart => Shows(PipelineStage.Detector);
    public bool ShowsNoisePart => Shows(PipelineStage.Noise);
    public bool ShowsReconstructPart => Shows(PipelineStage.Reconstruct);
    public bool ShowsImagePart => Shows(PipelineStage.Image);

    // While a list rebuilds its items its selection may pass through null for a moment.
    private bool Shows(PipelineStage stage) => (SelectedNode as PipelineNode)?.Stage == stage;

    /// <summary>The inspector beside the image is shown (the canvas toolbar's Inspector toggle; Enter on a node shows it).</summary>
    [ObservableProperty] private bool _isInspectorOpen = true;

    /// <summary>The bottom drawer's tab (0 Reconstructions, 1 Ground truth, 2 Details): the study's side-panel tab less one, so a switch keeps it.</summary>
    public int DrawerTab
    {
        get => Math.Max(0, Study.SelectedSidePanelTab - 1);
        set
        {
            if (value < 0 || Study.SelectedSidePanelTab == value + 1) return;
            Study.SelectedSidePanelTab = value + 1;
            OnPropertyChanged();
        }
    }

    /// <summary>The node of a stage.</summary>
    public PipelineNode Node(PipelineStage stage) => Nodes[(int)stage];

    // A list that clears its selection (while its items are rebuilt) never leaves the inspector empty.
    partial void OnSelectedNodeChanged(PipelineNode value)
    {
        if (value is null) SelectedNode = Node(PipelineStage.Technique);
    }

    /// <summary>The node that a recipe part or a ribbon button's Set-up section opens (the Set-up panel's section names).</summary>
    internal PipelineNode? NodeForSection(string? section) => section switch
    {
        StudyStates.PhantomSection or PlacementSection => Node(PipelineStage.Phantom),
        StudyStates.UnitSection or StudyStates.TechniqueSection or GeometrySection => Node(PipelineStage.Technique),
        StudyStates.PhysicsSection => Node(PipelineStage.Primary),
        DetectorSection => Node(PipelineStage.Detector),
        StudyStates.ReconstructionSection => Node(PipelineStage.Reconstruct),
        _ => null,
    };

    // ------------------------------------------------------------------ on screen

    /// <summary>The view is on screen: follow the study (its state, job, set-up and reconstructions) and draw the stage previews.</summary>
    internal void Activate()
    {
        if (_active) return;
        _active = true;
        Study.PropertyChanged += OnStudyChanged;
        Study.Setup.PropertyChanged += OnSetupChanged;
        Study.RecipeParts.CollectionChanged += OnListChanged;
        Study.Reconstructions.CollectionChanged += OnListChanged;
        Refresh();
        OnPropertyChanged(nameof(DrawerTab));
        StartPreviews();
    }

    /// <summary>The view left the screen: stop following the study.</summary>
    internal void Deactivate()
    {
        if (!_active) return;
        _active = false;
        Study.PropertyChanged -= OnStudyChanged;
        Study.Setup.PropertyChanged -= OnSetupChanged;
        Study.RecipeParts.CollectionChanged -= OnListChanged;
        Study.Reconstructions.CollectionChanged -= OnListChanged;
        _previewGeneration++;
        _previewKey = null;
        // the previews are drawn again when the view comes back; their bitmaps are let go now
        foreach (var node in Nodes) node.ShowPreview(null);
    }

    private void OnStudyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(StudyScreenViewModel.SelectedSidePanelTab):
                OnPropertyChanged(nameof(DrawerTab));
                break;
            case nameof(StudyScreenViewModel.RequestedSetupSection):
                if (NodeForSection(Study.RequestedSetupSection) is not { } node) break;
                SelectedNode = node;
                IsInspectorOpen = true;
                break;
            case nameof(StudyScreenViewModel.State) or nameof(StudyScreenViewModel.IsMissing) or nameof(StudyScreenViewModel.ShownReconstruction):
                Refresh();
                StartPreviews();
                break;
            case nameof(StudyScreenViewModel.StageSteps) or nameof(StudyScreenViewModel.Job) or nameof(StudyScreenViewModel.JobPercent):
                Refresh();
                break;
        }
    }

    private void OnSetupChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void OnListChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Refresh();
        if (ReferenceEquals(sender, Study.Reconstructions)) StartPreviews();
    }

    // ------------------------------------------------------------------ status and key values

    /// <summary>Every node's status (from the study's state and job, as the job strip shows them) and key value (from its set-up).</summary>
    internal void Refresh()
    {
        var job = new PipelineJobView(Study.State, Study.IsMissing, Study.IsQueued, Study.HasReconstructionJob, Study.Job?.Progress ?? 0,
            Study.StageSteps, Study.ShowsFilesMissing);
        foreach (var node in Nodes)
        {
            node.Status = PipelineNode.StatusFor(node.Stage, node.PipelineStages, job);
            node.KeyValue = KeyValueOf(node.Stage);
        }
    }

    /// <summary>
    /// The value a node shows under its status: "ACR CT 464 (simulated)", "120 kV · 200 mAs", "Monte Carlo · corrected", and the
    /// Reconstruct node's kernel with the method and IR strength, "Br40f · SAFIRE-style 3" (review finding 7 of 6B).
    /// Primary, Scatter and Noise say what the recipe actually ran for a Complete study (its fingerprint) and what the set-up will run
    /// otherwise ("Off in Preview" for a Preview-quality study's scatter).
    /// </summary>
    private string KeyValueOf(PipelineStage stage)
    {
        var setup = Study.Setup;
        string Part(string section) => Study.RecipeParts.FirstOrDefault(p => p.Section == section)?.Text ?? string.Empty;
        if (stage == PipelineStage.Image) return ImageValue();
        if (stage == PipelineStage.Phantom) return Part(StudyStates.PhantomSection);
        if (!setup.IsLoaded) return string.Empty;
        return stage switch
        {
            PipelineStage.Technique => Join(Part(StudyStates.UnitSection), FieldText(setup.Kv), FieldText(setup.MAs)),
            PipelineStage.Primary => RunValues().PrimaryText,
            PipelineStage.Scatter => setup.Scatter is null ? string.Empty
                : RunValues().ScatterText(model => setup.ScatterChoices.FirstOrDefault(c => c.Model == model)?.Label ?? model.ToString()),
            PipelineStage.Detector => setup.DetectorText,
            PipelineStage.Noise => RunValues().NoiseText,
            _ => setup.Kernel is { Length: > 0 } kernel ? Join(kernel, setup.MethodText) : string.Empty,
        };
    }

    /// <summary>The recipe that ran (a Complete study's fingerprint) or that the set-up will run.</summary>
    private PipelineRunValues RunValues()
    {
        if (Study.State == SimulatedStudyState.Complete && PipelineRunValues.FromFingerprint(Study.StoredFingerprintJson) is { } ran) return ran;
        var setup = Study.Setup;
        var physics = new StudyPhysics(setup.Scatter?.Model ?? ScatterModel.Off, setup.ScatterCorrection, setup.BoneCorrection, setup.Noise, setup.AntiScatterGrid);
        return PipelineRunValues.FromSetup(setup.IsPreviewQuality ? SimulationQuality.Preview : SimulationQuality.Realistic, physics);
    }

    private static string FieldText(UnitNumberField field) =>
        double.IsNaN(field.Value) ? string.Empty : string.Create(CultureInfo.CurrentCulture, $"{field.Value:0.#} {field.Unit}");

    private static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => p.Length > 0));

    private string ImageValue() => Study.Reconstructions.Count switch
    {
        0 => Study.State == SimulatedStudyState.Complete ? string.Empty : "Not acquired",
        1 => "1 reconstruction",
        var n => string.Create(CultureInfo.CurrentCulture, $"{n} reconstructions"),
    };

    // ------------------------------------------------------------------ stage previews

    private void StartPreviews() => _ = AttemptAsync(LoadPreviewsAsync, "The stage previews could not be drawn.");

    /// <summary>
    /// Draws each node's stage preview on the thread pool (from the simulation cache when it is there, plan §3.0) and shows it on the UI
    /// thread; a stage that keeps nothing on disk and wrote no preview shows none. Drawn again only when the study, its state or its
    /// default reconstruction changes.
    /// </summary>
    private async Task LoadPreviewsAsync()
    {
        if (!_active || Study.StagePreviewSource() is not { } source) return;
        var key = string.Join("|", source.StudyUid, Study.State, source.ReconstructionFolder);
        if (key == _previewKey) return;
        _previewKey = key;
        var generation = ++_previewGeneration;
        var store = SimulationStore.Default;
        // The UI thread's dispatcher, taken here (on it): a worker thread never touches Dispatcher.UIThread itself.
        var dispatcher = Dispatcher.UIThread;
        // Before the study is Complete only the phantom has something to draw (the raw data and reconstruction do not exist yet).
        var complete = Study.State == SimulatedStudyState.Complete;
        foreach (var node in Nodes.Where(n => n.PreviewStage is { } stage && (complete || stage == SimulationStageNames.Rasterise)).ToList())
        {
            var path = await SimulationThumbnails.StagePreviewAsync(store, source, node.PreviewStage!);
            if (generation != Volatile.Read(ref _previewGeneration)) return;
            // The picture is shown on the UI thread, whatever thread the continuation ran on.
            dispatcher.Post(() =>
            {
                if (_active && generation == _previewGeneration) node.ShowPreview(path is null ? null : StudiesTabViewModel.LoadBitmap(path));
            });
        }
    }
}
