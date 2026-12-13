using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Invite a Client… (ADM.11): the four steps, the account made and its welcome sheet.</summary>
public class InviteClientTests
{
    private static readonly Sites North = new() { SiteID = 1, Name = "North Clinic" };
    private static readonly Sites Lake = new() { SiteID = 2, Name = "Lakeshore Hospital" };
    private static readonly User Physicist = new() { UserId = 5, Username = "achen", FirstName = "Ann", LastName = "Chen", EMail = "ann@practice.org", AccessLevel = AccessLevels.Physicist };

    private static InviteClientViewModel Wizard(List<AccountImportRow> made) =>
        new(new DialogManager(), ["admin", "jlee"], [North, Lake], [Physicist], row =>
        {
            made.Add(row);
            return new ImportedAccount(row.User.Username!, "Tmp9pass4xyz");
        });

    [Fact]
    public void The_username_is_suggested_until_it_is_typed_and_a_taken_one_is_refused()
    {
        var vm = Wizard([]);
        vm.FirstName = "Jo";
        vm.LastName = "Lee";
        Assert.Equal("jlee", vm.Username);
        vm.NextCommand.Execute(null);
        Assert.Contains("taken", vm.ValidationMessage);
        Assert.True(vm.IsPerson);

        vm.Email = "jo.lee2@north.org";
        Assert.Equal("jolee2", vm.Username);
        vm.Username = "jo-north";
        vm.LastName = "Leigh";
        Assert.Equal("jo-north", vm.Username);   // typed: no longer suggested
        vm.NextCommand.Execute(null);
        Assert.True(vm.IsSites);
    }

    [Fact]
    public void Sites_need_one_ticked_then_Create_makes_a_client_account_and_the_welcome_sheet()
    {
        var made = new List<AccountImportRow>();
        var vm = Wizard(made);
        vm.FirstName = "Jo";
        vm.LastName = "Leigh";
        vm.NextCommand.Execute(null);
        vm.NextCommand.Execute(null);
        Assert.Equal("Tick at least one site.", vm.ValidationMessage);
        vm.Sites[1].IsChosen = true;
        vm.NextCommand.Execute(null);
        Assert.True(vm.IsAccess);
        Assert.Equal("Create Account", vm.PrimaryText);
        vm.CanEnterDailyQc = true;
        vm.NextCommand.Execute(null);

        var row = Assert.Single(made);
        Assert.Equal(AccessLevels.Client, row.User.AccessLevel);
        Assert.True(row.User.CanEnterDailyQc);
        Assert.Equal([2], row.SiteIds);
        Assert.True(vm.IsWelcome);
        Assert.False(vm.CanGoBack);
        Assert.Contains("Tmp9pass4xyz", vm.WelcomeText);
        Assert.Contains("Lakeshore Hospital", vm.WelcomeText);
        Assert.Contains("Daily QC", vm.WelcomeText);
        Assert.Contains("Ann Chen", vm.WelcomeText);
    }

    [Fact]
    public void The_welcome_sheet_has_no_server_step_and_prints()
    {
        var data = new ClientWelcomeData("Jo Leigh", "jleigh", "Tmp9pass4xyz", ["North Clinic"], false,
            new WelcomeContact("Ann Chen", "ann@practice.org", null), "North Physics");
        var steps = ClientWelcomeSheet.Steps(data);
        // The temporary password is this computer's only, so the sheet never sends the client to the sync service's sign-in.
        Assert.DoesNotContain(steps, s => s.Contains("server", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Daily QC", ClientWelcomeSheet.Text(data));
        var pdf = ClientWelcomeSheet.GeneratePdf(data);
        Assert.True(pdf.Length > 1000);
        Assert.Equal("Welcome_jleigh_2026-12-12.pdf", ClientWelcomeSheet.FileName("jleigh", new DateTime(2026, 12, 12)));
    }

    [Fact]
    public void The_wizard_creates_a_real_client_account_that_must_change_its_password()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (site, _) = db.AddSiteAndUnit();
        try
        {
            var vm = InviteClientViewModel.Create(new DialogManager());
            vm.FirstName = "Jo";
            vm.LastName = "Leigh";
            vm.NextCommand.Execute(null);
            vm.Sites.Single(s => s.SiteId == site.SiteID).IsChosen = true;
            vm.NextCommand.Execute(null);
            vm.NextCommand.Execute(null);
            Assert.True(vm.IsWelcome, vm.ValidationMessage);

            var account = UserManager.GetUsers().Single(u => u.Username == "jleigh");
            Assert.Equal(AccessLevels.Client, account.AccessLevel);
            Assert.True(account.PasswordResetRequired);
            Assert.Equal([site.SiteID!.Value], ClientAccess.GetSiteIds(account.UserId!.Value));
            Assert.DoesNotContain(vm.WelcomeText, "server", StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Create_audits_invited()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (site, _) = db.AddSiteAndUnit();
        try
        {
            var vm = InviteClientViewModel.Create(new DialogManager());
            vm.FirstName = "Jo";
            vm.LastName = "Leigh";
            vm.NextCommand.Execute(null);
            vm.Sites.Single(s => s.SiteId == site.SiteID).IsChosen = true;
            vm.NextCommand.Execute(null);
            vm.NextCommand.Execute(null);
            var id = UserManager.GetUsers().Single(u => u.Username == "jleigh").UserId!.Value;
            var audit = Olympus_2.Tests.Suites.SuiteTestHelpers.Text(db, $"SELECT NewValue FROM AuditLog WHERE Entity = 'User' AND EntityID = '{id}' AND Action = 'Created'");
            Assert.EndsWith(", invited", audit);
            Assert.DoesNotContain("imported", audit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
