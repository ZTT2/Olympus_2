using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Import;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Import Accounts… (ADM.12) and the shared CSV import parts it uses (shared block #17).</summary>
public class AccountImportTests
{
    private static readonly Sites North = new() { SiteID = 1, Name = "North Clinic" };
    private static readonly Sites Lake = new() { SiteID = 2, Name = "Lakeshore Hospital" };

    private static AccountImportPlan PlanOf(string csv, params string[] existing)
    {
        var table = CsvReader.Read(csv);
        return AccountImport.Plan(table, AccountImport.GuessMapping(table.Headers), AccessLevels.Client, existing, new[] { North, Lake });
    }

    [Fact]
    public void The_shared_mapping_guesses_by_header_and_finds_a_field_chosen_twice()
    {
        Assert.Equal("emailaddress", CsvMapping.Key(" E-mail Address "));
        var mapping = AccountImport.GuessMapping(new[] { "First Name", "Surname", "E-mail", "Email", "Notes" });
        Assert.Equal(new[]
        {
            AccountImportField.FirstName, AccountImportField.LastName, AccountImportField.Email, AccountImportField.Ignore, AccountImportField.Ignore
        }, mapping);
        Assert.Equal("Email is chosen for more than one column.",
            AccountImport.MappingProblem(new[] { AccountImportField.FirstName, AccountImportField.Email, AccountImportField.Email }));
        Assert.Equal("Choose the column with the first or last name.", AccountImport.MappingProblem(new[] { AccountImportField.Email }));
        Assert.Equal(["Room: (none) to 6"], new ChangeList().Text("Room", null, "6").Text("Make", "GE", " ge ").Items);
    }

    [Fact]
    public void Rows_are_checked_before_anything_is_saved()
    {
        var plan = PlanOf("""
                          First name,Last name,Email,Sites,Access level,Daily QC
                          Jane,Lee,jlee@north.org,North Clinic; Lakeshore Hospital,,yes
                          Sam,Ortiz,,Nowhere,,
                          Ann,Kim,admin@x.org,,,
                          Bo,Ray,b@x.org,,Administrator,
                          Cy,Day,jlee@other.org,,,
                          Di,Fox,d@x.org,North Clinic,Physicist,yes
                          """, "Admin");

        var jane = plan.Rows[0];
        Assert.False(jane.IsSkipped);
        Assert.Equal("jlee", jane.User.Username);
        Assert.Equal([1, 2], jane.SiteIds);
        Assert.True(jane.User.CanEnterDailyQc);
        Assert.True(jane.User.PasswordResetRequired);
        Assert.Equal("Client · North Clinic, Lakeshore Hospital · Daily QC", jane.DetailText);

        Assert.Contains("There is no site \"Nowhere\".", plan.Rows[1].ProblemsText);
        Assert.Equal("sortiz", plan.Rows[1].User.Username);                             // made from the name
        Assert.Contains("already has an account", plan.Rows[2].ProblemsText);           // "admin" matches Admin
        Assert.Contains("Administrator accounts are not imported", plan.Rows[3].ProblemsText);
        Assert.Contains("also on row 2", plan.Rows[4].ProblemsText);                    // jlee twice in the file

        var di = plan.Rows[5];
        Assert.False(di.IsSkipped);
        Assert.Equal(AccessLevels.Physicist, di.User.AccessLevel);
        Assert.Empty(di.SiteIds);
        Assert.False(di.User.CanEnterDailyQc);
        Assert.True(di.HasNotes);
        Assert.Equal("2 accounts to create · 4 rows skipped", plan.Summary);
    }

    [Fact]
    public void Import_creates_the_accounts_with_sites_and_a_password_to_change()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            EquipmentManager.AddSite(new Sites { Name = "North Clinic", FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "N" });
            var sites = EquipmentManager.GetSites();
            var table = CsvReader.Read("Name,Surname,Site\nJane,Lee,North Clinic\nSam,Ortiz,North Clinic\n");
            var mapping = new[] { AccountImportField.FirstName, AccountImportField.LastName, AccountImportField.Sites };
            var plan = AccountImport.Plan(table, mapping, AccessLevels.Client, UserManager.GetUsers().Select(u => u.Username!), sites);

            Assert.Equal(2, UserManager.ImportAccounts(plan.Ready).Count);
            var jane = UserManager.GetUsers().Single(u => u.Username == "jlee");
            Assert.Equal(AccessLevels.Client, jane.AccessLevel);
            Assert.True(jane.PasswordResetRequired);
            Assert.Equal(sites.Select(s => s.SiteID!.Value).ToHashSet(), ClientAccess.GetSiteIds(jane.UserId));

            // a username taken meanwhile: nothing is created
            var again = AccountImport.Plan(CsvReader.Read("First,Last,Username\nA,B,newone\nC,D,newtwo\n"),
                new[] { AccountImportField.FirstName, AccountImportField.LastName, AccountImportField.Username }, AccessLevels.Client,
                Array.Empty<string>(), sites);
            UserManager.AddUser(new User { Username = "newtwo", FirstName = "X", AccessLevel = AccessLevels.Client }, "pass-1234");
            Assert.Throws<InvalidOperationException>(() => UserManager.ImportAccounts(again.Ready));
            Assert.DoesNotContain(UserManager.GetUsers(), u => u.Username == "newone");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Import_gives_each_account_its_own_temporary_password()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var table = CsvReader.Read("First,Last,Username,Active until\nJane,Lee,jlee,2030-06-30\nSam,Ortiz,sortiz,\n");
            var mapping = new[] { AccountImportField.FirstName, AccountImportField.LastName, AccountImportField.Username, AccountImportField.ActiveUntil };
            var plan = AccountImport.Plan(table, mapping, AccessLevels.Physicist, UserManager.GetUsers().Select(u => u.Username!), Array.Empty<Sites>());

            var created = UserManager.ImportAccounts(plan.Ready);
            Assert.Equal(new[] { "jlee", "sortiz" }, created.Select(a => a.Username));
            Assert.NotEqual(created[0].TemporaryPassword, created[1].TemporaryPassword);
            Assert.All(created, a => Assert.Null(UserManager.PasswordProblem(a.TemporaryPassword)));
            Assert.All(created, a => Assert.True(a.TemporaryPassword.Length >= 12));

            // each password opens its own account only, and must be changed at first sign-in
            Assert.NotNull(UserManager.Authenticate("jlee", created[0].TemporaryPassword, recordSignIn: false));
            Assert.Null(UserManager.Authenticate("sortiz", created[0].TemporaryPassword, recordSignIn: false));
            Assert.NotNull(UserManager.Authenticate("sortiz", created[1].TemporaryPassword, recordSignIn: false));
            Assert.Equal(SignInResult.PasswordChangeRequired, UserAuthentication.CheckPassword("jlee", created[0].TemporaryPassword, out _));

            // the audit row says the account was imported, and until when it may sign in
            var jane = UserManager.GetUsers().Single(u => u.Username == "jlee");
            var row = Assert.Single(AuditTrail.For("User", jane.UserId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                e => e.Action == AuditTrail.Created);
            Assert.Contains("active until 2030-06-30", row.NewValue, StringComparison.Ordinal);
            Assert.EndsWith(", imported", row.NewValue, StringComparison.Ordinal);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_dialog_goes_from_columns_to_preview_and_shows_each_temporary_password_once()
    {
        var table = CsvReader.Read("First name,Last name,Role\nJane,Lee,Technologist\n");
        IReadOnlyList<AccountImportRow>? imported = null;
        var vm = new ImportAccountsViewModel(new DialogManager(), "staff.csv", table,
            () => (Array.Empty<string>(), new[] { North }),
            rows =>
            {
                imported = rows;
                return rows.Select(r => new ImportedAccount(r.User.Username!, "Abc234def567")).ToList();
            });

        Assert.Equal(new[] { AccountImportField.FirstName, AccountImportField.LastName, AccountImportField.JobTitle }, vm.Mapping);
        Assert.Equal("Client", vm.DefaultLevel);
        vm.NextCommand.Execute(null);
        Assert.True(vm.IsPreview);
        Assert.Equal("Create", vm.Rows[0].ActionText);

        vm.NextCommand.Execute(null);
        Assert.Equal(1, vm.Created);
        Assert.Equal("Technologist", imported![0].User.Role);
        Assert.True(vm.IsDone);
        Assert.False(vm.IsPreviewStep);
        Assert.Equal("Done", vm.PrimaryText);
        Assert.Equal("jlee, Abc234def567", vm.PasswordsText);
    }
}
