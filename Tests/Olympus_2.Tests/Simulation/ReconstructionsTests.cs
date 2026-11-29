using Avalonia.Headless.XUnit;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.7 and the two missing-files states: Reconstruct… queues a new, immutable reconstruction as a job; the default star, Open in
/// Viewer and Delete (never the last one); Details' readable fingerprint with Copy; "Raw data not on this computer" (Reconstruct…
/// disabled with the reason, Acquire Again in ⋯) and "Reconstruction files missing" (the chip, and the Primary Reconstruct… or Acquire Again).
/// </summary>
public class ReconstructionsTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    /// <summary>Conditions of a Complete study (the parity tests use them too).</summary>
    public const string FilesHere = "with its files", NoRawData = "raw data not on this computer", FilesMissing = "reconstruction files missing";

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    /// <summary>A Complete study in <paramref name="condition"/>: its default reconstruction's folder and raw data here or not.</summary>
    internal static int CompleteStudy(string condition, bool rawData = false)
    {
        int id;
        if (condition == FilesMissing)
        {
            id = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
            As(() => SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = id, Name = "FBP Standard" }, by: GlobalConfig.currentUser));
        }
        else id = StudyActionsTests.CompleteWithFiles().StudyId;
        if (condition == FilesHere || rawData) WriteRawData(id);
        return id;
    }

    private static void WriteRawData(int id)
    {
        var folder = Directory.CreateDirectory(SimulationStore.Default.RawDataFolder(SimulationManager.Get(id)!.Uid)).FullName;
        File.WriteAllBytes(Path.Combine(folder, SimulationJobs.RawDataFileName), [1, 2, 3]);
    }

    private static StudyScreenViewModel Open(int id) => new(id) { OpenInViewer = _ => Task.CompletedTask };

    [AvaloniaFact]
    public async Task Reconstruct_queues_a_new_reconstruction_and_the_job_adds_it_beside_the_default()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var id = CompleteStudy(FilesHere);
        using var study = Open(id);
        Assert.True(study.ReconstructCommand.CanExecute(null));
        Assert.Null(study.ReconstructUnavailableReason);
        ReconstructViewModel? dialog = null;
        study.AnswerReconstructDialog = d =>
        {
            dialog = d;
            d.Kernel = "Bone";
            d.SliceThickness = "1";
            return d.Current;
        };

        As(() => { study.ReconstructCommand.Execute(null); return 0; });
        Assert.NotNull(dialog);
        Assert.True(dialog!.ChangesSlices);
        Assert.Equal("FBP Bone · 1 mm", dialog.NamePreview);
        Assert.True(await runner.StartedWithin());
        await PumpUntil(() => study.HasReconstructionJob, "the job strip did not show the reconstruction");
        Assert.True(study.ShowsJobStrip);
        Assert.False(study.ReconstructCommand.CanExecute(null));   // one reconstruction at a time
        Assert.Equal(SimulatedStudyState.Complete, study.State);

        runner.Release.Release();
        await PumpUntil(() => study.Reconstructions.Count == 2, "the new reconstruction did not appear");
        var rows = SimulationManager.Reconstructions(id);
        Assert.Equal(["Standard", "FBP Bone · 1 mm"], rows.Select(r => r.Name));
        Assert.True(rows[0].IsDefault);   // never the default by itself
        Assert.False(rows[1].IsDefault);
        Assert.True(Directory.Exists(SimulationStore.Default.ReconstructionFolder(rows[1].Uid)));
        var stored = ReconstructionSettings.Read(rows[1].ParametersJson, ReconstructionSettings.From(SimulationRequestMapper.Settings(SimulationManager.Get(id)!),
            SimulationRecipe.Realistic));
        Assert.Equal("Bone", stored.Kernel);
        Assert.Equal(1.0, stored.SliceThicknessMm);
        Assert.NotNull(ReconstructionSettings.FingerprintIn(rows[1].ParametersJson));
        Assert.False(study.ShowsJobStrip);
    }

    [AvaloniaFact]
    public void The_request_of_a_reconstruction_keeps_the_acquisition_and_changes_only_the_reconstruction()
    {
        using var db = TestDatabase.Create();
        var study = SimulationManager.Get(CompleteStudy(FilesHere))!;
        var settings = SimulationRequestMapper.Settings(study) with { SliceCount = 3, SliceSpacingMm = 5 };
        var original = SimulationRequestMapper.Request(study, settings);
        var recon = ReconstructionSettings.From(settings, original.Recipe) with
        {
            Method = Olympus.Simulation.Physics.Ct.ReconstructionMethod.OsSart, Iterations = 4, Subsets = 10, TotalVariation = true, TvWeight = 0.2,
            Matrix = 256, SliceIncrementMm = 2.5,
        };
        var request = SimulationRequestMapper.WithReconstruction(study, settings, recon);

        Assert.Equal(original.Kv, request.Kv);
        Assert.Equal(original.MAs, request.MAs);
        Assert.Equal(original.Seed, request.Seed);
        Assert.Equal(original.Recipe.Views, request.Recipe.Views);
        Assert.Equal(256, request.Recipe.Matrix);
        Assert.Equal(Olympus.Simulation.Physics.Ct.ReconstructionMethod.OsSart, request.Recipe.Method);
        Assert.Equal(0.2, request.Recipe.OsSart.TvWeight);
        Assert.Equal(5, request.SliceZMm.Count);   // the same 10 mm range at 2.5 mm
        Assert.Equal(original.SliceZMm[0], request.SliceZMm[0], 6);
        Assert.Equal(original.SliceZMm[^1], request.SliceZMm[^1], 6);
    }

    [AvaloniaFact]
    public void Without_the_raw_data_Reconstruct_is_disabled_with_the_reason_and_Acquire_Again_is_in_the_menu()
    {
        using var db = TestDatabase.Create();
        using var study = Open(CompleteStudy(NoRawData));

        Assert.False(study.HasRawData);
        Assert.True(study.ShowsRawDataChip);
        Assert.False(study.ReconstructCommand.CanExecute(null));
        Assert.Equal(SimulationJobs.NoRawDataMessage, study.ReconstructUnavailableReason);
        Assert.Equal("Complete", study.Chip.Label);
        Assert.Equal("Export DICOM…", study.PrimaryLabel);   // the reconstructions still open
        Assert.Contains(study.MoreEntries, e => e.Header == "Acquire Again");
        Assert.True(study.HasMissingFilesText);

        var queued = 0;
        study.EnqueueAcquireAgain = (_, _, _) => ++queued;
        As(() => { study.AcquireAgainCommand.Execute(null); return 0; });
        Assert.Equal(1, queued);
    }

    [AvaloniaTheory]
    [InlineData(false, "Acquire Again")]
    [InlineData(true, "Reconstruct…")]
    public void Missing_reconstruction_files_change_the_chip_and_the_Primary(bool rawData, string primary)
    {
        using var db = TestDatabase.Create();
        using var study = Open(CompleteStudy(FilesMissing, rawData));

        Assert.True(study.ShowsFilesMissing);
        Assert.Equal("Reconstruction files missing", study.Chip.Label);
        Assert.True(study.Chip.IsWarning);
        Assert.Equal(primary, study.PrimaryLabel);
        Assert.True(study.RunPrimaryCommand.CanExecute(null));
        Assert.False(study.HasReconstructionFiles);
        Assert.False(study.ExportDicomCommand.CanExecute(null));
        Assert.Equal(GroundTruthTabViewModel.NoFilesText, study.GroundTruth.EmptyText);

        var again = 0;
        study.EnqueueAcquireAgain = (_, _, _) => ++again;
        var reconstructions = 0;
        study.AnswerReconstructDialog = d => { reconstructions++; return null; };
        As(() => { study.RunPrimaryCommand.Execute(null); return 0; });
        Assert.Equal(rawData ? 0 : 1, again);
        Assert.Equal(rawData ? 1 : 0, reconstructions);
    }

    [AvaloniaFact]
    public void Acquire_again_runs_a_Complete_study_again_and_nothing_else()
    {
        using var db = TestDatabase.Create();
        var complete = SimulationPageTests.StudyIn(SimulatedStudyState.Complete);
        var draft = SimulationPageTests.StudyIn(SimulatedStudyState.Draft);
        As(() => { SimulationManager.AcquireAgain(complete, Pat); return 0; });
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(complete)!.State);
        Assert.Equal(SimulationManager.CannotAcquireAgainMessage,
            Assert.Throws<InvalidOperationException>(() => As(() => { SimulationManager.AcquireAgain(draft, Pat); return 0; })).Message);
    }

    [AvaloniaFact]
    public async Task The_default_star_moves_and_the_last_reconstruction_can_not_be_deleted()
    {
        using var db = TestDatabase.Create();
        var id = CompleteStudy(FilesHere);
        var second = new SimulationReconstruction { StudyId = id, Name = "FBP Bone" };
        As(() => SimulationManager.AddReconstruction(second, by: GlobalConfig.currentUser));
        Directory.CreateDirectory(SimulationStore.Default.ReconstructionFolder(second.Uid));
        using var study = Open(id);
        Assert.Equal(2, study.Reconstructions.Count);
        Assert.Equal("Standard", study.ShownReconstruction!.Name);

        study.SelectedReconstruction = study.Reconstructions.Single(r => r.Name == "FBP Bone");
        Assert.True(study.SetDefaultReconstructionCommand.CanExecute(null));
        As(() => { study.SetDefaultReconstructionCommand.Execute(null); return 0; });
        await study.AcquireTask;
        Assert.True(SimulationManager.Reconstructions(id).Single(r => r.Name == "FBP Bone").IsDefault);

        study.SelectedReconstruction = study.Reconstructions.Single(r => r.Name == "Standard");
        await study.OpenReconstructionCommand.ExecuteAsync(null);
        Assert.Equal("Standard", study.ShownReconstruction!.Name);
        As(() => { study.DeleteReconstructionCommand.Execute(null); return 0; });
        await study.AcquireTask;
        Assert.Single(study.Reconstructions);
        study.SelectedReconstruction = study.Reconstructions.Single();
        Assert.False(study.DeleteReconstructionCommand.CanExecute(null));   // never the last one
    }

    [AvaloniaFact]
    public async Task Details_show_the_fingerprint_readably_and_Copy_puts_it_on_the_clipboard()
    {
        using var db = TestDatabase.Create();
        var result = JobFixtures.Result(JobFixtures.Request());
        var fingerprint = result.Fingerprint with
        {
            Seed = 4242,
            Stages = [new StageFingerprint("primary", "Cpu", "managed", "analytic-projector", "3", false, "k", true, false),
                new StageFingerprint("rasterise", "none", "none", "none", "none", false, "k", false, true)],
            Scatter = new ScatterFingerprint
            {
                Model = Olympus.Simulation.Compute.ScatterModel.MonteCarlo, Correction = true, Grid = "generic", Rotations =
                    [new RotationScatterFingerprint(0, [0.0], 24, [1.5, 1.4], [1_000_000, 1_200_000], [0.2, 0.3])],
            },
        };
        var id = As(() =>
        {
            var created = SimulationManager.CreateStudy(SimulationDefinitionManagerTests.Study("Fingerprinted"));
            SimulationManager.Acquire(created, by: GlobalConfig.currentUser);
            SimulationManager.Complete(created, 10, fingerprint.ToJson(), 232, by: GlobalConfig.currentUser);
            return created;
        });
        using var study = Open(id);
        string? copied = null;
        study.CopyToClipboard = t => { copied = t; return Task.CompletedTask; };

        var rows = study.FingerprintRows.ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal("4242", rows["Seed"]);
        Assert.Equal("CPU · analytic-projector 3 · from the stage cache", rows["Stage: Primary"]);
        Assert.Equal("Skipped", rows["Stage: Rasterise"]);
        Assert.Contains("1,000,000", rows["Histories per view"]);
        Assert.Equal("1.4 to 1.5 coarse bins", rows["Smoothing σ used"]);
        Assert.Contains(PhysicsDataVersion.PhysicsVersion, rows["Physics data version"]);
        Assert.Contains(study.DetailRows, r => r.Label == "Acquired in");
        Assert.True(study.CopyFingerprintCommand.CanExecute(null));
        await study.CopyFingerprintCommand.ExecuteAsync(null);
        Assert.Contains("Seed: 4242", copied);
        Assert.Contains("\"seed\": 4242", copied);
    }

    [AvaloniaFact]
    public void The_Reconstruct_dialog_checks_its_values()
    {
        var start = new ReconstructionSettings
        {
            Method = Olympus.Simulation.Physics.Ct.ReconstructionMethod.Fbp, Kernel = "Standard", Matrix = 512, FieldOfViewMm = 250, SliceThicknessMm = 5,
            SliceIncrementMm = 5,
        };
        var dialog = new ReconstructViewModel(start, start);
        Assert.True(dialog.ReconstructCommand.CanExecute(null));
        Assert.Equal("FBP Standard", dialog.NamePreview);
        dialog.MethodPicker.SelectedMethod = dialog.MethodPicker.Methods.Single(m => m.Method == Olympus.Simulation.Physics.Ct.ReconstructionMethod.OsSart);
        dialog.Iterations = "0";
        Assert.False(dialog.ReconstructCommand.CanExecute(null));
        Assert.Contains("Iterations", dialog.ValidationMessage);
        dialog.Iterations = "8";
        dialog.IsTotalVariation = true;
        dialog.TvWeight = "2";
        Assert.Contains("TV weight", dialog.ValidationMessage);
        dialog.TvWeight = "0.4";
        Assert.Null(dialog.ValidationMessage);
        Assert.Equal("OS-SART 8 × 20 TV", dialog.NamePreview);
        Assert.False(dialog.ChangesSlices);
        dialog.ReconstructCommand.Execute(null);
        Assert.Equal(0.4, dialog.Result!.OsSart.TvWeight);
    }
}
