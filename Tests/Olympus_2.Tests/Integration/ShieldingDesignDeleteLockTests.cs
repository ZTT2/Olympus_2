using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// An Approved or Archived design can't be deleted, alone or with its unit (D127); demonstration data removal still
/// removes its own approved designs.
/// </summary>
public class ShieldingDesignDeleteLockTests
{
    private static int AddDesign(int unitId, string status, string name = "Rad Room") =>
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = name, Revision = 1, Status = status, DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });

    [Theory]
    [InlineData("Approved", "approved")]
    [InlineData("Archived", "archived")]
    public void An_approved_or_archived_design_is_not_deleted(string status, string word)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, status);

        var refused = Assert.Throws<InvalidOperationException>(() => ShieldingManager.DeleteDesign(id));
        Assert.Contains($"is {word}", refused.Message);
        Assert.Contains("Return it to Draft first to delete it", refused.Message);
        Assert.NotNull(ShieldingManager.GetDesign(id));
    }

    [Fact]
    public void A_draft_design_still_deletes()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = AddDesign(unit.id!.Value, "Draft");
        ShieldingManager.DeleteDesign(id);
        Assert.Null(ShieldingManager.GetDesign(id));
    }

    [Fact]
    public void A_unit_with_an_approved_design_is_not_deleted_and_the_message_names_the_design()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        AddDesign(unit.id!.Value, "Draft", "Old Room");
        var id = AddDesign(unit.id!.Value, "Approved", "CT Room 120");

        var refused = Assert.Throws<InvalidOperationException>(() => EquipmentManager.DeleteUnit(unit.id));
        Assert.Contains("CT Room 120", refused.Message);
        Assert.Contains("Return it to Draft first", refused.Message);
        Assert.NotNull(EquipmentManager.GetUnit(unit.id!.Value));
        Assert.Equal(2, ShieldingManager.GetDesignsForUnit(unit.id).Count);

        ShieldingManager.ReturnToDraft(id, "Room decommissioned");
        EquipmentManager.DeleteUnit(unit.id);
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value));
    }

    [Fact]
    public void Removing_the_demonstration_data_still_removes_its_approved_designs()
    {
        TestEnvironment.UseInvariantNumbers();
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        List<Units> units;
        try
        {
            TestingTestData.AddSite(DemoDataService.MainSite);
            TestingTestData.AddSite(DemoDataService.SecondSite);
            DemoDataService.Add(new DateTime(2026, 11, 6), includeImages: false);
            units = EquipmentManager.GetUnits().Where(u => u.SerialNumber?.StartsWith(DemoDataService.SerialPrefix, StringComparison.OrdinalIgnoreCase) == true).ToList();
            Assert.Contains(units.SelectMany(u => ShieldingManager.GetDesignsForUnit(u.id)), d => d.Status == "Approved");

            DemoDataService.Remove();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.DoesNotContain(units, u => EquipmentManager.GetUnit(u.id!.Value) is not null);
    }
}
