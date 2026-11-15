using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>An entry of the study header's ⋯ menu (later steps add Reconstruct…, Compare Physics… and the others).</summary>
public sealed record StudyMenuEntry(string Header, IRelayCommand Command, bool IsDestructive = false);

/// <summary>
/// The study screen of the Simulation page: one simulated study, full width, opened from the Studies tab. It owns every
/// state and command of the screen; a workspace (step 6.12a) is a thin wrapper placed in <see cref="Workspace"/>. A child
/// view model (D52): no reference to the page; Back and the Primary leave through events, toasts through a delegate.
/// It owns and disposes the hosted viewer.
/// </summary>
public sealed partial class StudyScreenViewModel : ViewModelBase, IDisposable
{
    private readonly Action<string, string, bool>? _notify;
    private bool _disposed;

    public StudyScreenViewModel(int studyId, Action<string, string, bool>? notify = null)
    {
        StudyId = studyId;
        _notify = notify;
        Viewer = new DicomViewerViewModel(HostedViewerOptions);
        _workspace = Viewer;
        MoreEntries.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMoreEntries));
        _ = Load();
    }

    /// <summary>The hosted viewer's options: read-only, nothing saved, inside the page (no Pop out), its full chrome.</summary>
    public static ViewerHostOptions HostedViewerOptions =>
        new(ReadOnly: true, SaveAnnotations: false) { InPage = true, Chrome = ViewerChrome.Full };

    public int StudyId { get; }

    /// <summary>The study's reconstructions are shown here: the one viewer of the screen, owned and disposed by it.</summary>
    public DicomViewerViewModel Viewer { get; }

    /// <summary>
    /// What the WorkspaceSlot shows: the hosted viewer until the workspace plumbing (step 6.12a) puts a workspace wrapper
    /// view model here.
    /// </summary>
    [ObservableProperty] private object? _workspace;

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
    private bool _isMissing;

    /// <summary>Focus Image (Ctrl+Shift+F): the workspace gives the image most of the space.</summary>
    [ObservableProperty] private bool _isFocusImage;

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

    /// <summary>Reads the study again (after a state change elsewhere, F5).</summary>
    public Task Load()
    {
        var id = StudyId;
        return Loading.Run("the simulated study", () => Read(id), Apply);
    }

    private static (SimulatedStudy? Study, string? Folder) Read(int id)
    {
        var study = SimulationManager.Get(id);
        if (study is not { State: SimulatedStudyState.Complete }) return (study, null);
        var reconstructions = SimulationManager.Reconstructions(id);
        var shown = reconstructions.FirstOrDefault(r => r.IsDefault) ?? reconstructions.FirstOrDefault();
        var folder = shown is null ? null : SimulationStore.Default.ReconstructionFolder(shown.Uid);
        return (study, folder is not null && Directory.Exists(folder) ? folder : null);
    }

    private void Apply((SimulatedStudy? Study, string? Folder) result)
    {
        if (_disposed) return;
        var (study, folder) = result;
        IsMissing = study is null;
        if (study is null)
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
        if (folder is not null) ViewerTask = Viewer.OpenSimulatedAsync([folder]);
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(HasPrimary))]
    private void RunPrimary()
    {
        if (!HasPrimary) return;
        PrimaryRequested?.Invoke(this, Primary);
    }

    [RelayCommand]
    private void ToggleFocusImage() => IsFocusImage = !IsFocusImage;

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
        _disposed = true;
        Viewer.Dispose();
    }
}
