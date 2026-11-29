using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The phantom simulation writes (PhantomManager, SimulatedUnitManager, SimulationManager, UserSimulationSettingsManager)
/// call <see cref="ClientAccess.EnsureCanEdit"/>: each is run as a Client and must throw
/// <see cref="UnauthorizedAccessException"/> and leave the stored rows as they were.
/// </summary>
public class ClientWriteRefusalSimulationTests
{
    private sealed record Seeded(int PhantomId, int UnitId, int StudyId, int DraftId, int ReconstructionId, SimulatedStudy Draft);

    private static readonly string[] Tables = ["Phantoms", "SimulatedUnits", "SimulatedStudies", "SimulationReconstructions", "UserSimulationSettings", "AuditLog"];

    private static SimulatedStudy NewStudy(string name) => new()
    {
        Name = name, BuiltInPhantomKey = "acr-ct-464@1", BuiltInUnitKey = "generic-ct-64@1", PhantomSnapshotJson = "{\"p\":1}", UnitSnapshotJson = "{\"u\":1}"
    };

    /// <summary>The client account: signed in for the theory, and the captured <c>by</c> of a job's writes.</summary>
    private static readonly User Client = new() { UserId = 1, Username = "client.sim", FirstName = "Clara", AccessLevel = AccessLevels.Client };

    private static SimulationReconstruction NewReconstruction(int studyId) => new() { StudyId = studyId, Name = "Bone" };

    private static Seeded Seed()
    {
        var phantomId = PhantomManager.Save(new Phantom { Name = "Mine", DefinitionJson = "{}" });
        var unitId = SimulatedUnitManager.Save(new SimulatedUnit { Name = "Our CT", Modality = "Ct" });
        var studyId = SimulationManager.CreateStudy(NewStudy("Running"));
        SimulationManager.Acquire(studyId, by: GlobalConfig.currentUser);
        var draft = NewStudy("Draft");
        var draftId = SimulationManager.CreateStudy(draft);
        var reconId = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = draftId, Name = "Standard" }, by: GlobalConfig.currentUser);
        return new Seeded(phantomId, unitId, studyId, draftId, reconId, draft);
    }

    private static Dictionary<string, Action> Writes(Seeded s) => new()
    {
        ["PhantomManager.Save"] = () => PhantomManager.Save(new Phantom { Name = "Client", DefinitionJson = "{}" }),
        ["PhantomManager.Save (change)"] = () => PhantomManager.Save(new Phantom { Id = s.PhantomId, Name = "Renamed", DefinitionJson = "{}" }),
        ["PhantomManager.Delete"] = () => PhantomManager.Delete(s.PhantomId),
        ["SimulatedUnitManager.Save"] = () => SimulatedUnitManager.Save(new SimulatedUnit { Name = "Client", Modality = "Ct" }),
        ["SimulatedUnitManager.Delete"] = () => SimulatedUnitManager.Delete(s.UnitId),
        ["SimulationManager.CreateStudy"] = () => SimulationManager.CreateStudy(NewStudy("Client")),
        ["SimulationManager.SaveDraft"] = () => SimulationManager.SaveDraft(s.Draft),
        ["SimulationManager.Rename"] = () => SimulationManager.Rename(s.DraftId, "Renamed"),
        ["SimulationManager.Acquire"] = () => SimulationManager.Acquire(s.DraftId, by: GlobalConfig.currentUser),
        ["SimulationManager.Complete"] = () => SimulationManager.Complete(s.StudyId, 1, null, 1, by: GlobalConfig.currentUser),
        ["SimulationManager.Fail"] = () => SimulationManager.Fail(s.StudyId, "x", by: GlobalConfig.currentUser),
        ["SimulationManager.Delete"] = () => SimulationManager.Delete(s.DraftId),
        ["SimulationManager.Duplicate"] = () => SimulationManager.Duplicate(s.DraftId),
        ["SimulationManager.SaveNotes"] = () => SimulationManager.SaveNotes(s.DraftId, "Client notes"),
        ["SimulationManager.DeleteRawData"] = () => SimulationManager.DeleteRawData(s.DraftId),
        ["SimulationManager.AddReconstruction"] = () => SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = s.DraftId, Name = "Bone" }, by: GlobalConfig.currentUser),
        ["SimulationManager.SetDefaultReconstruction"] = () => SimulationManager.SetDefaultReconstruction(s.ReconstructionId),
        ["SimulationManager.RenameReconstruction"] = () => SimulationManager.RenameReconstruction(s.ReconstructionId, "Renamed"),
        ["SimulationManager.DeleteReconstruction"] = () => SimulationManager.DeleteReconstruction(s.ReconstructionId),
        ["UserSimulationSettingsManager.Save"] = () => UserSimulationSettingsManager.Save(UserSimulationSettings.Default),
        ["UserSimulationSettingsManager.SetLayout"] = () => UserSimulationSettingsManager.SetLayout(SimulationLayout.Notebook)
    };

    /// <summary>The writes of a simulation job, each made for the account the job captured (<c>by</c>), here a client.</summary>
    private static Dictionary<string, Action> JobWrites(Seeded s) => new()
    {
        ["SimulationManager.Acquire (by)"] = () => SimulationManager.Acquire(s.DraftId, Client),
        ["SimulationManager.Complete (by)"] = () => SimulationManager.Complete(s.StudyId, 1, null, 1, Client),
        ["SimulationManager.Fail (by)"] = () => SimulationManager.Fail(s.StudyId, "x", Client),
        ["SimulationManager.CompleteAcquisition"] = () => SimulationManager.CompleteAcquisition(s.StudyId, 1, null, 1, NewReconstruction(s.StudyId), Client),
        ["SimulationManager.UndoCompletion"] = () => SimulationManager.UndoCompletion(s.StudyId, s.ReconstructionId, "x", Client),
        ["SimulationManager.ReturnToDraft"] = () => SimulationManager.ReturnToDraft(s.StudyId, Client),
        ["SimulationManager.AcquireAgain"] = () => SimulationManager.AcquireAgain(s.StudyId, Client),
        ["SimulationManager.UndoAcquireAgain"] = () => SimulationManager.UndoAcquireAgain(s.StudyId, new StudyCompletion(null, 1L, null, null, null, null), null, Client),
    };

    public static TheoryData<string> JobWriteNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in JobWrites(new Seeded(0, 0, 0, 0, 0, new SimulatedStudy())).Keys) data.Add(name);
        return data;
    }

    // Nobody is signed in (a job that outlived its session): the captured client account alone is refused.
    [Theory]
    [MemberData(nameof(JobWriteNames))]
    public void A_job_write_for_a_captured_client_account_is_refused_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        var seeded = Seed();
        var before = RowCounts();

        Assert.Throws<UnauthorizedAccessException>(JobWrites(seeded)[write]);

        Assert.Equal(before, RowCounts());
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(seeded.StudyId)!.State);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(seeded.DraftId)!.State);
    }

    public static TheoryData<string> WriteNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Writes(new Seeded(0, 0, 0, 0, 0, new SimulatedStudy())).Keys) data.Add(name);
        return data;
    }

    private static List<long> RowCounts() => Tables.Select(t => (long)Db.CountRows(t)).ToList();

    [Theory]
    [MemberData(nameof(WriteNames))]
    public void A_client_cannot_make_this_write_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        var seeded = Seed();
        var before = RowCounts();

        GlobalConfig.currentUser = Client;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(Writes(seeded)[write]);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, RowCounts());
        Assert.Equal("Mine", PhantomManager.Get(seeded.PhantomId)!.Name);
        Assert.Equal("Draft", SimulationManager.Get(seeded.DraftId)!.Name);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(seeded.DraftId)!.State);
        Assert.Equal("Standard", SimulationManager.GetReconstruction(seeded.ReconstructionId)!.Name);
    }
}
