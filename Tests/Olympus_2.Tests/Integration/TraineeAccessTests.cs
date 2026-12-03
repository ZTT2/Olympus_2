using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The Trainee access level (D163): education pages only, no sites, nothing physicist-only changed, and in Sim Rad only its
/// own work (<see cref="SimRadAccess"/>). Rows seeded with nobody signed in belong to "(not signed in)", so to someone else.
/// </summary>
public class TraineeAccessTests
{
    private static readonly string[] Tables = ["Phantoms", "SimulatedUnits", "SimulatedStudies", "SimulationReconstructions", "AuditLog"];

    private sealed record Seeded(int PhantomId, int UnitId, int RunningId, int DraftId, int ReconstructionId, SimulatedStudy Draft);

    private static SimulatedStudy NewStudy(string name, string? createdBy = null) => new()
    {
        Name = name, BuiltInPhantomKey = "acr-ct-464@1", BuiltInUnitKey = "generic-ct-64@1", PhantomSnapshotJson = "{\"p\":1}",
        UnitSnapshotJson = "{\"u\":1}", CreatedBy = createdBy ?? string.Empty
    };

    private static User AddTrainee() => TestUsers.AddAccount("trainee", AccessLevels.Trainee);

    /// <summary>Someone else's Sim Rad work, made with nobody signed in.</summary>
    private static Seeded SeedOthers()
    {
        var phantomId = PhantomManager.Save(new Phantom { Name = "Theirs", DefinitionJson = "{}" });
        var unitId = SimulatedUnitManager.Save(new SimulatedUnit { Name = "Their CT", Modality = "Ct" });
        var runningId = SimulationManager.CreateStudy(NewStudy("Running"));
        SimulationManager.Acquire(runningId, by: null);
        var draft = NewStudy("Draft");
        var draftId = SimulationManager.CreateStudy(draft);
        draft.Id = draftId;
        var reconId = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = draftId, Name = "Standard" }, by: null);
        return new Seeded(phantomId, unitId, runningId, draftId, reconId, draft);
    }

    private static Dictionary<string, Action<User>> ChangesToOthers(Seeded s) => new()
    {
        ["PhantomManager.Save (change)"] = _ => PhantomManager.Save(new Phantom { Id = s.PhantomId, Name = "Renamed", DefinitionJson = "{}" }),
        ["PhantomManager.Delete"] = _ => PhantomManager.Delete(s.PhantomId),
        ["SimulatedUnitManager.Save (change)"] = _ => SimulatedUnitManager.Save(new SimulatedUnit { Id = s.UnitId, Name = "Renamed", Modality = "Ct" }),
        ["SimulatedUnitManager.Delete"] = _ => SimulatedUnitManager.Delete(s.UnitId),
        ["SimulationManager.SaveDraft"] = _ => SimulationManager.SaveDraft(s.Draft),
        ["SimulationManager.Rename"] = _ => SimulationManager.Rename(s.DraftId, "Renamed"),
        ["SimulationManager.SaveNotes"] = _ => SimulationManager.SaveNotes(s.DraftId, "Mine now"),
        ["SimulationManager.Acquire"] = t => SimulationManager.Acquire(s.DraftId, t),
        ["SimulationManager.Complete"] = t => SimulationManager.Complete(s.RunningId, 1, null, 1, t),
        ["SimulationManager.Fail"] = t => SimulationManager.Fail(s.RunningId, "x", t),
        ["SimulationManager.ReturnToDraft"] = t => SimulationManager.ReturnToDraft(s.RunningId, t),
        ["SimulationManager.Delete"] = _ => SimulationManager.Delete(s.DraftId),
        ["SimulationManager.DeleteRawData"] = _ => SimulationManager.DeleteRawData(s.DraftId),
        ["SimulationManager.AddReconstruction"] = t => SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = s.DraftId, Name = "Bone" }, t),
        ["SimulationManager.SetDefaultReconstruction"] = _ => SimulationManager.SetDefaultReconstruction(s.ReconstructionId),
        ["SimulationManager.RenameReconstruction"] = _ => SimulationManager.RenameReconstruction(s.ReconstructionId, "Renamed"),
        ["SimulationManager.DeleteReconstruction"] = _ => SimulationManager.DeleteReconstruction(s.ReconstructionId),
    };

    public static TheoryData<string> ChangeNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in ChangesToOthers(new Seeded(0, 0, 0, 0, 0, new SimulatedStudy())).Keys) data.Add(name);
        return data;
    }

    private static List<long> RowCounts() => Tables.Select(t => (long)Db.CountRows(t)).ToList();

    [Fact]
    public void Trainee_is_an_access_level_for_the_education_pages_only()
    {
        Assert.Contains("Trainee", AccessLevels.Names);
        Assert.Equal(AccessLevels.Trainee, AccessLevels.FromName("trainee"));
        Assert.Equal("Trainee", AccessLevels.Name(AccessLevels.Trainee));

        var trainee = new User { Username = "t", AccessLevel = AccessLevels.Trainee };
        Assert.True(trainee.IsTrainee);
        Assert.True(trainee.CanUseEducationApplications);
        Assert.False(trainee.CanUsePhysicistApplications);
        Assert.False(trainee.IsAdministrator);
        Assert.False(ClientAccess.CanEdit(trainee));
        Assert.False(new User { AccessLevel = AccessLevels.Client }.CanUseEducationApplications);
        Assert.True(new User { AccessLevel = AccessLevels.Physicist }.CanUseEducationApplications);
    }

    [Fact]
    public void A_trainee_sees_no_site_even_with_sites_assigned_and_cannot_change_physicist_data()
    {
        using var db = TestDatabase.Create();
        var trainee = AddTrainee();
        ClientAccess.SetSites(trainee.UserId, [1, 2]);

        GlobalConfig.currentUser = trainee;
        try
        {
            Assert.Empty(ClientAccess.VisibleSiteIds(trainee)!);
            var refused = Assert.Throws<UnauthorizedAccessException>(() => ClientAccess.EnsureCanEdit());
            Assert.Equal(ClientAccess.TraineeMessage, refused.Message);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_trainee_makes_and_changes_its_own_Sim_Rad_work_in_its_own_name()
    {
        using var db = TestDatabase.Create();
        var trainee = AddTrainee();

        GlobalConfig.currentUser = trainee;
        try
        {
            // A trainee can't make a study in someone else's name.
            var id = SimulationManager.CreateStudy(NewStudy("Mine", createdBy: "someone.else"));
            Assert.Equal("trainee", SimulationManager.Get(id)!.CreatedBy);
            SimulationManager.Rename(id, "Mine 2");
            SimulationManager.SaveNotes(id, "Notes");
            var recon = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = id, Name = "Bone" }, trainee);
            SimulationManager.RenameReconstruction(recon, "Bone 2");
            SimulationManager.Acquire(id, trainee);
            Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(id)!.State);

            var spare = SimulationManager.CreateStudy(NewStudy("Spare"));
            SimulationManager.Delete(spare);
            Assert.Null(SimulationManager.Get(spare));

            var phantom = PhantomManager.Save(new Phantom { Name = "My phantom", DefinitionJson = "{}" });
            PhantomManager.Save(new Phantom { Id = phantom, Name = "My phantom 2", DefinitionJson = "{}" });
            Assert.Equal("My phantom 2", PhantomManager.Get(phantom)!.Name);
            var unit = SimulatedUnitManager.Save(new SimulatedUnit { Name = "My CT", Modality = "Ct" });
            SimulatedUnitManager.Delete(unit);
            Assert.True(UserSimulationSettingsManager.Save(UserSimulationSettings.Default));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [MemberData(nameof(ChangeNames))]
    public void A_trainee_cannot_change_someone_elses_Sim_Rad_work_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        var trainee = AddTrainee();
        var seeded = SeedOthers();
        var before = RowCounts();

        GlobalConfig.currentUser = trainee;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => ChangesToOthers(seeded)[write](trainee));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, RowCounts());
        Assert.Equal("Theirs", PhantomManager.Get(seeded.PhantomId)!.Name);
        Assert.Equal("Draft", SimulationManager.Get(seeded.DraftId)!.Name);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(seeded.DraftId)!.State);
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(seeded.RunningId)!.State);
        Assert.Equal("Standard", SimulationManager.GetReconstruction(seeded.ReconstructionId)!.Name);
    }

    [Fact]
    public void A_trainee_duplicates_someone_elses_study_into_its_own_copy()
    {
        using var db = TestDatabase.Create();
        var trainee = AddTrainee();
        var seeded = SeedOthers();

        GlobalConfig.currentUser = trainee;
        try
        {
            var copy = SimulationManager.Duplicate(seeded.DraftId);
            Assert.Equal("trainee", SimulationManager.Get(copy)!.CreatedBy);
            SimulationManager.Rename(copy, "My copy");
            Assert.Equal("My copy", SimulationManager.Get(copy)!.Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_physicist_still_changes_anyones_Sim_Rad_work()
    {
        using var db = TestDatabase.Create();
        var physicist = TestUsers.AddAccount("phil", AccessLevels.Physicist);
        var seeded = SeedOthers();

        GlobalConfig.currentUser = physicist;
        try
        {
            SimulationManager.Rename(seeded.DraftId, "Renamed");
            PhantomManager.Save(new Phantom { Id = seeded.PhantomId, Name = "Renamed", DefinitionJson = "{}" });
            Assert.Equal("Renamed", SimulationManager.Get(seeded.DraftId)!.Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Resources_is_read_only_and_the_DICOM_Viewer_saves_no_series_for_a_trainee()
    {
        using var db = TestDatabase.Create();
        var trainee = AddTrainee();

        GlobalConfig.currentUser = trainee;
        try
        {
            var resources = new ResourceViewModel();
            Assert.NotEmpty(resources.Tabs);
            Assert.All(resources.Tabs, tab => Assert.False(tab.CanChange));
            var viewer = new DicomViewerViewModel();
            Assert.True(viewer.CanEdit);
            Assert.False(viewer.CanSaveToUnit);
            Assert.False(viewer.SaveToUnitCommand.CanExecute(null));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
