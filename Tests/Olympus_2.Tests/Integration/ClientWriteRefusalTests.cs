using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A signed-in Client account can't change data through the data classes, whatever the screen allows
/// (<see cref="ClientAccess.EnsureCanEdit"/>). Each operation is run as a Client and must throw
/// <see cref="UnauthorizedAccessException"/> and leave the stored rows as they were. (OLY-78 audit H1.)
/// </summary>
public class ClientWriteRefusalTests
{
    private sealed record Fixture(int SiteId, int UnitId, int DesignId, int ReportId, int SessionId);

    private static Fixture Seed(TestDatabase db)
    {
        // Set-up runs signed out, which may write.
        var (site, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0]
        });
        var reportId = DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-1" });
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 1, 10), status: TestSession.Draft);
        return new Fixture(site.SiteID.Value, unit.id!.Value, designId, reportId, session.Id!.Value);
    }

    /// <summary>One write per guarded data-class method. Every one calls <c>EnsureCanEdit</c> first.</summary>
    private static Dictionary<string, Action> Writes(Fixture f)
    {
        return new Dictionary<string, Action>
        {
            ["EquipmentManager.AddSite"] = () => EquipmentManager.AddSite(new Sites
            {
                Name = "Client Site", FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "CS"
            }),
            ["EquipmentManager.EditSite"] = () => EquipmentManager.EditSite(new Sites { SiteID = f.SiteId, Name = "Renamed by client" }),
            ["EquipmentManager.DeleteSite"] = () => EquipmentManager.DeleteSite(f.SiteId),
            ["EquipmentManager.AddUnit"] = () => EquipmentManager.AddUnit(new Units
            {
                SiteID = f.SiteId, Modality = Modalities.XRayRoom, Make = "GE", Model = "XR", SerialNumber = "SN-CLIENT"
            }),
            ["EquipmentManager.EditUnit"] = () => EquipmentManager.EditUnit(new Units { id = f.UnitId, SiteID = f.SiteId, Make = "Renamed by client" }),
            ["EquipmentManager.DeleteUnit"] = () => EquipmentManager.DeleteUnit(f.UnitId),
            ["ShieldingManager.AddDesign"] = () => ShieldingManager.AddDesign(new ShieldingDesign { UnitID = f.UnitId, Name = "Client design" }),
            ["ShieldingManager.UpdateDesign"] = () => ShieldingManager.UpdateDesign(new ShieldingDesign { DesignID = f.DesignId, UnitID = f.UnitId, Name = "Renamed by client" }),
            ["ShieldingManager.DeleteDesign"] = () => ShieldingManager.DeleteDesign(f.DesignId),
            ["ShieldingManager.RecalculateLeadEquivalents"] = () => ShieldingManager.RecalculateLeadEquivalents(f.DesignId),
            ["ShieldingManager.NewRevision"] = () => ShieldingManager.NewRevision(f.DesignId),
            ["ShieldingManager.ReturnToDraft"] = () => ShieldingManager.ReturnToDraft(f.DesignId, "Client reason"),
            ["ShieldingManager.ArchiveDesign"] = () => ShieldingManager.ArchiveDesign(f.DesignId),
            ["ShieldingManager.DuplicateDesign"] = () => ShieldingManager.DuplicateDesign(f.DesignId, f.UnitId, null, new DuplicateDesignOptions()),
            ["DoseReports.Save"] = () => DoseReports.Save(new DoseReport { SiteId = f.SiteId, PatientMrn = "MRN-CLIENT" }),
            ["DoseReports.Delete"] = () => DoseReports.Delete(f.ReportId),
            ["TestManager.SaveSession"] = () => TestManager.SaveSession(new TestSession { UnitId = f.UnitId, UnitType = Modalities.XRayRoom }),
            ["TestManager.Sign"] = () => TestManager.Sign(f.SessionId, "Client Clara", "MS"),
            ["TestManager.DeleteSession"] = () => TestManager.DeleteSession(f.SessionId)
        };
    }

    public static TheoryData<string> WriteNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Writes(new Fixture(0, 0, 0, 0, 0)).Keys) data.Add(name);
        return data;
    }

    private static User Client() => new() { UserId = 99, Username = "client.write", FirstName = "Clara", AccessLevel = AccessLevels.Client };

    [Theory]
    [MemberData(nameof(WriteNames))]
    public void A_client_cannot_write_and_the_rows_stay_as_they_were(string write)
    {
        using var db = TestDatabase.Create();
        var seed = Seed(db);
        var siteCount = EquipmentManager.GetSites().Count;
        var unitCount = EquipmentManager.GetUnits().Count;

        GlobalConfig.currentUser = Client();
        try
        {
            Assert.Throws<UnauthorizedAccessException>(Writes(seed)[write]);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal(siteCount, EquipmentManager.GetSites().Count);
        Assert.Equal(unitCount, EquipmentManager.GetUnits().Count);
        Assert.Equal("Test Hospital", EquipmentManager.GetSite(seed.SiteId)!.Name);
        Assert.Equal("Siemens", EquipmentManager.GetUnit(seed.UnitId)!.Make);
        Assert.Equal("Room", ShieldingManager.GetDesign(seed.DesignId)!.Name);
        Assert.Single(ShieldingManager.GetDesignsForUnit(seed.UnitId));
        Assert.NotNull(DoseReports.Get(seed.ReportId));
        Assert.Single(DoseReports.ForSites(null));
        var session = TestManager.GetSession(seed.SessionId);
        Assert.NotNull(session);
        Assert.Equal(TestSession.Draft, session!.Status);
        Assert.Single(TestManager.GetSessions(seed.UnitId));
    }

    [Theory]
    [InlineData(AccessLevels.Administrator)]
    [InlineData(AccessLevels.Physicist)]
    public void Administrators_and_physicists_are_not_refused(int level)
    {
        using var db = TestDatabase.Create();
        var seed = Seed(db);

        GlobalConfig.currentUser = new User { UserId = 98, Username = "staff", FirstName = "Sam", AccessLevel = level };
        try
        {
            EquipmentManager.EditSite(new Sites
            {
                SiteID = seed.SiteId, Name = "Test Hospital", FacilityName = "Test Health", AddressLine1 = "2 Main St", City = "Anchorage",
                State = "Alaska", ZIP = "99501", Shortcode = "TH"
            });
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.Equal("2 Main St", EquipmentManager.GetSite(seed.SiteId)!.AddressLine1);
    }
}
