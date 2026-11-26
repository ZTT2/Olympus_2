using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// An Approved shielding design is locked (WP-03e, decision N2, architecture.md D127): saving it is refused, New revision
/// copies it to a Draft with the next revision number, and only an administrator with a reason takes it back to Draft.
/// </summary>
public class ShieldingDesignLockTests
{
    private static int AddDesign(int unitId, string status, string name = "Rad Room", int revision = 1, string? floorplanData = null,
        string? imagePath = null) =>
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = name, Revision = revision, Status = status, DesignType = ShieldingOptions.DesignTypes[0],
            Designer = "A. Physicist", Notes = "Approved by the RSO", BeamKvp = 90, FloorplanData = floorplanData,
            FloorplanImagePath = imagePath,
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in", RequiredLeadEquivalent = 0.9 },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });

    /// <summary>Every stored column of the design row and of its barrier rows, as text, for a byte-for-byte comparison.</summary>
    internal static string StoredRows(int designId)
    {
        static string Row(Microsoft.Data.Sqlite.SqliteDataReader r) => string.Join("|",
            Enumerable.Range(0, r.FieldCount).Select(i => $"{r.GetName(i)}={(r.IsDBNull(i) ? "<null>" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))}"));
        var design = Db.Query("SELECT * FROM ShieldingDesigns WHERE ID = $id", Row, ("$id", designId));
        var barriers = Db.Query("SELECT * FROM ShieldingBarriers WHERE DesignID = $id ORDER BY ID", Row, ("$id", designId));
        return string.Join("\n", design.Concat(barriers));
    }

    /// <summary>The value of every public read-write property but <paramref name="except"/>, as text.</summary>
    private static string Inputs(object model, params string[] except) => string.Join("|", model.GetType().GetProperties()
        .Where(p => p.CanRead && p.CanWrite && !except.Contains(p.Name))
        .Select(p => $"{p.Name}={Convert.ToString(p.GetValue(model), System.Globalization.CultureInfo.InvariantCulture)}"));

    private static string Plan(string wallName)
    {
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { Id = "w1", Name = wallName, X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 });
        return plan.ToJson();
    }

    [Fact]
    public void Saving_an_approved_design_is_refused_and_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved");
        var before = StoredRows(id);
        var auditRows = AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()).Count;

        var edited = ShieldingManager.GetDesign(id)!;
        edited.Notes = "Changed after approval";
        edited.Barriers[0].SpecifiedThickness = "1/32 in";
        var refused = Assert.Throws<InvalidOperationException>(() => ShieldingManager.UpdateDesign(edited));
        Assert.Equal(ShieldingManager.ApprovedLockMessage, refused.Message);

        // A copy that claims another status is refused too: the stored status decides.
        edited.Status = "Draft";
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.UpdateDesign(edited));

        Assert.Equal(before, StoredRows(id));
        Assert.Equal(auditRows, AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()).Count);
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("In Review")]
    public void A_draft_or_in_review_design_can_still_be_approved(string status)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, status);
        var design = ShieldingManager.GetDesign(id)!;
        design.Status = "Approved";
        ShieldingManager.UpdateDesign(design);
        Assert.Equal("Approved", ShieldingManager.GetDesign(id)!.Status);
    }

    [Fact]
    public void A_client_is_refused_before_the_lock_is_checked()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved");
        var before = StoredRows(id);
        var design = ShieldingManager.GetDesign(id)!;
        design.Notes = "By a client";

        GlobalConfig.currentUser = new User { UserId = 99, Username = "client.lock", FirstName = "Clara", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingManager.UpdateDesign(design));
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingManager.NewRevision(id));
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingManager.ReturnToDraft(id, "Client reason"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, StoredRows(id));
        Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id));
    }

    [Fact]
    public void New_revision_copies_the_design_to_a_draft_and_leaves_the_approved_one_byte_identical()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved", revision: 2, floorplanData: Plan("North"));
        var before = StoredRows(id);

        var revisionId = ShieldingManager.NewRevision(id);

        Assert.NotEqual(id, revisionId);
        Assert.Equal(before, StoredRows(id));
        var source = ShieldingManager.GetDesign(id)!;
        var revision = ShieldingManager.GetDesign(revisionId)!;
        Assert.Equal("Draft", revision.Status);
        Assert.Equal(3, revision.Revision);
        Assert.Equal(source.Name, revision.Name);
        Assert.Equal(source.UnitID, revision.UnitID);
        Assert.Equal(source.Notes, revision.Notes);
        Assert.Equal(source.BeamKvp, revision.BeamKvp);
        Assert.Equal(source.FloorplanData, revision.FloorplanData);
        Assert.Equal(source.Barriers.Select(b => (b.Name, b.WallId, b.SpecifiedThickness, b.RequiredLeadEquivalent)),
            revision.Barriers.Select(b => (b.Name, b.WallId, b.SpecifiedThickness, b.RequiredLeadEquivalent)));
        Assert.DoesNotContain(revision.Barriers, b => source.Barriers.Any(s => s.BarrierID == b.BarrierID));
        // Every stored input is copied, including ones added after this test was written.
        Assert.Equal(Inputs(source, "DesignID", "Revision", "Status", "CreatedDate", "ModifiedDate", "Barriers"),
            Inputs(revision, "DesignID", "Revision", "Status", "CreatedDate", "ModifiedDate", "Barriers"));
        Assert.Equal(source.Barriers.Select(b => Inputs(b, "BarrierID", "DesignID")), revision.Barriers.Select(b => Inputs(b, "BarrierID", "DesignID")));

        // One audit row, on the new design, naming the revision it came from.
        var audit = Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, revisionId.ToString()));
        Assert.Equal(AuditTrail.Created, audit.Action);
        Assert.Contains("Rev 2", audit.NewValue);
        Assert.Contains("Rev 3", audit.NewValue);

        // The draft is editable; the approved revision stays as it was.
        revision.FloorplanData = Plan("North (moved)");
        revision.Barriers[0].SpecifiedThickness = "1/8 in";
        ShieldingManager.UpdateDesign(revision);
        Assert.Equal(before, StoredRows(id));
    }

    [Fact]
    public void A_second_new_revision_takes_the_next_number_after_the_highest()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved");
        var first = ShieldingManager.NewRevision(id);
        var second = ShieldingManager.NewRevision(id);
        Assert.Equal(2, ShieldingManager.GetDesign(first)!.Revision);
        Assert.Equal(3, ShieldingManager.GetDesign(second)!.Revision);
    }

    [Fact]
    public void New_revision_gives_the_draft_its_own_floorplan_files()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        Directory.CreateDirectory(GlobalConfig.assetPath_Shielding);
        var imageFile = Path.Combine(GlobalConfig.assetPath_Shielding, $"floorplan_{Guid.NewGuid():N}.png");
        var underlayFile = Path.Combine(GlobalConfig.assetPath_Shielding, $"underlay_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(imageFile, [1, 2, 3]);
        File.WriteAllBytes(underlayFile, [4, 5, 6]);
        var plan = new FloorplanModel { UnderlayPath = GlobalConfig.ToStoredAssetPath(underlayFile) };
        var id = AddDesign(unit.id!.Value, "Approved", floorplanData: plan.ToJson(), imagePath: GlobalConfig.ToStoredAssetPath(imageFile));

        var revision = ShieldingManager.GetDesign(ShieldingManager.NewRevision(id))!;

        // Saving the draft rewrites its own files (same names): they must not be the approved design's files.
        Assert.NotEqual(GlobalConfig.ToStoredAssetPath(imageFile), revision.FloorplanImagePath);
        var copiedUnderlay = FloorplanModel.FromJson(revision.FloorplanData).UnderlayPath;
        Assert.NotEqual(plan.UnderlayPath, copiedUnderlay);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(GlobalConfig.ResolveAssetPath(revision.FloorplanImagePath)!));
        Assert.Equal([4, 5, 6], File.ReadAllBytes(GlobalConfig.ResolveAssetPath(copiedUnderlay)!));

        // Deleting the draft removes only its own copies.
        ShieldingManager.DeleteDesign(revision.DesignID);
        Assert.True(File.Exists(imageFile));
        Assert.True(File.Exists(underlayFile));
    }

    [Fact]
    public void Only_an_administrator_with_a_reason_takes_an_approved_design_back_to_draft_and_it_is_audited()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved");
        var before = StoredRows(id);

        GlobalConfig.currentUser = new User { UserId = 98, Username = "phys.lock", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingManager.ReturnToDraft(id, "Wrong wall"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(before, StoredRows(id));

        GlobalConfig.currentUser = new User { UserId = 1, Username = "admin.lock", FirstName = "Ada", AccessLevel = AccessLevels.Administrator };
        try
        {
            Assert.Throws<ArgumentException>(() => ShieldingManager.ReturnToDraft(id, "  "));
            Assert.Equal(before, StoredRows(id));

            ShieldingManager.ReturnToDraft(id, "Approved by mistake: the north wall is wrong");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        var design = ShieldingManager.GetDesign(id)!;
        Assert.Equal("Draft", design.Status);
        var audit = Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()), e => e.Field == "Status" && e.Action == AuditTrail.Changed);
        Assert.Equal("Approved", audit.OldValue);
        Assert.Contains("Draft", audit.NewValue);
        Assert.Contains("the north wall is wrong", audit.NewValue);
        Assert.Equal("admin.lock", audit.UserName);

        // Back to Draft, it can be edited again; a design that isn't approved can't be taken back.
        design.Notes = "Corrected";
        ShieldingManager.UpdateDesign(design);
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.ReturnToDraft(id, "Again"));
    }

    [Fact]
    public void An_approved_design_can_be_archived_and_only_its_status_changes()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Approved", floorplanData: Plan("North"));
        var before = StoredRows(id);

        ShieldingManager.ArchiveDesign(id);

        var design = ShieldingManager.GetDesign(id)!;
        Assert.Equal("Archived", design.Status);
        static string WithoutStatus(string rows) => string.Join("\n", rows.Split('\n').Select(r =>
            string.Join("|", r.Split('|').Where(c => !c.StartsWith("Status=", StringComparison.Ordinal) && !c.StartsWith("ModifiedDate=", StringComparison.Ordinal)))));
        Assert.Equal(WithoutStatus(before), WithoutStatus(StoredRows(id)));
        var audit = Assert.Single(AuditTrail.For(ShieldingManager.DesignEntity, id.ToString()), e => e.Action != AuditTrail.Created);
        Assert.Equal((AuditTrail.Changed, "Status", "Approved", "Archived"), (audit.Action, audit.Field, audit.OldValue, audit.NewValue));

        // Archived stays locked (it was approved); a draft isn't archived this way; a client can't archive.
        design.Notes = "Changed after archiving";
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.UpdateDesign(design));
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.ArchiveDesign(id));
        var draft = AddDesign(unit.id!.Value, "Draft", name: "Other");
        Assert.Throws<InvalidOperationException>(() => ShieldingManager.ArchiveDesign(draft));
        GlobalConfig.currentUser = new User { UserId = 99, Username = "client.lock", FirstName = "Clara", AccessLevel = AccessLevels.Client };
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => ShieldingManager.ArchiveDesign(id));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        // An administrator can still take it back to Draft.
        ShieldingManager.ReturnToDraft(id, "Archived by mistake");
        Assert.Equal("Draft", ShieldingManager.GetDesign(id)!.Status);
    }
}
