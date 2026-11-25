using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// A test class that works on a fresh test database with the test suites seeded and the Admin account signed in
/// (no forced password change). Disposing signs the user out again and disposes the database.
/// </summary>
public abstract class AdminDatabaseTests : IDisposable
{
    protected readonly TestDatabase _db;

    protected AdminDatabaseTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public virtual void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }
}
