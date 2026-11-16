using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Phase 6A review findings 2 and 8: while a reconstruction of a Complete study is queued or running, Delete and Delete Raw Data are
/// refused everywhere (the manager, the study screen's ⋯, the Studies tab) with "Cancel the simulation first."; Reconstruct… turns
/// unavailable at once with its reason, and a second reconstruction of the same settings gets its own name.
/// </summary>
public class StudyJobRefusalTests
{
    [AvaloniaFact]
    public async Task A_study_with_a_reconstruction_job_can_not_be_deleted_and_Reconstruct_waits_with_its_reason()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var id = ReconstructionsTests.CompleteStudy(ReconstructionsTests.FilesHere);
        var toasts = new List<string>();
        using var study = new StudyScreenViewModel(id, (_, message, _) => toasts.Add(message)) { OpenInViewer = _ => Task.CompletedTask };
        await PumpUntil(() => study.ReconstructCommand.CanExecute(null), "the study did not load");
        var raised = 0;
        study.ReconstructCommand.CanExecuteChanged += (_, _) => raised++;
        study.AnswerReconstructDialog = d =>
        {
            d.Kernel = "Bone";
            return d.Current;
        };
        // Nobody signed in may write and delete (the manager's rule), so the refusals below are the jobs', not the account's.
        GlobalConfig.currentUser = null;
        try
        {
            study.ReconstructCommand.Execute(null);
            Assert.True(await runner.StartedWithin());
            await PumpUntil(() => study.HasReconstructionJob, "the job strip did not show the reconstruction");

            // Reconstruct… is unavailable at once, with its reason
            Assert.True(raised > 0);
            Assert.False(study.ReconstructCommand.CanExecute(null));
            Assert.Equal("A reconstruction of this study is waiting or running.", study.ReconstructUnavailableReason);

            // a second one of the same settings gets its own name (queued while the first runs)
            Assert.True(study.QueueReconstruction(study.Reconstructions[0].Settings! with { Kernel = "Bone" }));
            await PumpUntil(() => SimulationJobs.Jobs.Count(j => j.Kind == SimulationJobKind.Reconstruction) == 2, "the second job did not queue");
            var names = SimulationJobs.Jobs.Where(j => j.Kind == SimulationJobKind.Reconstruction).Select(j => j.ReconstructionName).ToList();
            Assert.Equal(2, names.Distinct().Count());
            Assert.Contains(names, n => n!.EndsWith(" (2)", StringComparison.Ordinal));

            // Delete and Delete Raw Data are refused everywhere while the reconstruction is queued or running
            Assert.Equal(SimulationManager.DeleteRunningMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.Delete(id)).Message);
            Assert.Equal(SimulationManager.RawDataRunningMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.DeleteRawData(id)).Message);
            study.DeleteCommand.Execute(null);
            Assert.Contains(SimulationManager.DeleteRunningMessage, toasts);
            using var tab = new StudiesTabViewModel(_ => { }, () => { }, (_, message, _) => toasts.Add(message));
            await PumpUntil(() => tab.Studies.Any(r => r.Id == id), "the Studies tab did not list the study");
            tab.Select(id);
            tab.DeleteCommand.Execute(null);
            tab.DeleteRawDataCommand.Execute(null);
            Assert.NotNull(SimulationManager.Get(id));
            Assert.False(SimulationStore.Default.RawDataNotOnThisComputer(SimulationManager.Get(id)!.Uid));

            // Cancelled: the study can be deleted again
            foreach (var job in SimulationJobs.Jobs) SimulationJobs.Cancel(job.Id);
            runner.Release.Release(2);
            Assert.True(SimulationJobs.WaitForIdle(TimeSpan.FromSeconds(20)));
            SimulationManager.Delete(id);
            Assert.Null(SimulationManager.Get(id));
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
