using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A client account sees only Approved shielding designs (WP-15, M04-2, decision N3), the way it sees only Complete test
/// sessions: the manager filters, so the Client Report Viewer's Shielding Designs tab never lists or prints a Draft.
/// Administrators, physicists and nobody signed in see every design.
/// </summary>
public class ClientApprovedDesignsTests
{
    private static User Account(int level) => new() { UserId = 77, Username = "acct", FirstName = "A", AccessLevel = level };

    private static int Add(int unitId, string status, string name) =>
        ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = name, Revision = 1, Status = status, DesignType = ShieldingOptions.DesignTypes[0]
        });

    private sealed record Seed(Sites Site, Units Unit, int Draft, int Review, int Approved, int Archived);

    private static Seed SeedDesigns(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        return new Seed(site, unit, Add(unitId, "Draft", "D"), Add(unitId, "In Review", "R"), Add(unitId, "Approved", "A"), Add(unitId, "Archived", "X"));
    }

    [Fact]
    public void A_client_lists_and_counts_only_approved_designs_and_cannot_open_the_others()
    {
        using var db = TestDatabase.Create();
        var s = SeedDesigns(db);
        GlobalConfig.currentUser = Account(AccessLevels.Client);
        try
        {
            Assert.Equal(new[] { s.Approved }, ShieldingManager.GetDesignsForUnit(s.Unit.id).Select(d => d.DesignID!.Value));
            Assert.Equal(1, ShieldingManager.GetDesignCountsByUnit()[s.Unit.id!.Value]);
            Assert.NotNull(ShieldingManager.GetDesign(s.Approved));
            Assert.Null(ShieldingManager.GetDesign(s.Draft));
            Assert.Null(ShieldingManager.GetDesign(s.Review));
            Assert.Null(ShieldingManager.GetDesign(s.Archived));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(AccessLevels.Administrator)]
    [InlineData(AccessLevels.Physicist)]
    [InlineData(-1)]   // nobody signed in
    public void Administrators_physicists_and_nobody_see_every_design(int level)
    {
        using var db = TestDatabase.Create();
        var s = SeedDesigns(db);
        GlobalConfig.currentUser = level < 0 ? null : Account(level);
        try
        {
            Assert.Equal(4, ShieldingManager.GetDesignsForUnit(s.Unit.id).Count);
            Assert.Equal(4, ShieldingManager.GetDesignCountsByUnit()[s.Unit.id!.Value]);
            Assert.NotNull(ShieldingManager.GetDesign(s.Draft));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void The_report_service_refuses_a_draft_for_a_client_with_a_plain_message()
    {
        using var db = TestDatabase.Create();
        var s = SeedDesigns(db);
        var draft = ShieldingManager.GetDesign(s.Draft)!;   // read signed out
        GlobalConfig.currentUser = Account(AccessLevels.Client);
        try
        {
            var refused = Assert.Throws<InvalidOperationException>(() => ShieldingReportService.CreateData(s.Site, s.Unit, draft));
            Assert.Equal(ShieldingManager.NotAvailableToClientMessage, refused.Message);
            Assert.Equal(ShieldingManager.NotAvailableToClientMessage, UserMessages.For(refused, "fallback"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Theory]
    [InlineData(AccessLevels.Administrator)]
    [InlineData(AccessLevels.Physicist)]
    public void The_report_service_still_prepares_a_draft_for_a_physicist_or_administrator(int level)
    {
        using var db = TestDatabase.Create();
        var s = SeedDesigns(db);
        var draft = ShieldingManager.GetDesign(s.Draft)!;
        GlobalConfig.currentUser = Account(level);
        try
        {
            Assert.NotNull(ShieldingReportService.CreateData(s.Site, s.Unit, draft));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_can_prepare_the_report_of_an_approved_design()
    {
        using var db = TestDatabase.Create();
        var s = SeedDesigns(db);
        GlobalConfig.currentUser = Account(AccessLevels.Client);
        try
        {
            Assert.NotNull(ShieldingReportService.CreateData(s.Site, s.Unit, ShieldingManager.GetDesign(s.Approved)!));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
