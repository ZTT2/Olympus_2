using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Real SQLite databases (one fresh file per test) through the app's data managers.</summary>
public class EquipmentManagerTests
{
    [Fact]
    public void Sites_can_be_added_edited_and_deleted()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();

        Assert.Equal("Test Health", site.FacilityName);
        Assert.Equal("Anchorage", site.City);

        site.City = "Fairbanks";
        site.Owner = "Radiology Group";
        EquipmentManager.EditSite(site);
        var edited = EquipmentManager.GetSites().Single(s => s.SiteID == site.SiteID);
        Assert.Equal("Fairbanks", edited.City);
        Assert.Equal("Radiology Group", edited.Owner);

        Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteSite(site.SiteID));   // refused while it has a unit
        EquipmentManager.DeleteUnit(unit.id);
        EquipmentManager.DeleteSite(site.SiteID);
        Assert.DoesNotContain(EquipmentManager.GetSites(), s => s.SiteID == site.SiteID);
    }

    [Fact]
    public void Duplicate_site_names_and_serial_numbers_are_ignored()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit("Dup Site", "SN-DUP");

        EquipmentManager.AddSite(new Sites { Name = "Dup Site", FacilityName = "X", AddressLine1 = "x", City = "x", State = "x", ZIP = "x", Shortcode = "x" });
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = "CT", Make = "X", Model = "Y", SerialNumber = "SN-DUP" });

        Assert.Single(EquipmentManager.GetSites(), s => s.Name == "Dup Site");
        Assert.Single(EquipmentManager.GetUnits(), u => u.SerialNumber == "SN-DUP");
        Assert.Equal(unit.Make, EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-DUP").Make);
    }

    [Fact]
    public void A_unit_edit_that_changes_the_serial_number_to_another_units_is_refused_and_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Serial Site", "SN-ONE");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-TWO" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-TWO");

        second.SerialNumber = "SN-ONE";
        second.Room = "9";
        Assert.False(EquipmentManager.EditUnit(second));

        var stored = EquipmentManager.GetUnit(second.id!.Value)!;
        Assert.Equal("SN-TWO", stored.SerialNumber);
        Assert.NotEqual("9", stored.Room);   // the whole edit was refused, not just the serial number
    }

    [Fact]
    public void A_unit_that_already_shares_a_serial_number_stays_editable()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Shared Site", "SN-ONE");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-TWO" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-TWO");
        DeleteChecks.Run(db, $"UPDATE Units SET SerialNumber = 'SN-ONE' WHERE ID = {second.id}");   // older data: two units, one serial

        var shared = EquipmentManager.GetUnit(second.id!.Value)!;
        shared.Room = "9";
        Assert.True(EquipmentManager.EditUnit(shared));
        Assert.Equal("9", EquipmentManager.GetUnit(second.id.Value)!.Room);

        var other = EquipmentManager.GetUnit(first.id!.Value)!;
        other.Notes = "Checked";
        Assert.True(EquipmentManager.EditUnit(other));
        Assert.Equal("Checked", EquipmentManager.GetUnit(first.id.Value)!.Notes);

        shared.SerialNumber = "SN-NEW";   // moving off the shared serial to a free one is allowed
        Assert.True(EquipmentManager.EditUnit(shared));
        Assert.Equal("SN-NEW", EquipmentManager.GetUnit(second.id.Value)!.SerialNumber);
    }

    [Fact]
    public void A_site_edit_that_changes_the_name_to_another_sites_is_refused_and_changes_nothing()
    {
        using var db = TestDatabase.Create();
        var (first, _) = db.AddSiteAndUnit("Site One", "SN-1");
        var (second, _) = db.AddSiteAndUnit("Site Two", "SN-2");

        second.Name = "Site One";
        second.City = "Juneau";
        Assert.False(EquipmentManager.EditSite(second));

        var stored = EquipmentManager.GetSite(second.SiteID!.Value)!;
        Assert.Equal("Site Two", stored.Name);
        Assert.Equal("Anchorage", stored.City);
        Assert.Equal("Site One", EquipmentManager.GetSite(first.SiteID!.Value)!.Name);

        // The name is compared as AddSite compares it: letter for letter.
        second.Name = "site one";
        Assert.True(EquipmentManager.EditSite(second));
        Assert.Equal("site one", EquipmentManager.GetSite(second.SiteID.Value)!.Name);
        Assert.True(EquipmentManager.AddSite(new Sites { Name = "SITE ONE", FacilityName = "X", AddressLine1 = "x", City = "x", State = "x", ZIP = "x", Shortcode = "x" }));
    }

    [Fact]
    public void A_site_that_already_shares_a_name_stays_editable()
    {
        using var db = TestDatabase.Create();
        var (first, _) = db.AddSiteAndUnit("Site One", "SN-1");
        var (second, _) = db.AddSiteAndUnit("Site Two", "SN-2");
        DeleteChecks.Run(db, $"UPDATE Sites SET SiteName = 'Site One' WHERE ID = {second.SiteID}");   // older data: two sites, one name

        var shared = EquipmentManager.GetSite(second.SiteID!.Value)!;
        shared.City = "Juneau";
        Assert.True(EquipmentManager.EditSite(shared));
        Assert.Equal("Juneau", EquipmentManager.GetSite(second.SiteID.Value)!.City);

        var other = EquipmentManager.GetSite(first.SiteID!.Value)!;
        other.City = "Nome";
        Assert.True(EquipmentManager.EditSite(other));
        Assert.Equal("Nome", EquipmentManager.GetSite(first.SiteID.Value)!.City);
    }

    /// <summary>Older databases have no NOT NULL on these columns; the current schema does, so the test removes it.</summary>
    private static void AllowNulls(TestDatabase db)
    {
        DeleteChecks.Run(db, """
            PRAGMA writable_schema = ON;
            UPDATE sqlite_master SET sql = replace(sql, 'SerialNumber  TEXT NOT NULL', 'SerialNumber  TEXT') WHERE type = 'table' AND name = 'Units';
            UPDATE sqlite_master SET sql = replace(sql, 'SiteName  TEXT NOT NULL', 'SiteName  TEXT') WHERE type = 'table' AND name = 'Sites';
            PRAGMA writable_schema = OFF;
            """);
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void A_unit_with_no_stored_serial_number_cannot_be_given_another_units_and_can_be_given_a_free_one()
    {
        using var db = TestDatabase.Create();
        var (site, first) = db.AddSiteAndUnit("Null Site", "SN-ONE");
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-TWO" });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-TWO");
        AllowNulls(db);
        DeleteChecks.Run(db, $"UPDATE Units SET SerialNumber = NULL WHERE ID = {second.id}");

        var edit = EquipmentManager.GetUnit(second.id!.Value)!;
        edit.SerialNumber = first.SerialNumber;
        Assert.False(EquipmentManager.EditUnit(edit));
        Assert.Null(EquipmentManager.GetUnit(second.id.Value)!.SerialNumber);

        edit.SerialNumber = "SN-FREE";
        Assert.True(EquipmentManager.EditUnit(edit));
        Assert.Equal("SN-FREE", EquipmentManager.GetUnit(second.id.Value)!.SerialNumber);
    }

    [Fact]
    public void A_site_with_no_stored_name_cannot_be_given_another_sites_and_can_be_given_a_free_one()
    {
        using var db = TestDatabase.Create();
        var (first, _) = db.AddSiteAndUnit("Site One", "SN-1");
        var (second, _) = db.AddSiteAndUnit("Site Two", "SN-2");
        AllowNulls(db);
        DeleteChecks.Run(db, $"UPDATE Sites SET SiteName = NULL WHERE ID = {second.SiteID}");

        var edit = EquipmentManager.GetSite(second.SiteID!.Value)!;
        edit.Name = first.Name;
        Assert.False(EquipmentManager.EditSite(edit));
        Assert.Null(EquipmentManager.GetSite(second.SiteID.Value)!.Name);

        edit.Name = "Site Free";
        Assert.True(EquipmentManager.EditSite(edit));
        Assert.Equal("Site Free", EquipmentManager.GetSite(second.SiteID.Value)!.Name);
    }

    [Fact]
    public void Units_can_be_added_edited_and_deleted()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();

        Assert.Equal(site.SiteID, unit.SiteID);
        Assert.Equal(Modalities.XRayRoom, unit.Modality);
        Assert.Equal("3", unit.Room);

        unit.Room = "7B";
        unit.Notes = "Moved";
        EquipmentManager.EditUnit(unit);
        var edited = EquipmentManager.GetUnits().Single(u => u.id == unit.id);
        Assert.Equal("7B", edited.Room);
        Assert.Equal("Moved", edited.Notes);

        EquipmentManager.DeleteUnit(unit.id);
        Assert.DoesNotContain(EquipmentManager.GetUnits(), u => u.id == unit.id);
    }

    [Fact]
    public void Creating_tables_twice_is_harmless()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        EquipmentManager.createTables();
        ShieldingManager.CreateTables();
        Assert.Single(EquipmentManager.GetSites());
    }
}

public class UserAuthenticationTests
{
    [Fact]
    public void A_fresh_database_has_the_default_administrator_who_must_choose_a_new_password()
    {
        using var db = TestDatabase.Create();
        UserAuthentication.Logout();

        // The password is right, but nobody is signed in until a new one is chosen.
        Assert.Equal(SignInResult.PasswordChangeRequired, UserAuthentication.SignIn("Admin", "Admin", out var account));
        Assert.False(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
        Assert.Null(GlobalConfig.currentUser);
        Assert.NotNull(account);
        Assert.Equal("Admin", account!.Username);
        Assert.Equal("System", account.FirstName);
        Assert.Equal(0, account.AccessLevel);
        Assert.True(account.IsAdministrator);
        Assert.True(account.PasswordResetRequired);
        Assert.Null(account.LastLogin);             // not a completed sign-in yet

        // The seeded password is stored hashed.
        var stored = db.StoredPassword("Admin");
        Assert.True(PasswordHasher.IsHash(stored));
        Assert.DoesNotContain("Admin", stored!);

        var user = UserAuthentication.CompletePasswordChange(account, "Admin", "new-admin-pass");
        Assert.Same(user, GlobalConfig.currentUser);
        Assert.False(user.PasswordResetRequired);
        Assert.NotNull(user.LastLogin);             // sign-in time is recorded once it completes
        Assert.False(UserAuthentication.TryLogin("Admin", "Admin", "Local"));
        Assert.True(UserAuthentication.TryLogin("Admin", "new-admin-pass", "Local"));
    }

    [Fact]
    public void The_default_administrator_is_only_created_once()
    {
        using var db = TestDatabase.Create();
        EquipmentManager.createTables();
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Users WHERE Username = 'Admin'";
        Assert.Equal(1L, (long)cmd.ExecuteScalar()!);
    }

    [Theory]
    [InlineData("Admin", "wrong")]
    [InlineData("Nobody", "Admin")]
    [InlineData("", "")]
    public void Wrong_credentials_are_rejected(string user, string password)
    {
        using var db = TestDatabase.Create();
        Assert.False(UserAuthentication.TryLogin(user, password, "Local"));
    }

    [Fact]
    public void Plain_text_passwords_from_older_databases_are_hashed_and_still_work()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open())
        using (var cmd = c.CreateCommand())
        {
            // As written by builds before passwords were hashed.
            cmd.CommandText = """
                              INSERT INTO Users (FirstName, LastName, Username, Password, PasswordResetFlag, AccessLevel, Title, Role, Email)
                              VALUES ('Jane', 'Doe', 'jdoe', 's3cret', 0, 2, 'MS, DABR', 'Physicist', 'jane@example.com')
                              """;
            cmd.ExecuteNonQuery();
        }

        Assert.False(UserAuthentication.TryLogin("jdoe", "s3cret", "Local"));   // plain text is never compared
        EquipmentManager.createTables();                                  // start-up converts it
        var stored = db.StoredPassword("jdoe");
        Assert.True(PasswordHasher.IsHash(stored));
        Assert.Equal(0, UserManager.UpgradeStoredPasswords());            // and only once

        Assert.True(UserAuthentication.TryLogin("jdoe", "s3cret", "Local"));
        var user = GlobalConfig.currentUser!;
        Assert.Equal("Jane", user.FirstName);
        Assert.Equal("Physicist", user.Role);
        Assert.Equal("jane@example.com", user.EMail);
        Assert.False(user.IsAdministrator);

        UserAuthentication.Logout();
        Assert.Null(GlobalConfig.currentUser);
    }
}

public class ShieldingManagerTests
{
    private static ShieldingDesign NewDesign(int unitId) => new()
    {
        UnitID = unitId,
        Name = "Rad Room 3",
        Revision = 2,
        DesignType = ShieldingOptions.DesignTypes[0],
        Status = "Draft",
        Designer = "Tester",
        WorkloadDistribution = "Rad Room (all barriers)",
        PatientsPerWeek = 125,
        WorkloadPerPatient = 2.5,
        BeamKvp = 100,
        TubeOutput = 0.05,
        Notes = "Notes here",
        FloorplanData = """{"Walls":[],"Zones":[],"Items":[]}""",
        Barriers =
        {
            new ShieldingBarrier
            {
                Name = "North", BarrierType = "Primary", Material = "Lead", Distance = 2.3, OccupancyFactor = 1,
                UseFactor = 0.25, DesignGoal = 0.02, Thickness = "1/16 in", Preshielding = "Custom (mm)",
                PreshieldingCustom = 0.4, RequiredThickness = 0.74, RequiredLeadEquivalent = 0.74, WallId = "w1"
            },
            new ShieldingBarrier
            {
                Name = "Door", BarrierType = "Secondary", Material = "Gypsum Wallboard", Distance = 3,
                OccupancyFactor = 0.125, DesignGoal = 0.1, SecondaryKerma = "Side-scatter", Notes = "Solid core"
            }
        }
    };

    [Fact]
    public void Designs_round_trip_with_all_fields_and_barriers()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();

        var id = ShieldingManager.AddDesign(NewDesign(unit.id!.Value));
        var d = ShieldingManager.GetDesign(id)!;

        Assert.Equal("Rad Room 3", d.Name);
        Assert.Equal(2, d.Revision);
        Assert.Equal(100, d.BeamKvp);
        Assert.Equal(0.05, d.TubeOutput);
        Assert.Equal(312.5, d.TotalWorkload);
        Assert.NotNull(d.CreatedDate);
        Assert.Contains("Walls", d.FloorplanData);
        Assert.Equal(2, d.Barriers.Count);

        var north = d.Barriers.Single(b => b.Name == "North");
        Assert.Equal("Primary", north.BarrierType);
        Assert.Equal("Lead", north.Material);
        Assert.Equal(2.3, north.Distance);
        Assert.Equal(0.25, north.UseFactor);
        Assert.Equal("1/16 in", north.Thickness);
        Assert.Equal("Custom (mm)", north.Preshielding);
        Assert.Equal(0.4, north.PreshieldingCustom);
        Assert.Equal(0.74, north.RequiredThickness);
        Assert.Equal("w1", north.WallId);
        var door = d.Barriers.Single(b => b.Name == "Door");
        Assert.Equal("Side-scatter", door.SecondaryKerma);
        Assert.Equal("Solid core", door.Notes);
        Assert.Equal(0.125, door.OccupancyFactor);
    }

    [Fact]
    public void Updating_replaces_the_barrier_list()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var design = NewDesign(unit.id!.Value);
        ShieldingManager.AddDesign(design);

        design.Name = "Rad Room 3 (rev)";
        design.Status = "Approved";
        design.Barriers.RemoveAt(1);
        design.Barriers[0].Thickness = "2 mm";
        var beforeUpdate = DateTime.UtcNow;
        ShieldingManager.UpdateDesign(design);

        var d = ShieldingManager.GetDesign(design.DesignID)!;
        Assert.Equal("Rad Room 3 (rev)", d.Name);
        Assert.Equal("Approved", d.Status);
        Assert.Equal("2 mm", Assert.Single(d.Barriers).Thickness);
        Assert.True(d.ModifiedDate!.Value.ToUniversalTime() >= beforeUpdate, "the update must stamp ModifiedDate");
    }

    [Fact]
    public void Designs_are_listed_and_counted_per_unit_and_can_be_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unitA) = db.AddSiteAndUnit("Site A", "SN-A");

        var first = ShieldingManager.AddDesign(NewDesign(unitA.id!.Value));
        var second = ShieldingManager.AddDesign(NewDesign(unitA.id!.Value));
        Assert.Equal(2, ShieldingManager.GetDesignsForUnit(unitA.id).Count);
        Assert.Equal(2, ShieldingManager.GetDesignCountsByUnit()[unitA.id!.Value]);
        Assert.Empty(ShieldingManager.GetDesignsForUnit(999));
        Assert.Empty(ShieldingManager.GetDesignsForUnit(null));
        Assert.Equal(second, ShieldingManager.GetDesignsForUnit(unitA.id)[0].DesignID); // newest first
        Assert.Empty(ShieldingManager.GetDesignsForUnit(unitA.id)[0].Barriers);          // list view: no barriers

        ShieldingManager.DeleteDesign(first);
        Assert.Null(ShieldingManager.GetDesign(first));
        Assert.Single(ShieldingManager.GetDesignsForUnit(unitA.id));
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM ShieldingBarriers WHERE DesignID = {first}";
        Assert.Equal(0L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Deleting_a_design_removes_its_image_files()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var image = Path.Combine(GlobalConfig.assetPath_Shielding, $"plan_{Guid.NewGuid():N}.png");
        var item = Path.Combine(GlobalConfig.assetPath_Shielding, $"item_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(image, new byte[] { 1 });
        File.WriteAllBytes(item, new byte[] { 1 });

        var design = NewDesign(unit.id!.Value);
        design.FloorplanImagePath = GlobalConfig.ToStoredAssetPath(image);
        var plan = new FloorplanModel();
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = GlobalConfig.ToStoredAssetPath(item) });
        design.FloorplanData = plan.ToJson();
        var id = ShieldingManager.AddDesign(design);

        ShieldingManager.DeleteDesign(id);
        Assert.False(File.Exists(image));
        Assert.False(File.Exists(item));
    }

    [Fact]
    public void Old_databases_are_migrated_with_the_new_columns()
    {
        var path = Path.Combine(TestEnvironment.Root, $"legacy_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE ShieldingDesigns (ID INTEGER PRIMARY KEY AUTOINCREMENT, UnitID INTEGER NOT NULL, Name TEXT NOT NULL,
                                      Revision INTEGER, DesignType TEXT, Status TEXT, Designer TEXT, WorkloadDistribution TEXT,
                                      PatientsPerWeek REAL, WorkloadPerPatient REAL, Notes TEXT, CreatedDate TEXT, ModifiedDate TEXT);
                                  CREATE TABLE ShieldingBarriers (ID INTEGER PRIMARY KEY AUTOINCREMENT, DesignID INTEGER NOT NULL, Name TEXT NOT NULL,
                                      BarrierType TEXT, AdjacentArea TEXT, Material TEXT, Distance REAL, OccupancyFactor REAL, UseFactor REAL,
                                      DesignGoal REAL, Thickness TEXT, Notes TEXT);
                                  INSERT INTO ShieldingDesigns (UnitID, Name) VALUES (1, 'Legacy design');
                                  """;
                cmd.ExecuteNonQuery();
            }

            ShieldingManager.CreateTables();

            var columns = new List<string>();
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                foreach (var table in new[] { "ShieldingDesigns", "ShieldingBarriers" })
                {
                    using var cmd = c.CreateCommand();
                    cmd.CommandText = $"PRAGMA table_info({table})";
                    using var r = cmd.ExecuteReader();
                    while (r.Read()) columns.Add(r.GetString(1));
                }
            }

            foreach (var col in new[] { "FloorplanImagePath", "FloorplanData", "BeamKvp", "TubeOutput", "CalculationMethod",
                         "HeadProceduresPerWeek", "BodyProceduresPerWeek", "HeadDlp", "BodyDlp", "CtKvp", "CtContrastRepeatPercent", "NmHourlyCheck", "OutsideDesigner", "OutsideCompany", "OutsideReportReference", "SpecifiedThickness", "RequiredByDesigner", "WallId", "Preshielding",
                         "PreshieldingCustom", "SecondaryKerma", "RequiredThickness", "RequiredLeadEquivalent" })
                Assert.Contains(col, columns);

            var legacy = Assert.Single(ShieldingManager.GetDesignsForUnit(1));
            Assert.Equal("Legacy design", legacy.Name);
            Assert.Null(legacy.BeamKvp);
            Assert.Null(legacy.CalculationMethod);
            Assert.Equal(ShieldingOptions.MethodRadiographic, legacy.EffectiveCalculationMethod);
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
            SqliteConnection.ClearAllPools();
        }
    }
}
