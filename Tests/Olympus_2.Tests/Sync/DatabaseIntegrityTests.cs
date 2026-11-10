using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Sync;

public class DatabaseIntegrityTests
{
    [Fact]
    public void A_sound_database_has_no_integrity_finding()
    {
        using var db = TestDatabase.Create();
        Assert.Null(DatabaseSchema.CheckIntegrity());
    }

    [Fact]
    public void A_damaged_database_file_is_reported_not_thrown()
    {
        using var db = TestDatabase.Create();
        SqliteConnection.ClearAllPools();
        File.WriteAllBytes(db.Path, Enumerable.Repeat((byte)'A', 8192).ToArray());

        var finding = DatabaseSchema.CheckIntegrity();

        Assert.False(string.IsNullOrWhiteSpace(finding));
        Assert.NotEqual("ok", finding);
    }
}
