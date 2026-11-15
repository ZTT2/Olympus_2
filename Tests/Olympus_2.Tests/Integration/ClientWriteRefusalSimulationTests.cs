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
        Name = name, BuiltInPhantomKey = "acr-ct-464@1", BuiltInUnitKey = "generic-ct-64@1", PhantomSnapshotJson = "{}", UnitSnapshotJson = "{}"
    };

    private static Seeded Seed()
    {
        var phantomId = PhantomManager.Save(new Phantom { Name = "Mine", DefinitionJson = "{}" });
        var unitId = SimulatedUnitManager.Save(new SimulatedUnit { Name = "Our CT", Modality = "Ct" });
        var studyId = SimulationManager.CreateStudy(NewStudy("Running"));
        SimulationManager.Acquire(studyId);
        var draft = NewStudy("Draft");
        var draftId = SimulationManager.CreateStudy(draft);
        var reconId = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = draftId, Name = "Standard" });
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
        ["SimulationManager.Acquire"] = () => SimulationManager.Acquire(s.DraftId),
        ["SimulationManager.Complete"] = () => SimulationManager.Complete(s.StudyId, 1, null, 1),
        ["SimulationManager.Fail"] = () => SimulationManager.Fail(s.StudyId, "x"),
        ["SimulationManager.Delete"] = () => SimulationManager.Delete(s.DraftId),
        ["SimulationManager.AddReconstruction"] = () => SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = s.DraftId, Name = "Bone" }),
        ["SimulationManager.SetDefaultReconstruction"] = () => SimulationManager.SetDefaultReconstruction(s.ReconstructionId),
        ["SimulationManager.RenameReconstruction"] = () => SimulationManager.RenameReconstruction(s.ReconstructionId, "Renamed"),
        ["SimulationManager.DeleteReconstruction"] = () => SimulationManager.DeleteReconstruction(s.ReconstructionId),
        ["UserSimulationSettingsManager.Save"] = () => UserSimulationSettingsManager.Save(UserSimulationSettings.Default),
        ["UserSimulationSettingsManager.SetLayout"] = () => UserSimulationSettingsManager.SetLayout(SimulationLayout.Notebook)
    };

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

        GlobalConfig.currentUser = new User { UserId = 1, Username = "client.sim", FirstName = "Clara", AccessLevel = AccessLevels.Client };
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
