using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.SimulationDefinitionManagerTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>Simulated studies and reconstructions (SimulationManager): lifecycle, what is audited, the delete rule (Q6), files.</summary>
public class SimulationManagerTests
{
    private static readonly User Admin = new() { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator };
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
    private static readonly User Sam = new() { UserId = 3, Username = "sam", FirstName = "Sam", AccessLevel = AccessLevels.Physicist };

    private static List<AuditEntry> Audit(int id) => AuditTrail.For(SimulationManager.Entity, id.ToString(CultureInfo.InvariantCulture));

    private static void As(User? user, Action action)
    {
        GlobalConfig.currentUser = user;
        try { action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void A_study_is_audited_on_create_acquire_rename_and_delete_only()
    {
        using var db = TestDatabase.Create();
        var study = Study("ACR CT 120 kV");
        var id = 0;
        As(Pat, () => id = SimulationManager.CreateStudy(study));
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(id)!.State);
        Assert.Equal("pat", SimulationManager.Get(id)!.CreatedBy);
        Assert.Matches("^[0-9a-f]{32}$", study.Uid);
        var afterCreate = Audit(id).Count;
        Assert.Contains(Audit(id), e => e.Action == AuditTrail.Created && e.Field == "Name" && e.NewValue == "ACR CT 120 kV");
        Assert.Contains(Audit(id), e => e.Field == "Phantom" && e.NewValue == "acr-ct-464@1");

        // Draft autosaves are not audited.
        study.ParametersJson = "{\"kv\":100}";
        study.Quality = SimulationQuality.Preview;
        SimulationManager.SaveDraft(study);
        SimulationManager.SaveDraft(study);
        Assert.Equal(afterCreate, Audit(id).Count);
        Assert.Equal(SimulationQuality.Preview, SimulationManager.Get(id)!.Quality);
        Assert.Equal("{\"kv\":100}", SimulationManager.Get(id)!.ParametersJson);

        SimulationManager.Rename(id, "ACR CT 100 kV");
        SimulationManager.Rename(id, "ACR CT 100 kV");   // unchanged: no entry
        SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
        SimulationManager.Complete(id, rawBytes: 1234, fingerprintJson: "{\"f\":1}", durationSeconds: 2.5, by: GlobalConfig.currentUser);
        Assert.Equal(afterCreate + 2, Audit(id).Count);
        Assert.Contains(Audit(id), e => e.Field == "State" && e.OldValue == "Draft" && e.NewValue == "Running");
        Assert.Contains(Audit(id), e => e.Field == "Name" && e.OldValue == "ACR CT 120 kV" && e.NewValue == "ACR CT 100 kV");

        var done = SimulationManager.Get(id)!;
        Assert.Equal(SimulatedStudyState.Complete, done.State);
        Assert.Equal(1234, done.RawBytes);
        Assert.Equal(2.5, done.DurationSeconds);
        Assert.NotNull(done.CompletedAt);

        SimulationManager.Delete(id);
        Assert.Null(SimulationManager.Get(id));
        Assert.Equal(afterCreate + 3, Audit(id).Count);
        Assert.Contains(Audit(id), e => e.Action == AuditTrail.Deleted && e.OldValue == "ACR CT 100 kV");
    }

    [Fact]
    public void An_acquired_study_keeps_its_set_up_and_a_failed_one_can_be_acquired_again()
    {
        using var db = TestDatabase.Create();
        var study = Study("S");
        var id = SimulationManager.CreateStudy(study);
        SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
        Assert.Equal(SimulationManager.NotDraftMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.SaveDraft(study)).Message);
        Assert.Equal(SimulationManager.CannotAcquireMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.Acquire(id, by: GlobalConfig.currentUser)).Message);

        SimulationManager.Fail(id, "Out of memory", by: GlobalConfig.currentUser);
        Assert.Equal("Out of memory", SimulationManager.Get(id)!.Error);
        SimulationManager.Acquire(id, by: GlobalConfig.currentUser);
        Assert.Null(SimulationManager.Get(id)!.Error);
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(id)!.State);
        Assert.Throws<InvalidOperationException>(() => SimulationManager.Complete(999, 0, null, 0, by: GlobalConfig.currentUser));
    }

    [Fact]
    public void A_study_needs_exactly_one_phantom_and_one_simulated_unit()
    {
        using var db = TestDatabase.Create();
        var neither = Study("S");
        neither.BuiltInPhantomKey = null;
        Assert.Equal(SimulationManager.PhantomSourceMessage, Assert.Throws<ArgumentException>(() => SimulationManager.CreateStudy(neither)).Message);
        var both = Study("S", unitId: 5);
        both.BuiltInUnitKey = "generic-ct-64@1";
        Assert.Equal(SimulationManager.UnitSourceMessage, Assert.Throws<ArgumentException>(() => SimulationManager.CreateStudy(both)).Message);
    }

    [Theory]
    [InlineData("admin-any", true)]
    [InlineData("own", true)]
    [InlineData("other", false)]
    [InlineData("client", false)]
    [InlineData("nobody", true)]
    public void Administrators_delete_any_study_and_physicists_only_their_own(string who, bool allowed)
    {
        User? user = who switch
        {
            "admin-any" => Admin,
            "own" => Pat,
            "other" => Sam,
            "client" => new User { UserId = 9, Username = "pat", AccessLevel = AccessLevels.Client },
            _ => null
        };
        Assert.Equal(allowed, SimulationManager.CanDelete(user, " PAT "));
    }

    [Fact]
    public void A_physicist_cannot_delete_another_physicists_study_or_its_reconstructions()
    {
        using var db = TestDatabase.Create();
        var id = 0;
        var reconId = 0;
        As(Pat, () =>
        {
            id = SimulationManager.CreateStudy(Study("Pat's study"));
            reconId = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = id, Name = "Standard" }, by: GlobalConfig.currentUser);
        });

        GlobalConfig.currentUser = Sam;
        try
        {
            Assert.Equal(SimulationManager.DeleteOwnMessage, Assert.Throws<UnauthorizedAccessException>(() => SimulationManager.Delete(id)).Message);
            Assert.Throws<UnauthorizedAccessException>(() => SimulationManager.DeleteReconstruction(reconId));
            SimulationManager.Rename(id, "Renamed by Sam");   // only deleting is restricted
        }
        finally { GlobalConfig.currentUser = null; }

        Assert.NotNull(SimulationManager.Get(id));
        As(Admin, () => SimulationManager.Delete(id));
        Assert.Null(SimulationManager.Get(id));
        Assert.Empty(SimulationManager.Reconstructions(id));
    }

    [Fact]
    public void The_first_reconstruction_is_the_default_and_the_default_moves_when_it_is_deleted()
    {
        using var db = TestDatabase.Create();
        var id = SimulationManager.CreateStudy(Study("S"));
        var first = new SimulationReconstruction { StudyId = id, Name = "Standard", SizeBytes = 10, FileCount = 2 };
        SimulationManager.AddReconstruction(first, by: GlobalConfig.currentUser);
        var second = SimulationManager.AddReconstruction(new SimulationReconstruction { StudyId = id, Name = "Bone" }, by: GlobalConfig.currentUser);
        Assert.True(first.IsDefault);
        Assert.Equal($"Simulation/Studies/{first.Uid}", first.Path);
        Assert.Equal(first.Id, SimulationManager.Reconstructions(id).Single(r => r.IsDefault).Id);

        SimulationManager.SetDefaultReconstruction(second);
        Assert.Equal(second, SimulationManager.Reconstructions(id).Single(r => r.IsDefault).Id);
        SimulationManager.DeleteReconstruction(second);
        Assert.Equal(first.Id, SimulationManager.Reconstructions(id).Single(r => r.IsDefault).Id);
        SimulationManager.RenameReconstruction(first.Id, " Soft ");
        Assert.Equal("Soft", SimulationManager.GetReconstruction(first.Id)!.Name);
    }

    [Fact]
    public void Deleting_a_study_deletes_its_raw_data_staging_and_reconstruction_folders()
    {
        using var db = TestDatabase.Create();
        var study = Study("S");
        var id = SimulationManager.CreateStudy(study);
        var recon = new SimulationReconstruction { StudyId = id, Name = "Standard" };
        SimulationManager.AddReconstruction(recon, by: GlobalConfig.currentUser);
        var store = SimulationStore.Default;
        Directory.CreateDirectory(store.RawDataFolder(study.Uid));
        File.WriteAllText(Path.Combine(store.RawDataFolder(study.Uid), "a.osim"), "x");
        Directory.CreateDirectory(store.ReconstructionFolder(recon.Uid));
        store.StagingRawFolder(study.Uid);

        SimulationManager.Delete(id);

        Assert.False(Directory.Exists(store.RawDataFolder(study.Uid)));
        Assert.False(Directory.Exists(store.ReconstructionFolder(recon.Uid)));
        Assert.False(Directory.Exists(Path.Combine(store.StagingRoot, study.Uid)));
    }

    [Fact]
    public void A_study_group_is_read_back_in_order()
    {
        using var db = TestDatabase.Create();
        var a = Study("A");
        a.GroupUid = "g1";
        a.GroupKind = StudyGroupKind.Compare;
        a.GroupRole = "A";
        var b = Study("B");
        b.GroupUid = "g1";
        b.GroupKind = StudyGroupKind.Compare;
        b.GroupRole = "B";
        SimulationManager.CreateStudy(a);
        SimulationManager.CreateStudy(b);
        Assert.Equal(new[] { "A", "B" }, SimulationManager.InGroup("g1").Select(s => s.GroupRole));
        Assert.Equal(StudyGroupKind.Compare, SimulationManager.GetByUid(b.Uid)!.GroupKind);
        Assert.Equal(2, SimulationManager.All().Count);
    }
}
