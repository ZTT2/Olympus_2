using FellowOakDicom;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.JobFixtures;
using Olympus_2.Data;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Reconstruct… checks before it starts: the slice cap that acquisition has (M08-3), in the dialog and again in the request mapper, and the
/// physics version the study was acquired with against this copy of Olympus (M08-1), told in the dialog and written into the series.
/// </summary>
public class ReconstructChecksTests
{
    private static ReconstructionSettings Fbp(double incrementMm) => new()
    {
        Method = ReconstructionMethod.Fbp, Kernel = "Standard", Matrix = 512, FieldOfViewMm = 250, SliceThicknessMm = 5, SliceIncrementMm = incrementMm,
    };

    [Fact]
    public void The_request_mapper_refuses_a_reconstruction_with_more_slices_than_an_acquisition_may_have()
    {
        using var db = TestDatabase.Create();
        var study = NewStudy("Widest range");
        var settings = SimulationRequestMapper.Settings(study) with { SliceCount = 64, SliceSpacingMm = 40, SliceThicknessMm = 5 };
        var recipe = SimulationRequestMapper.Request(study, settings).Recipe;

        var tooMany = Assert.Throws<InvalidOperationException>(() =>
            SimulationRequestMapper.WithReconstruction(study, settings, ReconstructionSettings.From(settings, recipe) with { SliceIncrementMm = 0.5 }));
        Assert.Contains("At most 64 slices", tooMany.Message);
        Assert.Contains("5041", tooMany.Message);
        Assert.Equal(64, SimulationRequestMapper.WithReconstruction(study, settings, ReconstructionSettings.From(settings, recipe)).SliceZMm.Count);
    }

    [Fact]
    public void An_acquisition_request_over_the_slice_cap_is_refused_with_the_same_message()
    {
        using var db = TestDatabase.Create();
        var study = NewStudy("Too many");
        var settings = SimulationRequestMapper.Settings(study) with { SliceCount = 65, SliceSpacingMm = 1 };

        var e = Assert.Throws<InvalidOperationException>(() => SimulationRequestMapper.Request(study, settings));
        Assert.Equal(StudySettings.SliceCountProblem(65), e.Message);
        Assert.Equal(StudySettings.MaxSlices, StudySetupViewModel.MaxSlices);
    }

    [Fact]
    public void The_Reconstruct_dialog_refuses_more_slices_than_the_cap_and_says_how_many_it_makes()
    {
        var dialog = new ReconstructViewModel(Fbp(40), Fbp(40), sliceRangeMm: 63 * 40);
        Assert.True(dialog.ReconstructCommand.CanExecute(null));
        Assert.Contains("64 slices", dialog.SliceCountText);

        dialog.SliceIncrement = "0.5";
        Assert.Equal(StudySettings.SliceCountProblem(5041), dialog.ValidationMessage);
        Assert.False(dialog.ReconstructCommand.CanExecute(null));

        dialog.SliceIncrement = "40";
        Assert.Null(dialog.ValidationMessage);
        Assert.True(dialog.ReconstructCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("current", null)]
    [InlineData("p0-old", SimulationPhysicsVersion.EarlierMessage)]
    [InlineData("unrecorded", SimulationPhysicsVersion.UnrecordedMessage)]
    public void The_study_s_physics_version_is_compared_with_this_copy_of_Olympus(string? recorded, string? expected)
    {
        var fingerprint = Result(Request()).Fingerprint;
        string? json = recorded switch
        {
            null => null,
            "current" => fingerprint.ToJson(),
            "unrecorded" => fingerprint.ToJson().Replace($"\"physicsVersion\": \"{PhysicsDataVersion.PhysicsVersion}\"", "\"other\": 1", StringComparison.Ordinal),
            _ => (fingerprint with { PhysicsVersion = recorded }).ToJson(),
        };
        Assert.Equal(expected, SimulationPhysicsVersion.Notice(json));
    }

    [Fact]
    public void A_new_fingerprint_records_the_physics_version()
    {
        var json = Result(Request()).Fingerprint.ToJson();
        Assert.Equal(PhysicsDataVersion.PhysicsVersion, SimulationPhysicsVersion.Recorded(json));
    }

    [Fact]
    public void The_Reconstruct_dialog_tells_before_it_starts_when_the_physics_version_changed()
    {
        var plain = new ReconstructViewModel(Fbp(5), Fbp(5));
        Assert.False(plain.HasPhysicsNotice);

        var dialog = new ReconstructViewModel(Fbp(5), Fbp(5), physicsNotice: SimulationPhysicsVersion.EarlierMessage);
        Assert.True(dialog.HasPhysicsNotice);
        Assert.Equal(SimulationPhysicsVersion.EarlierMessage, dialog.PhysicsNotice);
        Assert.True(dialog.ReconstructCommand.CanExecute(null));   // a notice, not a refusal
    }

    [Fact]
    public async Task A_reconstruction_of_a_study_acquired_with_an_earlier_physics_version_says_so_in_its_series_comment()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = NewStudy("Older physics");
        var old = (Result(Request()).Fingerprint with { PhysicsVersion = "p0-old" }).ToJson();
        SimulationManager.Acquire(study.Id, by: GlobalConfig.currentUser);
        SimulationManager.Complete(study.Id, 10, old, 1, by: GlobalConfig.currentUser);
        var raw = SimulationStore.Default.RawDataFolder(study.Uid);
        Directory.CreateDirectory(raw);
        await File.WriteAllTextAsync(Path.Combine(raw, SimulationJobs.RawDataFileName), "raw", TestContext.Current.CancellationToken);
        var stored = SimulationManager.Get(study.Id)!;

        SimulationJobs.EnqueueReconstruction(stored, Request(), new ReconstructionJobSpec("Again, newer physics", Fbp(5)));
        runner.Release.Release();
        Assert.True(SimulationJobs.WaitForIdle(Patience), "the reconstruction did not finish");

        var row = Assert.Single(SimulationManager.Reconstructions(study.Id));
        var file = Directory.GetFiles(SimulationStore.Default.ReconstructionFolder(row.Uid), "*.dcm").Order().First();
        Assert.Equal(SimulationPhysicsVersion.EarlierMessage, DicomFile.Open(file).Dataset.GetSingleValueOrDefault(DicomTag.ImageComments, string.Empty));
    }
}
