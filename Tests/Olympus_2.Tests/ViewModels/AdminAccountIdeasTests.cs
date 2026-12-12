using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Suspended accounts (ADM.03), the sign-in history (ADM.09) and access end dates (ADM.10).</summary>
public class AdminAccountIdeasTests
{
    [Fact]
    public void A_suspended_account_cannot_sign_in_and_keeps_its_records()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var locum = AddAccount("locum", AccessLevels.Physicist);
            UserManager.SetPassword(locum.UserId, "test-pass");   // no forced change

            UserManager.SetSuspended(locum.UserId!.Value, true);
            UserManager.SetSuspended(locum.UserId!.Value, true);   // twice changes nothing
            Assert.True(UserManager.GetUser(locum.UserId)!.IsSuspended);
            Assert.Single(AuditTrail.For("User", locum.UserId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), e => e.Field == "Suspended");

            GlobalConfig.currentUser = null;
            Assert.Equal(SignInResult.Disabled, UserAuthentication.CheckPassword("locum", "test-pass", out _));
            Assert.Equal(SignInResult.Failed, UserAuthentication.CheckPassword("locum", "wrong", out _));   // a wrong password says nothing more

            SignInAsAdmin();
            UserManager.SetSuspended(locum.UserId!.Value, false);
            GlobalConfig.currentUser = null;
            Assert.Equal(SignInResult.Succeeded, UserAuthentication.CheckPassword("locum", "test-pass", out _));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void Nobody_suspends_themselves_or_the_last_administrator_who_can_sign_in()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var admin = GlobalConfig.currentUser!;
            var other = AddAccount("second", AccessLevels.Administrator);
            Assert.Equal(UserManager.SuspendOwnRefusal,
                Assert.Throws<InvalidOperationException>(() => UserManager.SetSuspended(admin.UserId!.Value, true)).Message);

            GlobalConfig.currentUser = other;   // the second administrator suspends the first: allowed, one is left
            UserManager.SetSuspended(admin.UserId!.Value, true);
            var physicist = AddAccount("phys", AccessLevels.Physicist);

            GlobalConfig.currentUser = null;   // (nobody signed in is allowed, as at start-up) the last one can't go
            Assert.Equal(UserManager.LastActiveAdministratorRefusal,
                Assert.Throws<InvalidOperationException>(() => UserManager.SetSuspended(other.UserId!.Value, true)).Message);
            other.ActiveUntil = DateTime.Today.AddDays(-1);
            Assert.Equal(UserManager.LastActiveAdministratorRefusal,
                Assert.Throws<InvalidOperationException>(() => UserManager.SaveAccount(other, null, Array.Empty<int>(), null, false)).Message);

            GlobalConfig.currentUser = physicist;
            Assert.Throws<UnauthorizedAccessException>(() => UserManager.SetSuspended(other.UserId!.Value, true));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void An_access_end_date_stops_sign_in_after_that_day()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var trainee = AddAccount("trainee", AccessLevels.Trainee);
            UserManager.SetPassword(trainee.UserId, "test-pass");
            trainee.ActiveUntil = DateTime.Today;
            UserManager.SaveAccount(trainee, null, Array.Empty<int>(), null, false);
            Assert.Equal(DateTime.Today, UserManager.GetUser(trainee.UserId)!.ActiveUntil);
            Assert.Contains(AuditTrail.For("User", trainee.UserId!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)), e => e.Field == "ActiveUntil");

            Assert.True(trainee.CanSignIn(DateTime.Today));
            Assert.False(trainee.CanSignIn(DateTime.Today.AddDays(1)));

            trainee.ActiveUntil = DateTime.Today.AddDays(-1);
            UserManager.SaveAccount(trainee, null, Array.Empty<int>(), null, false);
            GlobalConfig.currentUser = null;
            Assert.Equal(SignInResult.Disabled, UserAuthentication.CheckPassword("trainee", "test-pass", out _));

            // The account itself can't change it from Settings.
            SignInAsAdmin();
            var admin = GlobalConfig.currentUser!;
            admin.ActiveUntil = DateTime.Today.AddDays(30);
            Assert.Equal(UserManager.EndOwnRefusal,
                Assert.Throws<InvalidOperationException>(() => UserManager.SaveAccount(admin, null, Array.Empty<int>(), null, false)).Message);
            var self = UserManager.GetUser(trainee.UserId)!;
            GlobalConfig.currentUser = self;
            self.ActiveUntil = null;
            Assert.Throws<UnauthorizedAccessException>(() => UserManager.UpdateUser(self));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_accounts_table_shows_suspended_and_ending_accounts()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var gone = AddAccount("gone", AccessLevels.Physicist);
            UserManager.SetSuspended(gone.UserId!.Value, true);
            var soon = AddAccount("soon", AccessLevels.Physicist);
            soon.ActiveUntil = DateTime.Today.AddDays(3);
            UserManager.SaveAccount(soon, null, Array.Empty<int>(), null, false);

            var page = new AdminViewModel();
            var now = DateTime.Now;
            Assert.Equal("Suspended", page.StatesOf(page.Users.Single(u => u.Username == "gone"), now)[0].Text);
            var ending = page.StatesOf(page.Users.Single(u => u.Username == "soon"), now)[0];
            Assert.StartsWith("Access ends", ending.Text, StringComparison.Ordinal);
            Assert.True(ending.NeedsAttention);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void The_sign_in_history_lists_attempts_per_account()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            AddAccount("jlee", AccessLevels.Physicist);
        }
        finally { GlobalConfig.currentUser = null; }
        var now = DateTime.UtcNow;
        SignInHistory.TryRecord("jlee", SignInResult.Succeeded, now.AddHours(-2), "NORTH-PC2");
        SignInHistory.TryRecord("JLEE", SignInResult.Failed, now.AddHours(-1), "unknown");
        SignInHistory.TryRecord("admin", SignInResult.Disabled, now, "NORTH-PC2");
        SignInHistory.TryRecord("admin", SignInResult.Unavailable, now);   // a busy database is not an attempt
        SignInHistory.TryRecord("old", SignInResult.Succeeded, now.AddDays(-SignInHistory.KeepDays - 1));
        SignInHistory.TryRecord("new", SignInResult.Succeeded, now);   // removes the attempt past the keep time
        SignInHistory.TryRecord("hunter2-typed-as-name", SignInResult.Failed, now);   // no such account: not kept as typed

        var jlee = SignInHistory.Read(now.AddDays(-30), "jlee");
        Assert.Equal(new[] { SignInHistory.WrongPassword, SignInHistory.SignedIn }, jlee.Select(a => a.Result));
        Assert.Equal(5, SignInHistory.Read(now.AddYears(-5)).Count);
        Assert.DoesNotContain(SignInHistory.Read(now.AddYears(-5)), a => a.Username.Contains("hunter2", StringComparison.Ordinal));
        Assert.Single(SignInHistory.Read(now.AddDays(-1), SignInHistory.UnknownUsername));
        Assert.Equal(3, SignInHistory.FailedSince(now.AddDays(-7)));
    }

    [AvaloniaFact]
    public async Task An_accounts_sign_in_history_opens_on_the_security_tab()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            SignInHistory.TryRecord("Admin", SignInResult.Succeeded, DateTime.UtcNow, "PC1");
            SignInHistory.TryRecord("other", SignInResult.Failed, DateTime.UtcNow, "PC1");
            var page = new AdminViewModel();
            await page.ShowSignInHistoryCommand.ExecuteAsync(page.Users.Single(u => u.Username == "Admin"));

            Assert.Equal(AdminViewModel.SecurityTab, page.SelectedTab);
            Assert.Equal("Admin", page.SignInHistory.SelectedAccount);
            Assert.Equal("Admin", Assert.Single(page.SignInHistory.Attempts).Username);
            Assert.Equal("1 sign-in · 0 failed", page.SignInHistory.Summary);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
