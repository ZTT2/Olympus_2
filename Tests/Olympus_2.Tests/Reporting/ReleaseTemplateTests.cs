using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

/// <summary>Stage D step 2: the template version of a release item (storage, copy, publish validation, diff), and how it reaches a test session (assignment, stamp, retest).</summary>
public sealed class ReleaseTemplateTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly ReleaseManager _releases = new();
    private readonly SuiteManager _suites = new();
    private readonly ReportTemplateManager _templates = new();
    private int _counter;

    public ReleaseTemplateTests()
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

    // ------------------------------------------------------------------ helpers

    /// <summary>A published CT suite version holding one test, "kvp", in the section "Tube".</summary>
    private int NewCtVersion()
    {
        var definition = new SuiteDefinition { Tests = new List<SuiteTest> { new() { Id = "kvp", Name = "kVp", Section = "Tube" } } };
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = _suites.GetSuiteByModality("CT")!.Id, State = SuiteStates.Published, VersionNumber = 100 + ++_counter, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    private static ReportBlock Block(string type, string id, JsonObject props) => new() { Type = type, Id = id, Props = props };

    /// <summary>A published template version of scope CT whose layout has a formula block naming the test and a table naming the section.</summary>
    private int NewPublishedTemplate(string testId, string section)
    {
        var layout = new ReportLayout();
        layout.Body.Add(Block("formula", "b1", new JsonObject { ["testId"] = testId }));
        layout.Body.Add(Block("summaryTable", "b2", new JsonObject { ["filter"] = "section", ["section"] = section }));
        var template = _templates.CreateTemplate("CT layout " + ++_counter, "CT", null);
        var draft = _templates.CreateDraft(template.Id, null);
        _templates.SaveDraft(draft.Id, layout);
        Assert.True(_templates.Publish(draft.Id, "Setup").Published);
        return draft.Id;
    }

    private static ReleaseItem Item(string modality, int versionId, int? templateVersionId = null) =>
        new() { Modality = modality, SuiteVersionId = versionId, TemplateVersionID = templateVersionId };

    private Release Draft(params ReleaseItem[] items)
    {
        var draft = _releases.CreateDraftRelease("Release " + ++_counter, "notes", null);
        if (items.Length > 0) _releases.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        return draft;
    }

    private Release Published(params ReleaseItem[] items)
    {
        var draft = Draft(items);
        Assert.True(_releases.PublishRelease(draft.Id).Published);
        return _releases.GetRelease(draft.Id)!;
    }

    private int AddUser(string name) =>
        UserManager.AddUser(new User { Username = name, FirstName = "F", LastName = "L", AccessLevel = AccessLevels.Physicist }, "first-pass");

    private static Units CtUnit() => new() { Modality = "CT" };

    // ------------------------------------------------------------------ storage and copy

    [Fact]
    public void A_release_item_keeps_its_template_version_through_save_and_load()
    {
        var draft = Draft(Item("CT", NewCtVersion(), 42), Item("MRI", _suites.GetLatestPublished(_suites.GetSuiteByModality("MRI")!.Id)!.Id));

        var items = _releases.GetItems(draft.Id);

        Assert.Equal(42, items.Single(i => i.Modality == "CT").TemplateVersionID);
        Assert.Null(items.Single(i => i.Modality == "MRI").TemplateVersionID);
    }

    [Fact]
    public void Copying_a_release_to_a_new_draft_keeps_the_template_versions()
    {
        var source = Draft(Item("CT", NewCtVersion(), 42));

        var copy = _releases.CreateDraftRelease("Copy " + ++_counter, null, source.Id);

        Assert.Equal(42, Assert.Single(_releases.GetItems(copy.Id)).TemplateVersionID);
    }

    // ------------------------------------------------------------------ publish validation

    [Fact]
    public void Publishing_is_refused_with_R603_when_the_template_names_a_test_the_suite_lacks()
    {
        var draft = Draft(Item("CT", NewCtVersion(), NewPublishedTemplate("hvl", "Tube")));

        var result = _releases.PublishRelease(draft.Id);

        Assert.False(result.Published);
        var problem = Assert.Single(result.Problems);
        Assert.Contains("R603", problem);
        Assert.Contains("hvl", problem);
        Assert.Equal(SuiteStates.Draft, _releases.GetRelease(draft.Id)!.State);
    }

    [Fact]
    public void Publishing_is_refused_with_R603_when_the_template_names_a_section_the_suite_lacks()
    {
        var draft = Draft(Item("CT", NewCtVersion(), NewPublishedTemplate("kvp", "Table")));

        var result = _releases.PublishRelease(draft.Id);

        Assert.False(result.Published);
        Assert.Contains("R603", Assert.Single(result.Problems));
    }

    [Fact]
    public void Publishing_is_allowed_for_a_template_that_fits_the_suite_and_for_no_template()
    {
        Assert.True(_releases.PublishRelease(Draft(Item("CT", NewCtVersion(), NewPublishedTemplate("kvp", "Tube"))).Id).Published);
        Assert.True(_releases.PublishRelease(Draft(Item("CT", NewCtVersion(), null)).Id).Published);
    }

    [Fact]
    public void Publishing_is_refused_for_a_template_whose_scope_is_another_modality()
    {
        var template = _templates.CreateTemplate("MRI only " + ++_counter, "MRI", null);
        var draftVersion = _templates.CreateDraft(template.Id, null);
        _templates.SaveDraft(draftVersion.Id, new ReportLayout());
        Assert.True(_templates.Publish(draftVersion.Id, "Setup").Published);
        var draft = Draft(Item("CT", NewCtVersion(), draftVersion.Id));

        var result = _releases.PublishRelease(draft.Id);

        Assert.False(result.Published);
        var problem = Assert.Single(result.Problems);
        Assert.Contains("MRI", problem);
        Assert.Contains("CT", problem);
        Assert.Contains("test report template", problem);
    }

    [Fact]
    public void Publishing_allows_a_template_of_scope_Any_and_records_its_name_and_version_in_the_audit()
    {
        var template = _templates.CreateTemplate("Annual", "Any", null);
        var first = _templates.CreateDraft(template.Id, null);
        _templates.SaveDraft(first.Id, new ReportLayout());
        Assert.True(_templates.Publish(first.Id, "Setup").Published);
        var second = _templates.CreateDraft(template.Id, first.Id);
        _templates.SaveDraft(second.Id, new ReportLayout());
        Assert.True(_templates.Publish(second.Id, "Setup").Published);
        var draft = Draft(Item("CT", NewCtVersion(), second.Id));

        Assert.True(_releases.PublishRelease(draft.Id).Published);

        var entry = AuditTrail.For("Release", draft.Id.ToString()).Single(e => e.Action == "Published");
        Assert.Contains("CT uses test report template Annual v2", entry.NewValue);
        Assert.DoesNotContain("report layout", entry.NewValue);
    }

    [Fact]
    public void Publishing_is_refused_for_a_retired_or_missing_template_version()
    {
        var retired = NewPublishedTemplate("kvp", "Tube");
        _templates.Retire(retired);

        var retiredResult = _releases.PublishRelease(Draft(Item("CT", NewCtVersion(), retired)).Id);
        var missingResult = _releases.PublishRelease(Draft(Item("CT", NewCtVersion(), 987654)).Id);

        Assert.False(retiredResult.Published);
        Assert.Contains("retired", Assert.Single(retiredResult.Problems));
        Assert.False(missingResult.Published);
        Assert.Contains("no longer exists", Assert.Single(missingResult.Problems));
    }

    [Fact]
    public void Publishing_is_refused_not_thrown_for_a_layout_that_cannot_be_read()
    {
        var templateVersion = NewPublishedTemplate("kvp", "Tube");
        using (var c = _db.Open())
            Db.Execute(c, "UPDATE ReportTemplateVersions SET Layout = 'not json' WHERE ID = $id", ("$id", templateVersion));

        var result = _releases.PublishRelease(Draft(Item("CT", NewCtVersion(), templateVersion)).Id);

        Assert.False(result.Published);
        Assert.Single(result.Problems);
    }

    // ------------------------------------------------------------------ assignment

    [Fact]
    public void ResolveFor_returns_the_template_version_on_the_pin_path_and_the_default_path()
    {
        var pinnedRelease = Published(Item("CT", NewCtVersion(), NewPublishedTemplate("kvp", "Tube")));
        var defaultRelease = Published(Item("CT", NewCtVersion(), NewPublishedTemplate("kvp", "Tube")));
        _releases.SetPracticeDefault(defaultRelease.Id, true);
        var user = AddUser("templatePinned");
        _releases.SetPin(user, pinnedRelease.Id);

        var pinned = _releases.ResolveFor(user, CtUnit()).Assignment!;
        var fallback = _releases.ResolveFor((int?)null, CtUnit()).Assignment!;

        Assert.Equal(AssignmentSources.Pin, pinned.Source);
        Assert.Equal(_releases.GetItems(pinnedRelease.Id).Single().TemplateVersionID, pinned.TemplateVersionID);
        Assert.NotNull(pinned.TemplateVersionID);
        Assert.Equal(AssignmentSources.Default, fallback.Source);
        Assert.Equal(_releases.GetItems(defaultRelease.Id).Single().TemplateVersionID, fallback.TemplateVersionID);
        Assert.NotEqual(pinned.TemplateVersionID, fallback.TemplateVersionID);
    }

    [Fact]
    public void ResolveFor_returns_null_when_the_item_has_no_template_version()
    {
        _releases.SetPracticeDefault(Published(Item("CT", NewCtVersion())).Id, true);

        Assert.Null(_releases.ResolveFor((int?)null, CtUnit()).Assignment!.TemplateVersionID);
    }

    [Fact]
    public void AssignmentFor_returns_the_template_version_of_the_session()
    {
        var session = new TestSession
        {
            UnitId = 1, UnitType = "CT", TestDate = new DateTime(2027, 1, 5), Status = TestSession.Draft,
            SuiteVersionId = _suites.GetLatestPublished(_suites.GetSuiteByModality("CT")!.Id)!.Id, TemplateVersionID = 9
        };

        Assert.Equal(9, _releases.AssignmentFor(session)!.TemplateVersionID);
        session.TemplateVersionID = null;
        Assert.Null(_releases.AssignmentFor(session)!.TemplateVersionID);
    }

    // ------------------------------------------------------------------ test sessions

    private static SuiteAssignment Assignment(int? templateVersionId)
    {
        var definition = new SuiteDefinition { Tests = new List<SuiteTest> { OutputTest() } };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring 2027", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null), null, templateVersionId);
    }

    private static SuiteTest OutputTest() => new()
    {
        Id = "output", Name = "Output", Section = "Tube", Formula = "{x}", ResultUnit = "mGy", Decimals = 1,
        Inputs = new List<SuiteInput> { new() { Id = "x", Label = "Output" } }, Limits = new SuiteLimits { Min = "1", Max = "100" }
    };

    [Fact]
    public void A_new_test_session_is_stamped_and_the_value_survives_save_reload_and_resave()
    {
        var session = TestSessionFactory.NewFromSuite(1, "CT", "Annual survey", new DateTime(2027, 9, 1), "Physicist", Assignment(77));
        Assert.Equal(77, session.TemplateVersionID);

        TestManager.SaveSession(session);
        Assert.Equal(77, TestManager.GetSession(session.Id!.Value)!.TemplateVersionID);

        var reloaded = TestManager.GetSession(session.Id!.Value)!;
        reloaded.Notes = "Edited";
        TestManager.SaveSession(reloaded);
        Assert.Equal(77, TestManager.GetSession(session.Id!.Value)!.TemplateVersionID);

        // An editor that builds a fresh session object without the value must not clear it either.
        TestManager.SaveSession(new TestSession
        {
            Id = session.Id, UnitId = 1, UnitType = "CT", TestDate = new DateTime(2027, 9, 1), Status = TestSession.Draft,
            SuiteVersionId = reloaded.SuiteVersionId
        });
        Assert.Equal(77, TestManager.GetSession(session.Id!.Value)!.TemplateVersionID);
    }

    [Fact]
    public void A_completed_session_keeps_its_template_version_when_a_save_carries_null()
    {
        var session = TestSessionFactory.NewFromSuite(1, "CT", "Annual survey", new DateTime(2027, 9, 1), "Physicist", Assignment(77));
        session.Status = TestSession.Complete;
        session.Results[0].Status = TestStatus.Pass;
        TestManager.SaveSession(session);

        var stored = TestManager.GetSession(session.Id!.Value)!;
        stored.AmendmentReason = "Typo";
        stored.TemplateVersionID = null;
        TestManager.SaveSession(stored);

        Assert.Equal(77, TestManager.GetSession(session.Id!.Value)!.TemplateVersionID);
    }

    [Fact]
    public void A_signed_session_keeps_its_template_version_when_an_amendment_is_saved()
    {
        var session = TestSessionFactory.NewFromSuite(1, "CT", "Annual survey", new DateTime(2027, 9, 1), "Physicist", Assignment(77));
        session.Status = TestSession.Complete;
        session.Results[0].Status = TestStatus.Pass;
        TestManager.SaveSession(session);
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR");

        var signed = TestManager.GetSession(session.Id.Value)!;
        Assert.True(signed.IsSigned);
        signed.AmendmentReason = "Typo";
        signed.Notes = "Amended";
        TestManager.SaveSession(signed);

        var amended = TestManager.GetSession(session.Id.Value)!;
        Assert.Equal(77, amended.TemplateVersionID);
        Assert.Equal(2, amended.Version);
        Assert.True(amended.IsSigned);
    }

    [Fact]
    public void A_retest_takes_the_original_sessions_template_version_including_null()
    {
        var withTemplate = FailedOriginal(5);
        var withoutTemplate = FailedOriginal(null);

        var first = TestSessionFactory.CreateRetest(withTemplate, new DateTime(2027, 9, 1), "Physicist", Assignment(77));
        var second = TestSessionFactory.CreateRetest(withoutTemplate, new DateTime(2027, 9, 1), "Physicist", Assignment(77));

        Assert.Equal(5, first!.TemplateVersionID);
        Assert.Null(second!.TemplateVersionID);
    }

    [Fact]
    public void Start_from_last_is_a_new_test_session_and_uses_the_current_assignment()
    {
        var last = FailedOriginal(5);
        last.Status = TestSession.Complete;
        TestManager.SaveSession(last);

        var session = TestSessionFactory.StartFromLast(1, new DateTime(2027, 9, 1), "Physicist", Assignment(77));

        Assert.Equal(77, session!.TemplateVersionID);
    }

    private static TestSession FailedOriginal(int? templateVersionId) => new()
    {
        UnitId = 1, UnitType = "CT", TestDate = new DateTime(2027, 1, 5), TestType = "Annual survey", Status = TestSession.Complete,
        TemplateVersionID = templateVersionId,
        Results = new List<TestResult>
        {
            new()
            {
                TestId = "output", TestName = "Output", Section = "Tube", Method = "formula", ResultValue = 500, ResultUnit = "mGy",
                Status = TestStatus.Fail, LimitMin = 1, LimitMax = 100, Decimals = 1,
                Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["x"] = "500" }
            }
        }
    };

    // ------------------------------------------------------------------ release diff

    [Fact]
    public void CompareTemplates_reports_a_changed_template_version_and_nothing_else()
    {
        var a = new List<ReleaseItem> { Item("CT", 1, 10), Item("MRI", 2, null), Item("Ultrasound", 3, 5) };
        var b = new List<ReleaseItem> { Item("CT", 1, 11), Item("MRI", 2, 4), Item("Ultrasound", 3, 5), Item("Mammography", 9, 1) };

        var changes = ReleaseDiff.CompareTemplates(a, b);

        Assert.Equal(new[] { new ReleaseTemplateChange("CT", 10, 11), new ReleaseTemplateChange("MRI", null, 4) }, changes);
    }

    [Fact]
    public void CompareTemplates_with_no_difference_is_empty()
    {
        var items = new List<ReleaseItem> { Item("CT", 1, 10), Item("MRI", 2, null) };

        Assert.Empty(ReleaseDiff.CompareTemplates(items, items.Select(i => Item(i.Modality, i.SuiteVersionId, i.TemplateVersionID)).ToList()));
    }

    [Fact]
    public void Compare_leaves_a_template_only_difference_out()
    {
        var a = new List<ReleaseItem> { Item("CT", 1, 10) };
        var b = new List<ReleaseItem> { Item("CT", 1, 11) };

        Assert.Empty(ReleaseDiff.Compare(a, b));
        Assert.Single(ReleaseDiff.CompareTemplates(a, b));
    }
}

/// <summary>A database from before the template version column on test sessions still loads and saves them.</summary>
public sealed class TestSessionWithoutTemplateColumnTests
{
    [Fact]
    public void A_database_without_the_TestSessions_column_still_loads_and_saves_sessions()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var id = AddSession("CT");
            using (var c = db.Open()) Db.Execute(c, "ALTER TABLE TestSessions DROP COLUMN TemplateVersionID");
            Assert.False(HasColumn(db, "TestSessions", "TemplateVersionID"));

            var session = TestManager.GetSession(id)!;
            Assert.Null(session.TemplateVersionID);

            session.Notes = "Saved without the column";
            TestManager.SaveSession(session);
            Assert.Equal("Saved without the column", TestManager.GetSession(id)!.Notes);
            Assert.Single(TestManager.GetSessions(session.UnitId), s => s.Id == id);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
