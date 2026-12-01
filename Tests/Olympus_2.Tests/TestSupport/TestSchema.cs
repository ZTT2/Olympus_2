using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// Makes an older schema for an upgrade test. SQLite refuses to drop a column a trigger names, so the sync triggers
/// (D146) are dropped first; the upgrade under test (<c>DatabaseSchema.EnsureCreated</c>) installs them again.
/// </summary>
public static class TestSchema
{
    public static void Alter(SqliteConnection connection, string sql)
    {
        SyncTriggers.DropAll(connection);
        Db.Execute(connection, sql);
    }
}
