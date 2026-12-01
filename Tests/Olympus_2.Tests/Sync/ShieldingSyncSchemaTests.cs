using System.Text.RegularExpressions;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Sync;

/// <summary>
/// Sync Stage P (multi-user-sync-plan.md rev. 2, P2 and P3; architecture.md D145): shielding designs are locked records,
/// and the catalogue declares the file paths inside the floorplan JSON and the photo names with their 8-hex suffix.
/// </summary>
public sealed class ShieldingSyncSchemaTests
{
    [Fact]
    public void A_shielding_design_is_a_locked_record_once_Approved()
    {
        var designs = SyncSchema.Find("ShieldingDesigns")!;
        Assert.Equal(SyncGroup.LockedRecords, designs.Group);
        Assert.Equal("Status IN ('Approved', 'Archived')", designs.LockPredicate);   // D147: Archived stays locked (D127)
        Assert.Equal("Version", designs.VersionColumn);
        Assert.Equal(SyncGroup.LockedRecords, SyncSchema.Find("ShieldingBarriers")!.Group);   // the barriers follow their design
        Assert.Equal("Approved", ShieldingManager.ApprovedStatus);                           // the predicate's literal is the app's status
    }

    [Fact]
    public void An_existing_database_gets_the_design_version_and_its_designs_start_at_1()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Room 1", Revision = 1, Status = "Draft" });
        using (var c = db.Open()) Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE ShieldingDesigns DROP COLUMN Version");   // as before Stage P

        ShieldingManager.CreateTables();

        using var after = db.Open();
        Assert.Equal(1, Db.ScalarLong(after, "SELECT Version FROM ShieldingDesigns WHERE ID = $id", ("$id", id)));
    }

    [Fact]
    public void Every_JSON_path_column_has_a_folder_rule_and_well_formed_paths()
    {
        var columns = SyncSchema.Tables.SelectMany(t => t.Columns.Where(c => c.Kind == ColumnKind.JsonPaths).Select(c => (t, c))).ToList();
        Assert.Equal(["ShieldingDesigns.FloorplanData", "ShieldingVerifications.FloorplanSnapshot"],
            columns.Select(x => $"{x.t.Name}.{x.c.Name}").Order());
        foreach (var (table, column) in columns)
        {
            Assert.False(string.IsNullOrEmpty(column.Rule), $"{table.Name}.{column.Name} needs a folder rule");
            Assert.NotEmpty(column.JsonPaths!);
            foreach (var path in column.JsonPaths!) SyncJsonPath.Values(null, path);   // throws on a malformed path
        }
    }

    [Fact]
    public void The_design_floorplan_paths_name_the_files_a_saved_plan_holds()
    {
        var json = Plan().ToJson();
        var paths = SyncSchema.Find("ShieldingDesigns")!.Column("FloorplanData")!.JsonPaths!;

        Assert.Equal(["Shielding/underlay.png", "Shielding/a.png", "Shielding/b.png"], paths.SelectMany(p => SyncJsonPath.Values(json, p)));
    }

    [Fact]
    public void The_verification_snapshot_paths_name_the_files_a_stored_snapshot_holds()
    {
        var json = new VerificationFloorplanSnapshot(Plan().ToJson(), "Shielding/drawing.png").ToJson();
        var paths = SyncSchema.Find("ShieldingVerifications")!.Column("FloorplanSnapshot")!.JsonPaths!;

        Assert.Equal(["Shielding/drawing.png", "Shielding/underlay.png", "Shielding/a.png", "Shielding/b.png"],
            paths.SelectMany(p => SyncJsonPath.Values(json, p)));
        Assert.StartsWith("Shielding/Verifications/{ID}/" + Olympus_2.Services.VerificationFloorplanFiles.FolderPrefix,
            SyncSchema.Find("ShieldingVerifications")!.Column("FloorplanSnapshot")!.Rule);
    }

    [Fact]
    public void A_JSON_path_skips_what_is_missing_and_text_that_is_not_JSON()
    {
        Assert.Empty(SyncJsonPath.Values("not json", "$.UnderlayPath"));
        Assert.Empty(SyncJsonPath.Values("{\"UnderlayPath\":null,\"Items\":{}}", "$.UnderlayPath"));
        Assert.Empty(SyncJsonPath.Values("{\"Items\":{}}", "$.Items[*].ImagePath"));
        Assert.Empty(SyncJsonPath.Values("{\"FloorplanData\":\"oops\"}", "$.FloorplanData|$.UnderlayPath"));
        Assert.Throws<FormatException>(() => SyncJsonPath.Values("{}", "UnderlayPath"));
        Assert.Throws<FormatException>(() => SyncJsonPath.Values("{}", "$.Items..ImagePath"));
    }

    [Theory]
    [InlineData("Sites", "Sites/{SiteName}_{State}[_{hex8}]")]
    [InlineData("Units", "Units/{SiteID}_{SerialNumber}[_{hex8}]")]
    public void The_photo_rules_take_the_old_names_and_the_new_ones(string table, string rule)
    {
        Assert.Equal(rule, SyncSchema.Find(table)!.Column("Photopath")!.Rule);
        // The editors name a new photo "<name>_<state>_<8 hex>" / "<site id>_<serial>_<8 hex>" (WP-04); old files keep their names.
        var pattern = new Regex("^" + Regex.Escape(rule[(rule.IndexOf('/') + 1)..])
            .Replace(@"\[_\{hex8}]", "(_[0-9a-f]{8})?").Replace(@"\{SiteName}", "Clinic").Replace(@"\{State}", "AK")
            .Replace(@"\{SiteID}", "7").Replace(@"\{SerialNumber}", "SN-1") + "$");
        var old = table == "Sites" ? "Clinic_AK" : "7_SN-1";
        Assert.Matches(pattern, old);
        Assert.Matches(pattern, old + "_" + Guid.NewGuid().ToString("N")[..8]);
        Assert.DoesNotMatch(pattern, old + "_xyz");
    }

    private static FloorplanModel Plan()
    {
        var plan = new FloorplanModel { UnderlayPath = "Shielding/underlay.png" };
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = "Shielding/a.png" });
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Text });
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = "Shielding/b.png" });
        return plan;
    }
}
