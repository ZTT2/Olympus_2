using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.TestSupport;

/// <summary>Sign-in and account helpers shared by the test classes. Each one sets only the signed-in user, which the caller resets.</summary>
public static class TestUsers
{
    /// <summary>Signs in as Admin without the forced password change.</summary>
    public static void SignInAsAdmin(TestDatabase db)
    {
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    /// <summary>Signs in as Admin (the database already skipped the password change).</summary>
    public static void SignInAsAdmin()
    {
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    /// <summary>Signs in when the credentials are right and no password change is pending (what the sign-in page does).</summary>
    public static bool TryLogin(string username, string password) =>
        UserAuthentication.SignIn(username, password, out _) == SignInResult.Succeeded;

    /// <summary>A new account with the password "test-pass".</summary>
    public static User AddAccount(string username, int level)
    {
        var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = level }, "test-pass");
        return UserManager.GetUser(id)!;
    }

    /// <summary>A database with the suites, Admin signed in, invariant numbers and one site with one unit.</summary>
    public static (TestDatabase Db, Sites Site, Units Unit) Setup()
    {
        var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        return (db, site, unit);
    }
}
