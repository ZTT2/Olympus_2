using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>An entry of the study header's ⋯ menu (later steps add Reconstruct…, Compare Physics… and the others).</summary>
public sealed record StudyMenuEntry(string Header, IRelayCommand Command, bool IsDestructive = false);

/// <summary>
/// The study screen of the Simulation page: one simulated study, full width, opened from the Studies tab. It owns every
/// state and command of the screen (listed by <see cref="Commands"/>); a workspace is a thin wrapper placed in
/// <see cref="Workspace"/> (plan §3.0). A child view model (D52): no reference to the page; Back, the Primary and opening
/// another study leave through events, toasts through a delegate. It owns and disposes the hosted viewer.
/// </summary>
public sealed partial class StudyScreenViewModel : ViewModelBase, IDisposable
{
    private readonly Action<string, string, bool>? _notify;
    private bool _disposed;

    /// <param name="studyId">The simulated study shown.</param>
    /// <param name="notify">Where toasts go (the page's toast host).</param>
    /// <param name="settings">The signed-in account's simulation settings; read from <see cref="UserSimulationSettingsManager"/> when null.</param>
    /// <param name="dialog">The page's dialogs (Delete asks first); without one, Delete deletes at once (tests).</param>
    public StudyScreenViewModel(int studyId, Action<string, string, bool>? notify = null, UserSimulationSettings? settings = null,
        DialogManager? dialog = null)
    {
        StudyId = studyId;
        _notify = notify;
        _dialog = dialog;
        Viewer = new DicomViewerViewModel(HostedViewerOptions);
        _settings = settings ?? UserSimulationSettingsManager.Get();
        _workspace = WorkspaceViewModel.For(_settings.Layout, this);
        ApplyViewerChrome();
        Viewer.EmptyPaneText = EmptyViewerDraftText;
        _showLayoutHint = !_settings.LayoutHintSeen;
        _isAutoPreview = _settings.AutoPreview;
        Setup = new StudySetupViewModel(OnSetupChanged);
        WorkspaceChoices = SimulationLayouts.All.Select(l => new WorkspaceChoice(l, l == _settings.Layout, SwitchWorkspaceCommand)).ToList();
        MoreEntries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMoreEntries));
        _acquireAgainEntry = new StudyMenuEntry("Acquire Again", AcquireAgainCommand);
        AddActionEntries();
        InitReconstructions();
        Commands = new SimulationCommands(this);
        SubscribeJobs();
        StartBenchmark();
        LoadTask = Load();
    }

    /// <summary>The first read of the study (a caller that opens the screen to run one of its commands awaits it).</summary>
    public Task LoadTask { get; }

    /// <summary>The hosted viewer's options: read-only, nothing saved, inside the page (no Pop out), its full chrome.</summary>
    public static ViewerHostOptions HostedViewerOptions =>
        new(ReadOnly: true, SaveAnnotations: false) { InPage = true, Chrome = ViewerChrome.Full };

    public int StudyId { get; }

    /// <summary>The study's reconstructions are shown here: the one viewer of the screen, owned and disposed by it.</summary>
    public DicomViewerViewModel Viewer { get; }

    /// <summary>Every command of the study screen and where it may be shown (the parity tests read it).</summary>
    public SimulationCommands Commands { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chip), nameof(Primary), nameof(PrimaryLabel), nameof(PrimaryKeyText), nameof(PrimaryTip), nameof(HasPrimary), nameof(HasMessage))]
    [NotifyPropertyChangedFor(nameof(ShowsPreviewPane), nameof(ShowsJobStrip), nameof(IsSetupLocked), nameof(SetupLockText), nameof(ShowsDuplicateToChange), nameof(IsDraftStudy))]
    [NotifyCanExecuteChangedFor(nameof(AcquireCommand), nameof(PreviewImageCommand), nameof(CopyDetailsCommand))]
    private SimulatedStudyState _state = SimulatedStudyState.Draft;

    [ObservableProperty] private string _name = string.Empty;

    /// <summary>Under the header for Failed and Interrupted: the error the study keeps.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    /// <summary>True when the study no longer exists (deleted elsewhere).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Primary), nameof(PrimaryLabel), nameof(PrimaryKeyText), nameof(PrimaryTip), nameof(HasPrimary))]
    [NotifyPropertyChangedFor(nameof(ShowsPreviewPane), nameof(ShowsJobStrip), nameof(IsSetupLocked), nameof(IsDraftStudy), nameof(ShowsHeaderNotes))]
    [NotifyCanExecuteChangedFor(nameof(StartRenameCommand), nameof(DuplicateCommand), nameof(DeleteCommand), nameof(AcquireCommand), nameof(PreviewImageCommand))]
    private bool _isMissing;

    /// <summary>The Set-up section a recipe part asked for (the Set-up panel, step 6.5a, opens it).</summary>
    [ObservableProperty] private string? _requestedSetupSection;

    /// <summary>The side panel's tab in the workspaces that have one (0 Set-up, 1 Reconstructions, 2 Ground truth, 3 Details).</summary>
    [ObservableProperty] private int _selectedSidePanelTab;

    /// <summary>The status chip: the state's, or while Running "Queued" or "Running n %" from the study's job.</summary>
    public StudyStateChip Chip => JobChip() ?? (ShowsFilesMissing ? StudyStates.FilesMissingChip : StudyStates.ChipFor(State));

    /// <summary>The study's Uid once it has been read (jobs name their study by Uid).</summary>
    public string? StudyUid => _stored?.Uid;

    /// <summary>The Primary by state; a Complete study whose reconstruction files are missing offers Reconstruct… (raw data here) or Acquire Again.</summary>
    public StudyPrimary Primary => IsMissing ? StudyPrimary.None
        : ShowsFilesMissing ? (HasRawData ? StudyPrimary.Reconstruct : StudyPrimary.AcquireAgain)
        : StudyStates.PrimaryFor(State);

    public string PrimaryLabel => StudyStates.LabelFor(Primary);

    /// <summary>The Primary's key, shown on the button (SRD-06), or null.</summary>
    public string? PrimaryKeyText => StudyStates.KeyFor(Primary);

    public string PrimaryTip => PrimaryKeyText is { } key ? $"{PrimaryLabel} ({key})" : PrimaryLabel;

    public bool HasPrimary => Primary != StudyPrimary.None;

    public bool HasMessage => !string.IsNullOrWhiteSpace(Message)
                              && State is SimulatedStudyState.Failed or SimulatedStudyState.Interrupted;

    /// <summary>The recipe line: phantom · simulated unit · quality.</summary>
    public BulkObservableCollection<RecipePart> RecipeParts { get; } = new();

    /// <summary>The ⋯ menu's entries; the button is hidden while there are none.</summary>
    public ObservableCollection<StudyMenuEntry> MoreEntries { get; } = new();

    public bool HasMoreEntries => MoreEntries.Count > 0;

    /// <summary>The opening of the default reconstruction in the viewer (tests await it).</summary>
    public Task ViewerTask { get; private set; } = Task.CompletedTask;

    /// <summary>Back to Studies was chosen.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Reads the study again (after a state change elsewhere, F5), and the study browser's list with it.</summary>
    public Task Load()
    {
        var id = StudyId;
        return Loading.Run("the simulated study", () => Read(id), Apply);
    }

    private sealed record ReadResult(SimulatedStudy? Study, string? Folder, string ReconstructionName, IReadOnlyList<StudyRow> Browser,
        SimulatedUnitPhysics? UnitPhysics = null, IReadOnlyList<ReconstructionRow>? Reconstructions = null, bool HasRawData = false);

    private static ReadResult Read(int id)
    {
        var browser = SimulationManager.All().Select(StudyRow.From).ToList();
        var study = SimulationManager.Get(id);
        // A saved simulated unit's physics defaults are what a new study's Physics starts with (a built-in's are the defaults).
        var physics = study?.SimulatedUnitId is { } unitId && SimulatedUnitManager.Get(unitId) is { } unit ? SimulatedUnitPhysics.FromJson(unit.PhysicsJson) : null;
        if (study is not { State: SimulatedStudyState.Complete }) return new(study, null, string.Empty, browser, physics);
        var store = SimulationStore.Default;
        var rows = SimulationManager.Reconstructions(id).Select(r => ReconstructionRow.From(r, store)).ToList();
        var shown = rows.FirstOrDefault(r => r.IsDefault) ?? rows.FirstOrDefault();
        return new(study, shown is { HasFiles: true } ? shown.Folder : null, shown?.Name ?? string.Empty, browser, physics, rows,
            !store.RawDataNotOnThisComputer(study.Uid));
    }

    private void Apply(ReadResult result)
    {
        if (_disposed) return;
        ApplyBrowser(result.Browser);
        IsMissing = result.Study is null;
        if (result.Study is not { } study)
        {
            Name = "Study not found";
            RecipeParts.ReplaceAll(Array.Empty<RecipePart>());
            RunPrimaryCommand.NotifyCanExecuteChanged();
            return;
        }
        Name = study.Name;
        State = study.State;
        Message = study.Error;
        RecipeParts.ReplaceAll(StudyStates.RecipeOf(study));
        RunPrimaryCommand.NotifyCanExecuteChanged();
        ApplyActions(study, result.Folder, result.ReconstructionName);
        ApplySetup(study, result.UnitPhysics);
        ApplyReconstructions(study, result.Reconstructions ?? Array.Empty<ReconstructionRow>(), result.HasRawData);
        AcquireCommand.NotifyCanExecuteChanged();
        AcquireSeriesCommand.NotifyCanExecuteChanged();
        AddToCbtCommand.NotifyCanExecuteChanged();
        PreviewImageCommand.NotifyCanExecuteChanged();
        RefreshJob();
        PreviewOnFirstRead();
        // Observed: a reconstruction that can't be read is logged and toasted, never an unobserved task.
        if (result.Folder is { } folder) ViewerTask = TryAsync("Open the reconstruction", () => OpenInHostedViewer(folder), failure: "Could not open the reconstruction.");
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(HasPrimary))]
    private void RunPrimary()
    {
        if (!HasPrimary) return;
        var primary = Primary;
        // Export DICOM… (step 6.10a); Acquire, Retry and Acquire Again queue the acquisition (step 6.6a); a Complete study whose files
        // are missing offers Reconstruct… or Acquire Again (step 6.7).
        if (primary == StudyPrimary.ExportDicom && ExportDicomCommand.CanExecute(null)) ExportDicomCommand.Execute(null);
        else if (primary == StudyPrimary.Reconstruct && ReconstructCommand.CanExecute(null)) ReconstructCommand.Execute(null);
        else if (primary == StudyPrimary.AcquireAgain && State == SimulatedStudyState.Complete && AcquireAgainCommand.CanExecute(null)) AcquireAgainCommand.Execute(null);
        else if (primary is StudyPrimary.Acquire or StudyPrimary.Retry or StudyPrimary.AcquireAgain && AcquireCommand.CanExecute(null)) AcquireCommand.Execute(null);
    }

    /// <summary>
    /// A recipe part or a ribbon button was chosen: Focus Image is left (the side panel is hidden under it), the Set-up tab opens and
    /// the Set-up panel scrolls to the section (asked again even when it is the same one).
    /// </summary>
    [RelayCommand]
    private void OpenSetupSection(string? section)
    {
        IsFocusImage = false;
        SelectedSidePanelTab = 0;
        RequestedSetupSection = null;
        RequestedSetupSection = section;
    }

    /// <summary>The Set-up panel's control of a recipe part's section (the phantom card sits with Placement, the unit with Technique).</summary>
    public static string SetupSectionControlName(string section) => section switch
    {
        StudyStates.PhantomSection => "PlacementSection",
        StudyStates.UnitSection or StudyStates.TechniqueSection => "TechniqueSection",
        _ => section + "Section",
    };

    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (_notify is not null) _notify(title, message, success);
        else base.NotifyUser(title, message, success);
    }

    public void Dispose()
    {
        if (_disposed) return;
        DisposeActions();
        DisposeSetup();
        DisposeJob();
        DisposeReconstructions();
        _disposed = true;
        DisposePreview();
        Viewer.Dispose();
    }
}
