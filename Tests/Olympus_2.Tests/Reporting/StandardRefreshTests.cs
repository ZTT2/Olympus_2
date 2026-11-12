using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;

namespace Olympus_2.Tests.Reporting;

/// <summary>The correction of a stored built-in Standard version 1 that still holds the 2.0.13 layout.</summary>
public sealed class StandardRefreshTests : IDisposable
{
    private const string Hash2013 = "adaeacfc5c3c314ac8c4c82ae535329c521752de550da742e429744a85bd3722";
    private const string StableColumns = "TemplateID, VersionNumber, State, CreatedDate, ModifiedDate, PublishedDate, Uid";

    private readonly TestDatabase _db;

    public StandardRefreshTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    private static string FixtureJson() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "reports", "standard-2.0.13.json"));

    private static ReportLayout FixtureLayout() => LayoutJson.Read(FixtureJson()).Layout!;

    private static string HashOf(ReportLayout layout) => LayoutJson.ComputeHash(LayoutJson.Canonical(layout));

    private static string CurrentHash() => HashOf(ReportTemplateManager.TryReadStandardLayout()!);

    private int StandardV1Id()
    {
        using var c = _db.Open();
        return (int)Db.ScalarLong(c, "SELECT v.ID FROM ReportTemplateVersions v JOIN ReportTemplates t ON t.ID = v.TemplateID WHERE t.Name = 'Standard' AND v.VersionNumber = 1");
    }

    private void SetStandardV1(ReportLayout layout, string? hash) => SetStandardV1(LayoutJson.Write(layout), hash);

    private void SetStandardV1(string layoutJson, string? hash)
    {
        var id = StandardV1Id();
        using var c = _db.Open();
        Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = $l, ContentHash = $h WHERE ID = $id",
            ("$l", layoutJson), ("$h", hash), ("$id", id));
    }

    private void Refresh()
    {
        using var c = _db.Open();
        ReportTemplateManager.RefreshBuiltInStandard(c);
    }

    private string Snapshot(string columns, string where = "1 = 1")
    {
        using var c = _db.Open();
        return string.Join("|", Db.Query(c, $"SELECT {columns} FROM ReportTemplateVersions WHERE {where} ORDER BY ID",
            r => string.Join(",", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "null" : r.GetValue(i).ToString()))));
    }

    private string RowSnapshot() => Snapshot("*");

    private long CorrectedCount() =>
        Scalar(_db, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ReportTemplateVersion' AND Action = 'Corrected'");

    [Fact]
    public void The_2_0_13_fixture_has_the_recognised_hash()
    {
        Assert.Equal(Hash2013, HashOf(FixtureLayout()));
        Assert.NotEqual(Hash2013, CurrentHash());
    }

    [Fact]
    public void An_untouched_built_in_row_is_corrected_and_audited()
    {
        var id = StandardV1Id();
        SetStandardV1(FixtureLayout(), Hash2013);
        var before = Snapshot(StableColumns, "ID = " + id);

        Refresh();

        Assert.Equal(CurrentHash(), HashOf(ReportTemplateManager.LayoutFor(null)));
        Assert.Equal(id, StandardV1Id());
        Assert.Equal(CurrentHash(), Text(_db, "SELECT ContentHash FROM ReportTemplateVersions WHERE ID = " + id));
        Assert.Equal(before, Snapshot(StableColumns, "ID = " + id));
        Assert.Equal(1, Scalar(_db, $"SELECT COUNT(*) FROM AuditLog WHERE Entity = 'ReportTemplateVersion' AND EntityID = '{id}' AND Action = 'Corrected' AND UserName = 'system' AND OldValue = '{Hash2013}' AND NewValue = '{CurrentHash()}'"));
    }

    [Fact]
    public void Running_it_twice_changes_nothing_more()
    {
        SetStandardV1(FixtureLayout(), Hash2013);
        Refresh();
        var after = RowSnapshot();
        Refresh();
        Assert.Equal(after, RowSnapshot());
        Assert.Equal(1, CorrectedCount());
    }

    [Fact]
    public void It_runs_when_the_seed_marker_is_already_set()
    {
        SetStandardV1(FixtureLayout(), Hash2013);
        using (var c = _db.Open())
        {
            Assert.NotNull(AppSettings.Get(c, ReportTemplateManager.SeedCompletedKey));
            ReportTemplateManager.SeedStandard(c);
        }
        Assert.Equal(CurrentHash(), Text(_db, "SELECT ContentHash FROM ReportTemplateVersions WHERE ID = " + StandardV1Id()));
        Assert.Equal(1, CorrectedCount());
    }

    [Fact]
    public void The_suite_seed_on_an_already_seeded_database_corrects_the_row()
    {
        // The path a 2.0.13 database takes at start: the suite seed is complete, so only the template step runs.
        var id = StandardV1Id();
        SetStandardV1(FixtureLayout(), Hash2013);
        Assert.NotNull(AppSettings.Get(AppSettings.SuiteSeedCompleted));

        var result = SuiteSeeder.Run();

        Assert.Equal(SeedOutcome.AlreadySeeded, result.Outcome);
        Assert.Equal(CurrentHash(), Text(_db, "SELECT ContentHash FROM ReportTemplateVersions WHERE ID = " + id));
        Assert.Equal(1, CorrectedCount());
    }

    [Fact]
    public void An_unreadable_embedded_layout_leaves_the_row_as_it_was()
    {
        SetStandardV1(FixtureLayout(), Hash2013);
        var before = RowSnapshot();
        ReportTemplateManager.StandardJsonForTests = () => "not json {";
        try
        {
            Refresh();
            SuiteSeeder.Run();
        }
        finally { ReportTemplateManager.StandardJsonForTests = null; }

        Assert.Equal(before, RowSnapshot());
        Assert.Equal(0, CorrectedCount());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_edited_Standard_v1_is_left_alone(bool storedHashInSet)
    {
        var layout = FixtureLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "user-added", Props = new JsonObject { ["text"] = "Edited by a user" } });
        SetStandardV1(layout, storedHashInSet ? Hash2013 : HashOf(layout));
        var before = RowSnapshot();
        Refresh();
        Assert.Equal(before, RowSnapshot());
        Assert.Equal(0, CorrectedCount());
    }

    [Fact]
    public void A_user_copy_with_another_name_is_left_alone()
    {
        var template = ReportTemplateManager.CreateTemplate("My copy", "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, FixtureLayout());
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Copy").Published);
        var before = RowSnapshot();
        Refresh();
        Assert.Equal(before, RowSnapshot());
        Assert.Equal(0, CorrectedCount());
    }

    [Fact]
    public void A_Standard_version_2_is_left_alone()
    {
        var standardId = ReportTemplateManager.GetTemplates().Single(t => t.Name == "Standard").Id;
        var draft = ReportTemplateManager.CreateDraft(standardId, null);
        ReportTemplateManager.SaveDraft(draft.Id, FixtureLayout());
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Second").Published);
        var before = RowSnapshot();
        Refresh();
        Assert.Equal(before, RowSnapshot());
        Assert.Equal(0, CorrectedCount());
    }

    [Theory]
    [InlineData("Source", "Imported")]
    [InlineData("PublishedBy", "admin")]
    public void A_row_with_another_source_or_publisher_is_left_alone(string column, string value)
    {
        SetStandardV1(FixtureLayout(), Hash2013);
        var id = StandardV1Id();
        using (var c = _db.Open())
            Db.Execute(c, $"UPDATE ReportTemplateVersions SET {column} = $v WHERE ID = $id", ("$v", value), ("$id", id));
        var before = RowSnapshot();
        Refresh();
        Assert.Equal(before, RowSnapshot());
        Assert.Equal(0, CorrectedCount());
    }

    [Fact]
    public void An_unreadable_stored_layout_is_left_alone()
    {
        SetStandardV1("not json", Hash2013);
        var before = RowSnapshot();
        Refresh();
        Assert.Equal(before, RowSnapshot());
    }
}
