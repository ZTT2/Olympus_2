using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The study actions (step 6.9b) and Export and open (step 6.10a): the ⋯ menu's Open in DICOM Viewer, Rename, Duplicate and Delete,
/// the editable notes (autosaved), and Export DICOM… (the Primary of a Complete study). Every write goes through
/// <see cref="SimulationManager"/>.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>How often the notes' autosave looks whether its wait has passed.</summary>
    private static readonly TimeSpan NotesTick = TimeSpan.FromMilliseconds(250);

    private DraftAutosave<string>? _notesAutosave;
    private DispatcherTimer? _notesTimer;
    private bool _loadingNotes;
    private string? _reconstructionFolder;
    private string _reconstructionName = string.Empty;

    /// <summary>The page's dialogs (Delete asks first); without one, Delete deletes at once (tests).</summary>
    private readonly DialogManager? _dialog;

    /// <summary>Picks the folder Export DICOM… writes into; the main window's folder picker by default (tests set their own).</summary>
    public Func<Task<string?>> ChooseExportFolder { get; set; } = PickExportFolderAsync;

    /// <summary>Opens simulated images read-only; a <see cref="DicomViewerWindow"/> by default (tests set their own).</summary>
    public Func<IReadOnlyList<string>, Task> OpenInViewer { get; set; } = DicomViewerWindow.OpenSimulatedAsync;

    /// <summary>The default reconstruction's folder is on this computer (Export DICOM… and Open in DICOM Viewer need it).</summary>
    public bool HasReconstructionFiles => _reconstructionFolder is not null;

    /// <summary>The study's notes (teaching text, plan §3.9), saved one second after the last change and when the screen is left.</summary>
    [ObservableProperty] private string? _notes;

    /// <summary>The notes box starts open when the study has notes.</summary>
    [ObservableProperty] private bool _isNotesExpanded;

    /// <summary>The header shows the name as a text box (Rename): Enter keeps it, Esc puts it back.</summary>
    [ObservableProperty] private bool _isRenaming;

    [ObservableProperty] private string _renameText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportDicomCommand))]
    private bool _isExporting;

    /// <summary>"12 of 40 files" while an export runs.</summary>
    [ObservableProperty] private string _exportProgressText = string.Empty;

    /// <summary>0–100 while an export runs.</summary>
    [ObservableProperty] private double _exportPercent;

    /// <summary>The export the Primary or the command started (tests await it).</summary>
    public Task ExportTask { get; private set; } = Task.CompletedTask;

    private void AddActionEntries()
    {
        // Reconstruct… is the plan's first ⋯ entry (step 6.7; Ctrl+R reaches it too); Acquire Again joins it when files are missing.
        MoreEntries.Add(new StudyMenuEntry("Reconstruct…", ReconstructCommand));
        MoreEntries.Add(new StudyMenuEntry("Open in DICOM Viewer", OpenInDicomViewerCommand));
        MoreEntries.Add(new StudyMenuEntry("Add to CBT…", AddToCbtCommand));
        MoreEntries.Add(new StudyMenuEntry("Rename", StartRenameCommand));
        MoreEntries.Add(new StudyMenuEntry("Duplicate", DuplicateCommand));
        MoreEntries.Add(new StudyMenuEntry("Acquire a Series…", AcquireSeriesCommand));
        MoreEntries.Add(new StudyMenuEntry("Delete", DeleteCommand, IsDestructive: true));
    }

    /// <summary>Called by <see cref="Apply"/>: the reconstruction on screen and the stored notes.</summary>
    private void ApplyActions(SimulatedStudy study, string? folder, string reconstructionName)
    {
        _reconstructionFolder = folder;
        _reconstructionName = reconstructionName;
        OnPropertyChanged(nameof(HasReconstructionFiles));
        ExportDicomCommand.NotifyCanExecuteChanged();
        OpenInDicomViewerCommand.NotifyCanExecuteChanged();
        if (_notesAutosave?.HasPending == true) return;
        _loadingNotes = true;
        Notes = study.Notes;
        _loadingNotes = false;
        IsNotesExpanded = !string.IsNullOrWhiteSpace(study.Notes);
    }

    partial void OnNotesChanged(string? value)
    {
        if (_loadingNotes || _disposed || IsMissing) return;
        _notesAutosave ??= new DraftAutosave<string>(SaveNotesNow);
        _notesAutosave.Changed(value ?? string.Empty);
        if (_notesTimer is null)
        {
            _notesTimer = new DispatcherTimer { Interval = NotesTick };
            _notesTimer.Tick += (_, _) => _notesAutosave?.Tick();
        }
        _notesTimer.Start();
    }

    /// <summary>Saves typed notes now (leaving the screen; tests).</summary>
    public void FlushNotes() => _notesAutosave?.Flush();

    private void SaveNotesNow(string notes)
    {
        _notesTimer?.Stop();
        var id = StudyId;
        Try("Notes", () => SimulationManager.SaveNotes(id, notes), failure: "The notes could not be saved.");
    }

    // ------------------------------------------------------------------ rename

    /// <summary>Rename (⋯): the header's name becomes a text box.</summary>
    [RelayCommand(CanExecute = nameof(IsPresent))]
    private void StartRename()
    {
        if (IsMissing) return;
        RenameText = Name;
        IsRenaming = true;
    }

    /// <summary>Enter (or leaving the box): keeps the new name (audited); a blank or unchanged name changes nothing.</summary>
    [RelayCommand]
    private void CommitRename()
    {
        if (!IsRenaming) return;
        IsRenaming = false;
        var name = RenameText.Trim();
        if (name.Length == 0 || name == Name) return;
        var id = StudyId;
        if (Try("Rename", () => SimulationManager.Rename(id, name), failure: "Could not rename the study.")) Name = name;
    }

    /// <summary>Esc: the name stays as it was.</summary>
    [RelayCommand]
    private void CancelRename() => IsRenaming = false;

    // ------------------------------------------------------------------ duplicate and delete

    private bool IsPresent() => !IsMissing;

    /// <summary>Duplicate: a new Draft with the same set-up and a new seed, opened in place of this one.</summary>
    [RelayCommand(CanExecute = nameof(IsPresent))]
    private void Duplicate()
    {
        // The copy is made from the stored study: what was just typed into Set-up and Notes is saved first.
        FlushNotes();
        if (!FlushSetup()) return;
        int copy = 0;
        var id = StudyId;
        if (Try("Duplicate", () => copy = SimulationManager.Duplicate(id), "A copy of the study was made as a Draft.", "Could not copy the study."))
            OpenStudyRequested?.Invoke(this, copy);
    }

    /// <summary>
    /// Delete (⋯): refused while Running ("Cancel the simulation first."), otherwise asks first and goes back to the Studies tab.
    /// The delete-while-shared refusal (Phase 13) comes from the manager's <c>DeleteRefusal</c> with the same toast.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsPresent))]
    private void Delete()
    {
        if (IsMissing) return;
        // Refused while any acquisition or reconstruction of the study is queued or running (a reconstruction leaves it Complete).
        if (State == SimulatedStudyState.Running || HasJob || SimulationJobs.HasAcquisitionOrReconstruction(_stored?.Uid))
        {
            NotifyUser("Delete", SimulationManager.DeleteRunningMessage, success: false);
            return;
        }
        if (_dialog is not { } dialog)
        {
            DeleteNow();
            return;
        }
        dialog.CreateDialog($"Delete the study \"{Name}\"?",
                "Its reconstructions, raw data and stage previews are deleted with it. This can't be undone.")
            .WithPrimaryButton("Delete", () =>
            {
                DeleteNow();
                dialog.Close(true);
            }, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void DeleteNow()
    {
        var id = StudyId;
        if (!Try("Delete", () => SimulationManager.Delete(id), "Study deleted", "Could not delete the study.")) return;   // refused: typed text stays waiting to be saved
        // The study is gone: nothing waiting to be saved may write to it.
        _notesAutosave?.Cancel();
        _setupAutosave?.Cancel();
        _setupTimer?.Stop();
        Back();
    }

    // ------------------------------------------------------------------ export and open (6.10a)

    private bool CanExport() => HasReconstructionFiles && !IsExporting;

    /// <summary>
    /// Export DICOM…: the default reconstruction's files to a folder the user chooses, copied off the UI thread with progress into
    /// a new "&lt;study&gt; – &lt;reconstruction&gt;" folder; the originals are only read.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportDicom() => ExportTask = ExportDicomAsync();

    private async Task ExportDicomAsync()
    {
        if (_reconstructionFolder is not { } source) return;
        if (await ChooseExportFolder() is not { } destination) return;
        IsExporting = true;
        ExportPercent = 0;
        ExportProgressText = "Starting the export…";
        var progress = new Progress<ExportProgress>(p =>
        {
            ExportPercent = p.Total == 0 ? 100 : 100.0 * p.Done / p.Total;
            ExportProgressText = string.Create(CultureInfo.CurrentCulture, $"{p.Done} of {p.Total} files");
        });
        string? made = null;
        try
        {
            await TryAsync("Export DICOM", async () =>
                    made = await ExportSimulationStudy.ExportAsync(source, destination, ExportSimulationStudy.FolderName(Name, _reconstructionName),
                        progress, CancellationToken.None),
                failure: "Could not export the images.");
            if (made is not null) NotifyUser("Export DICOM", $"Exported to {made}");
        }
        finally
        {
            IsExporting = false;
            ExportProgressText = string.Empty;
        }
    }

    private bool CanOpenInViewer() => HasReconstructionFiles;

    /// <summary>Open in DICOM Viewer: the default reconstruction in a read-only viewer window (the DICOM Viewer page refuses simulated imports).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenInViewer))]
    private Task OpenInDicomViewer()
    {
        if (_reconstructionFolder is not { } folder) return Task.CompletedTask;
        return TryAsync("Open in DICOM Viewer", () => OpenInViewer([folder]), failure: "Could not open the images.");
    }

    private static async Task<string?> PickExportFolderAsync()
    {
        if (ImageSeriesPicker.MainTopLevel() is not { } top) return null;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Export DICOM to a folder" });
        return folders.Select(f => f.TryGetLocalPath()).OfType<string>().FirstOrDefault();
    }

    private void DisposeActions()
    {
        FlushNotes();
        _notesTimer?.Stop();
        _notesTimer = null;
    }
}
