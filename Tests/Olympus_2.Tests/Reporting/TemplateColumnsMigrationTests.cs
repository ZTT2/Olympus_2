using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus.Sync.Contracts;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Reporting;

/// <summary>The TemplateVersionID columns on release items and test sessions: added by the migration, harmless to repeat, listed for sync.</summary>
public sealed class TemplateColumnsMigrationTests : IDisposable
{
    private readonly TestDatabase _db = TestDatabase.Create(includeSuites: true);

    public void Dispose() => _db.Dispose();

    private void DropColumns()
    {
        using var c = _db.Open();
        Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE ReleaseItems DROP COLUMN TemplateVersionID");
        Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE TestSessions DROP COLUMN TemplateVersionID");
    }

    [Fact]
    public void The_migration_adds_both_columns_and_keeps_existing_rows_with_a_null_value()
    {
        var sessionId = AddSession("CT");
        using (var c = _db.Open())
            Db.Execute(c, "INSERT INTO ReleaseItems (ReleaseID, Modality, SuiteVersionID) VALUES (9999, 'CT', 1)");
        DropColumns();
        Assert.False(HasColumn(_db, "ReleaseItems", "TemplateVersionID"));
        Assert.False(HasColumn(_db, "TestSessions", "TemplateVersionID"));

        using (var c = _db.Open()) SuiteSeeder.CreateSuiteSchema(c);

        Assert.True(HasColumn(_db, "ReleaseItems", "TemplateVersionID"));
        Assert.True(HasColumn(_db, "TestSessions", "TemplateVersionID"));
        Assert.Equal(1, Scalar(_db, "SELECT COUNT(*) FROM ReleaseItems WHERE ReleaseID = 9999 AND TemplateVersionID IS NULL"));
        Assert.Equal(1, Scalar(_db, $"SELECT COUNT(*) FROM TestSessions WHERE ID = {sessionId} AND TemplateVersionID IS NULL"));
    }

    [Fact]
    public void Running_the_migration_twice_is_harmless()
    {
        DropColumns();
        for (var pass = 0; pass < 2; pass++)
        {
            using var c = _db.Open();
            SuiteSeeder.CreateSuiteSchema(c);
        }
        Assert.True(HasColumn(_db, "ReleaseItems", "TemplateVersionID"));
        Assert.True(HasColumn(_db, "TestSessions", "TemplateVersionID"));
    }

    [Theory]
    [InlineData("ReleaseItems")]
    [InlineData("TestSessions")]
    public void The_sync_schema_lists_the_column(string table)
    {
        var def = SyncSchema.Find(table);
        Assert.NotNull(def);
        Assert.NotNull(def!.Column("TemplateVersionID"));
    }

    [Theory]
    [InlineData("ReportTemplates")]
    [InlineData("ReportTemplateVersions")]
    public void The_sync_schema_lists_the_template_tables(string table) => Assert.NotNull(SyncSchema.Find(table));
}
