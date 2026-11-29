using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Steps 6.9b and 6.10a: the study actions (Duplicate, notes, Rename, Delete) and Export DICOM… / Open in DICOM Viewer.</summary>
public class StudyActionsTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static void As(Action action) => As(() => { action(); return 0; });

    /// <summary>A Complete study with a reconstruction whose folder holds <paramref name="files"/> small files; returns the ids and folder.</summary>
    internal static (int StudyId, string Folder) CompleteWithFiles(int files = 3, string name = "ACR CT 120 kV")
    {
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete, name);
        var reconstruction = new SimulationReconstruction { StudyId = id, Name = "Standard" };
        As(() => SimulationManager.AddReconstruction(reconstruction, by: GlobalConfig.currentUser));
        var folder = Directory.CreateDirectory(SimulationStore.Default.ReconstructionFolder(reconstruction.Uid)).FullName;
        for (var i = 1; i <= files; i++) File.WriteAllBytes(Path.Combine(folder, $"{i:0000}.dcm"), [(byte)i, 1, 2, 3]);
        return (id, folder);
    }

    [AvaloniaFact]
    public void Duplicate_makes_a_new_Draft_with_the_same_set_up_and_a_new_seed_and_opens_it()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Failed, "Scatter on");
        As(() => SimulationManager.SaveNotes(id, "Look at the cupping."));
        using var study = new StudyScreenViewModel(id);
        int? opened = null;
        study.OpenStudyRequested += (_, other) => opened = other;

        As(() => study.DuplicateCommand.Execute(null));

        var copy = SimulationManager.Get(opened!.Value)!;
        var original = SimulationManager.Get(id)!;
        Assert.Equal("Scatter on (copy)", copy.Name);
        Assert.Equal(SimulatedStudyState.Draft, copy.State);
        Assert.NotEqual(original.Seed, copy.Seed);
        Assert.Equal(original.PhantomSnapshotJson, copy.PhantomSnapshotJson);
        Assert.Equal(original.UnitSnapshotJson, copy.UnitSnapshotJson);
        Assert.Equal(original.Quality, copy.Quality);
        Assert.Equal("Look at the cupping.", copy.Notes);
    }

    [AvaloniaFact]
    public void Notes_are_saved_in_any_state_and_show_again_when_the_study_opens()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
        using (var study = new StudyScreenViewModel(id))
        {
            Assert.False(study.IsNotesExpanded);
            study.Notes = "The centre reads lower than the edge: cupping.";
            As(study.FlushNotes);
        }
        Assert.Equal("The centre reads lower than the edge: cupping.", SimulationManager.Get(id)!.Notes);
        using var again = new StudyScreenViewModel(id);
        Assert.Equal("The centre reads lower than the edge: cupping.", again.Notes);
        Assert.True(again.IsNotesExpanded);
    }

    [AvaloniaFact]
    public void Rename_keeps_the_new_name_and_Esc_keeps_the_old_one()
    {
        using var db = TestDatabase.Create();
        var id = SimulationPageTests.StudyIn(SimulatedStudyState.Draft, "Before");
        using var study = new StudyScreenViewModel(id);

        study.StartRenameCommand.Execute(null);
        Assert.True(study.IsRenaming);
        Assert.Equal("Before", study.RenameText);
        study.RenameText = "Ignored";
        study.CancelRenameCommand.Execute(null);
        Assert.Equal("Before", study.Name);

        study.StartRenameCommand.Execute(null);
        study.RenameText = "  After  ";
        As(() => study.CommitRenameCommand.Execute(null));
        Assert.False(study.IsRenaming);
        Assert.Equal("After", study.Name);
        Assert.Equal("After", SimulationManager.Get(id)!.Name);
    }

    [AvaloniaFact]
    public void Delete_is_refused_while_Running_and_otherwise_deletes_and_goes_back()
    {
        using var db = TestDatabase.Create();
        var running = SimulationPageTests.StudyIn(SimulatedStudyState.Running);
        var toasts = new List<string>();
        using (var study = new StudyScreenViewModel(running, (_, message, _) => toasts.Add(message)))
        {
            As(() => study.DeleteCommand.Execute(null));
            Assert.Equal(["Cancel the simulation first."], toasts);
            Assert.NotNull(SimulationManager.Get(running));
        }

        var draft = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        using var other = new StudyScreenViewModel(draft);
        var back = false;
        other.BackRequested += (_, _) => back = true;
        As(() => other.DeleteCommand.Execute(null));
        Assert.Null(SimulationManager.Get(draft));
        Assert.True(back);
    }

    [AvaloniaFact]
    public async Task Export_DICOM_copies_the_reconstruction_to_a_new_folder_and_leaves_the_originals()
    {
        using var db = TestDatabase.Create();
        var (id, source) = CompleteWithFiles(files: 3);
        var destination = Directory.CreateDirectory(Path.Combine(TestEnvironment.Root, "export-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using var study = new StudyScreenViewModel(id) { ChooseExportFolder = () => Task.FromResult<string?>(destination) };
            Assert.True(study.HasReconstructionFiles);
            Assert.Equal(StudyPrimary.ExportDicom, study.Primary);

            study.RunPrimaryCommand.Execute(null);
            await study.ExportTask;

            var made = Path.Combine(destination, "ACR CT 120 kV – Standard");
            Assert.Equal(["0001.dcm", "0002.dcm", "0003.dcm"], Directory.GetFiles(made).Select(Path.GetFileName).Order());
            Assert.Equal(File.ReadAllBytes(Path.Combine(source, "0002.dcm")), File.ReadAllBytes(Path.Combine(made, "0002.dcm")));
            Assert.Equal(3, Directory.GetFiles(source).Length);
            Assert.Single(Directory.GetDirectories(destination));   // no ".partial" left
            Assert.False(study.IsExporting);

            // A second export does not overwrite the first.
            await study.ExportDicomCommand.ExecuteAsync(null);
            Assert.True(Directory.Exists(made + " (2)"));
        }
        finally
        {
            TryDelete(destination);
            TryDelete(source);
        }
    }

    /// <summary>Best-effort clean-up (the hosted viewer may still be scanning the folder).</summary>
    internal static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [AvaloniaFact]
    public async Task Exporting_a_reconstruction_without_files_is_refused_and_leaves_nothing()
    {
        var empty = Directory.CreateDirectory(Path.Combine(TestEnvironment.Root, "empty-" + Guid.NewGuid().ToString("N"))).FullName;
        var destination = Directory.CreateDirectory(Path.Combine(TestEnvironment.Root, "to-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                ExportSimulationStudy.ExportAsync(empty, destination, "x", null, CancellationToken.None));
            Assert.Equal(ExportSimulationStudy.NoFilesMessage, e.Message);
            Assert.Empty(Directory.GetFileSystemEntries(destination));
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
            Directory.Delete(destination, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Open_in_DICOM_Viewer_opens_the_reconstruction_folder_read_only_and_needs_files()
    {
        using var db = TestDatabase.Create();
        var (id, source) = CompleteWithFiles(files: 1);
        try
        {
            IReadOnlyList<string>? opened = null;
            using var study = new StudyScreenViewModel(id) { OpenInViewer = paths => { opened = paths; return Task.CompletedTask; } };
            await study.OpenInDicomViewerCommand.ExecuteAsync(null);
            Assert.Equal([source], opened);

            using var draft = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft));
            Assert.False(draft.OpenInDicomViewerCommand.CanExecute(null));
            Assert.False(draft.ExportDicomCommand.CanExecute(null));
        }
        finally
        {
            TryDelete(source);
        }
    }
}
