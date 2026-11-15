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
        _showLayoutHint = !_settings.LayoutHintSeen;
        WorkspaceChoices = SimulationLayouts.All.Select(l => new WorkspaceChoice(l, l == _settings.Layout, SwitchWorkspaceCommand)).ToList();
        MoreEntries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMoreEntries));
        AddActionEntries();
        Commands = new SimulationCommands(this);
        _ = Load();
    }

    /// <summary>The hosted viewer's options: read-only, nothing saved, inside the page (no Pop out), its full chrome.</summary>
    public static ViewerHostOptions HostedViewerOptions =>
        new(ReadOnly: true, SaveAnnotations: false) { InPage = true, Chrome = ViewerChrome.Full };

    public int StudyId { get; }

    /// <summary>The study's reconstructions are shown here: the one viewer of the screen, owned and disposed by it.</summary>
    public DicomViewerViewModel Viewer { get; }

    /// <summary>Every command of the study screen and where it may be shown (the parity tests read it).</summary>
    public SimulationCommands Commands { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Chip), nameof(Primary), nameof(PrimaryLabel), nameof(HasPrimary), nameof(HasMessage))]
    private SimulatedStudyState _state = SimulatedStudyState.Draft;

    [ObservableProperty] private string _name = string.Empty;

    /// <summary>Under the header for Failed and Interrupted: the error the study keeps.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    /// <summary>True when the study no longer exists (deleted elsewhere).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Primary), nameof(PrimaryLabel), nameof(HasPrimary))]
    [NotifyCanExecuteChangedFor(nameof(StartRenameCommand), nameof(DuplicateCommand), nameof(DeleteCommand))]
    private bool _isMissing;

    /// <summary>The Set-up section a recipe part asked for (the Set-up panel, step 6.5a, opens it).</summary>
    [ObservableProperty] private string? _requestedSetupSection;

    public StudyStateChip Chip => StudyStates.ChipFor(State);

    public StudyPrimary Primary => IsMissing ? StudyPrimary.None : StudyStates.PrimaryFor(State);

    public string PrimaryLabel => StudyStates.LabelFor(Primary);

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

    /// <summary>The header's Primary was chosen (Acquire, Export DICOM…, Retry, Acquire Again); the job steps handle it.</summary>
    public event EventHandler<StudyPrimary>? PrimaryRequested;

    /// <summary>Reads the study again (after a state change elsewhere, F5), and the study browser's list with it.</summary>
    public Task Load()
    {
        var id = StudyId;
        return Loading.Run("the simulated study", () => Read(id), Apply);
    }

    private sealed record ReadResult(SimulatedStudy? Study, string? Folder, string ReconstructionName, IReadOnlyList<StudyRow> Browser);

    private static ReadResult Read(int id)
    {
        var browser = SimulationManager.All().Select(StudyRow.From).ToList();
        var study = SimulationManager.Get(id);
        if (study is not { State: SimulatedStudyState.Complete }) return new(study, null, string.Empty, browser);
        var reconstructions = SimulationManager.Reconstructions(id);
        var shown = reconstructions.FirstOrDefault(r => r.IsDefault) ?? reconstructions.FirstOrDefault();
        var folder = shown is null ? null : SimulationStore.Default.ReconstructionFolder(shown.Uid);
        return new(study, folder is not null && Directory.Exists(folder) ? folder : null, shown?.Name ?? string.Empty, browser);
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
        if (result.Folder is { } folder) ViewerTask = Viewer.OpenSimulatedAsync([folder]);
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(HasPrimary))]
    private void RunPrimary()
    {
        if (!HasPrimary) return;
        PrimaryRequested?.Invoke(this, Primary);
        // Export DICOM… is this screen's own action (step 6.10a); the job steps handle the others.
        if (Primary == StudyPrimary.ExportDicom && ExportDicomCommand.CanExecute(null)) ExportDicomCommand.Execute(null);
    }

    /// <summary>A recipe part was chosen: open Set-up at its section.</summary>
    [RelayCommand]
    private void OpenSetupSection(string? section) => RequestedSetupSection = section;

    protected override void NotifyUser(string title, string message, bool success = true)
    {
        if (_notify is not null) _notify(title, message, success);
        else base.NotifyUser(title, message, success);
    }

    public void Dispose()
    {
        if (_disposed) return;
        DisposeActions();
        _disposed = true;
        Viewer.Dispose();
    }
}
