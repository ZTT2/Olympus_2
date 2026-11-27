using System.Globalization;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Simulation;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Acquire Again that does not finish (M08-2): a cancel while it waits in the queue, a cancel while a stage runs, a failure and files that
/// can't be moved into place each leave the Complete study exactly as it was: state, error, raw data size, fingerprint, timestamps, notes,
/// reconstructions (rows and default) and the published files.
/// </summary>
public class SimulationJobsAcquireAgainTests
{
    private static void Idle() => Assert.True(SimulationJobs.WaitForIdle(Patience), "the jobs did not finish");

    /// <summary>Everything a study shows and stores, for a before-and-after comparison.</summary>
    private sealed record StudyPicture(string Row, string Reconstructions, string Files);

    private static StudyPicture Picture(SimulatedStudy study)
    {
        var s = SimulationManager.Get(study.Id)!;
        var c = CultureInfo.InvariantCulture;
        var row = string.Join("|", s.State, s.Error ?? "-", s.RawBytes.ToString(c), s.FingerprintJson ?? "-", s.CompletedAt?.ToString("O", c) ?? "-",
            s.DurationSeconds?.ToString("R", c) ?? "-", s.Notes ?? "-", s.Name, s.CreatedAt.ToString("O", c), s.ParametersJson);
        var rows = SimulationManager.Reconstructions(study.Id);
        var reconstructions = string.Join(Environment.NewLine, rows.Select(r =>
            string.Join("|", r.Id.ToString(c), r.Uid, r.Name, r.IsDefault, r.ParametersJson, r.Path, r.SizeBytes.ToString(c), r.FileCount.ToString(c),
                r.CreatedAt.ToString("O", c))));
        var store = SimulationStore.Default;
        var files = rows.Select(r => store.ReconstructionFolder(r.Uid)).Append(store.RawDataFolder(study.Uid)).Append(store.PreviewsFolder(study.Uid)).Where(Directory.Exists)
            .SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories))
            .Order(StringComparer.Ordinal)
            .Select(f => $"{f}|{new FileInfo(f).Length.ToString(c)}|{File.GetLastWriteTimeUtc(f).Ticks.ToString(c)}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))}");
        return new StudyPicture(row, reconstructions, string.Join(Environment.NewLine, files));
    }

    /// <summary>A Complete study with one reconstruction, its raw data and its DICOM files, and notes.</summary>
    private static SimulatedStudy CompleteStudy(GatedRunner runner, string name)
    {
        var study = NewStudy(name);
        SimulationManager.SaveNotes(study.Id, "Kept as it was");
        SimulationJobs.EnqueueAcquisition(study, Request());
        runner.Release.Release();
        Idle();
        Assert.Equal(SimulatedStudyState.Complete, SimulationManager.Get(study.Id)!.State);
        Assert.Single(SimulationManager.Reconstructions(study.Id));
        return SimulationManager.Get(study.Id)!;
    }

    private static void AssertUnchanged(StudyPicture before, SimulatedStudy study)
    {
        var after = Picture(study);
        Assert.Equal(before.Row, after.Row);
        Assert.Equal(before.Reconstructions, after.Reconstructions);
        Assert.Equal(before.Files, after.Files);
        Assert.False(Directory.Exists(Path.Combine(SimulationStore.Default.StagingRoot, study.Uid)));
    }

    [Fact]
    public async Task A_cancel_while_Acquire_Again_waits_in_the_queue_leaves_the_study_as_it_was()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = CompleteStudy(runner, "Waits");
        var before = Picture(study);

        SimulationJobs.EnqueueAcquisition(NewStudy("Runs first"), Request());
        Assert.True(await runner.StartedWithin());
        var again = SimulationJobs.EnqueueAcquireAgain(study, Request());
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(study.Id)!.State);
        Assert.True(SimulationJobs.Cancel(again));

        AssertUnchanged(before, study);
        Assert.Contains(AuditTrail.For(SimulationManager.Entity, study.Id.ToString(CultureInfo.InvariantCulture)),
            e => e.Field == "State" && e.OldValue == "Running" && e.NewValue == "Complete");
        runner.Release.Release();
        Idle();
        AssertUnchanged(before, study);
    }

    [Fact]
    public async Task A_cancel_while_a_stage_of_Acquire_Again_runs_leaves_the_study_as_it_was()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = CompleteStudy(runner, "Mid-stage");
        var before = Picture(study);

        var again = SimulationJobs.EnqueueAcquireAgain(study, Request());
        Assert.True(await runner.StartedWithin());
        Assert.True(SimulationJobs.Cancel(again));
        Idle();

        AssertUnchanged(before, study);
    }

    [Fact]
    public async Task A_failed_Acquire_Again_leaves_the_study_as_it_was_and_says_why()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = CompleteStudy(runner, "Fails again");
        var before = Picture(study);
        var notices = new List<string>();
        Action<string, string, Action?> listen = (t, m, _) => { lock (notices) notices.Add(t + "|" + m); };
        UserNotices.InfoRaised += listen;
        try
        {
            runner.Throw = new InvalidOperationException("The detector is out of range.");
            SimulationJobs.EnqueueAcquireAgain(study, Request());
            Assert.True(await runner.StartedWithin());
            runner.Release.Release();
            Idle();
        }
        finally
        {
            UserNotices.InfoRaised -= listen;
        }

        AssertUnchanged(before, study);
        Assert.Contains(notices, n => n.StartsWith(SimulationJobs.FailedTitle + "|", StringComparison.Ordinal) && n.Contains("out of range"));
    }

    [Fact]
    public void Files_that_cannot_be_moved_into_place_after_Acquire_Again_put_the_rows_back_as_they_were()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = CompleteStudy(runner, "Publish fails");
        var before = Picture(study);

        var completion = SimulationManager.AcquireAgain(study.Id, null);
        var added = new SimulationReconstruction { Name = "FBP Standard (again)", IsDefault = true };
        var id = SimulationManager.CompleteAcquisition(study.Id, 123, "{\"seed\":9}", 4.5, added, null);
        Assert.True(SimulationManager.GetReconstruction(id)!.IsDefault);
        SimulationManager.UndoAcquireAgain(study.Id, completion, id, null);

        AssertUnchanged(before, study);
    }

    [Fact]
    public async Task Raw_data_that_cannot_be_moved_into_place_after_Acquire_Again_leaves_the_earlier_files_byte_for_byte()
    {
        using var db = TestDatabase.Create();
        var runner = new GatedRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        var study = CompleteStudy(runner, "Raw move fails");
        var before = Picture(study);
        var store = SimulationStore.Default;
        var raw = store.RawDataFolder(study.Uid);
        SimulationStore.BeforeMoveForTests = (source, target) =>
        {
            if (string.Equals(target, raw, StringComparison.OrdinalIgnoreCase) && source.StartsWith(store.StagingRoot, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The disk refused the move.");
        };
        try
        {
            SimulationJobs.EnqueueAcquireAgain(study, Request());
            Assert.True(await runner.StartedWithin());
            runner.Release.Release();
            Idle();
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
        }

        AssertUnchanged(before, study);
        Assert.Empty(Directory.GetDirectories(store.CacheRoot, study.Uid + ".previous-*"));
    }

    [Fact]
    public void When_the_earlier_raw_data_cannot_be_put_back_both_folders_stay_and_the_message_says_where()
    {
        var root = Path.Combine(Path.GetTempPath(), "wp11c-" + Guid.NewGuid().ToString("N"));
        var store = new SimulationStore(Path.Combine(root, "app"), Path.Combine(root, "assets"));
        const string Uid = "0123456789abcdef0123456789abcdef";
        try
        {
            var raw = Directory.CreateDirectory(store.RawDataFolder(Uid)).FullName;
            File.WriteAllBytes(Path.Combine(raw, SimulationJobs.RawDataFileName), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(store.StagingRawFolder(Uid), SimulationJobs.RawDataFileName), [9, 9]);
            SimulationStore.BeforeMoveForTests = (source, target) =>
            {
                if (target.StartsWith(root, StringComparison.OrdinalIgnoreCase) && string.Equals(target, raw, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The disk refused the move.");
            };

            var e = Assert.Throws<SimulationStorageException>(() => store.PublishStaged(Uid));

            var aside = Assert.Single(Directory.GetDirectories(store.CacheRoot, Uid + ".previous-*"));
            Assert.Contains(aside, e.Message);
            Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(aside, SimulationJobs.RawDataFileName)));
        }
        finally
        {
            SimulationStore.BeforeMoveForTests = null;
            Directory.Delete(root, recursive: true);
        }
    }
}
