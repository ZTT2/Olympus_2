using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Suites;

/// <summary>The <c>TestLibrary</c> table: its migration with the suite tables, its sync catalogue entry and the pattern list (spec §8.3, §8.4, §10).</summary>
public class TestLibraryMigrationTests
{
    private static readonly string[] Columns = { "ID", "Name", "Modality", "Definition", "ModifiedDate", "ModifiedBy", "Uid" };

    private static List<string> ColumnsOf(TestDatabase db)
    {
        using var c = db.Open();
        return Db.Query(c, "PRAGMA table_info(TestLibrary)", r => r.GetString(1));
    }

    [Fact]
    public void The_suite_schema_step_creates_the_table_with_its_columns_and_a_Uid_on_a_database_that_lacks_it()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using (var c = db.Open()) Db.Execute(c, "DROP TABLE TestLibrary");
        Assert.False(HasTable(db, "TestLibrary"));

        using (var c = db.Open()) SuiteSeeder.CreateSuiteSchema(c);

        Assert.True(HasTable(db, "TestLibrary"));
        Assert.Equal(Columns.OrderBy(n => n), ColumnsOf(db).OrderBy(n => n));
        Assert.True(HasColumn(db, "TestLibrary", "Uid"));
    }

    [Fact]
    public void Running_the_suite_schema_step_twice_is_harmless_and_keeps_the_rows()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using (var c = db.Open())
            Db.Execute(c, "INSERT INTO TestLibrary (Name, Modality, Definition, ModifiedBy) VALUES ('Output check', 'CT', '{}', 'admin')");

        using (var c = db.Open()) SuiteSeeder.CreateSuiteSchema(c);
        using (var c = db.Open()) SuiteSeeder.CreateSuiteSchema(c);

        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM TestLibrary WHERE Name = 'Output check' AND Modality = 'CT' AND Definition = '{}'"));
        Assert.Equal(1, Scalar(db, "SELECT COUNT(*) FROM TestLibrary WHERE Uid IS NOT NULL AND length(Uid) = 32"));
        Assert.Equal(Columns.OrderBy(n => n), ColumnsOf(db).OrderBy(n => n));
    }

    [Fact]
    public void The_sync_catalogue_lists_TestLibrary_as_a_root_with_the_real_columns()
    {
        using var db = TestDatabase.Create(includeSuites: true);

        var def = SyncSchema.Find("TestLibrary");

        Assert.NotNull(def);
        Assert.False(def!.IsChild);
        Assert.True(def.IsRecord);
        Assert.Equal(SyncGroup.EditableRecords, def.Group);
        Assert.Equal(
            ColumnsOf(db).OrderBy(n => n, StringComparer.Ordinal),
            def.Columns.Select(c => c.Name).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void There_are_eight_test_patterns_each_with_a_display_name_and_a_description()
    {
        Assert.Equal(8, TestPatternInfo.All.Count);
        Assert.Equal(8, TestPatternInfo.All.Distinct().Count());
        foreach (var pattern in TestPatternInfo.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(TestPatternInfo.DisplayName(pattern)), pattern.ToString());
            Assert.False(string.IsNullOrWhiteSpace(TestPatternInfo.Description(pattern)), pattern.ToString());
        }

        Assert.Equal("Within ± % Of Target", TestPatternInfo.DisplayName(TestPattern.WithinPercentOfTarget));
        Assert.Equal("Interpolated Half-Value", TestPatternInfo.DisplayName(TestPattern.InterpolatedHalfValue));
    }
}
