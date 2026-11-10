using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Image series linked from the testing dialog (plan B, Task B9), follow-ups and Daily QC (Task B10).</summary>
public class ImageLinksTests
{
    public ImageLinksTests() => TestEnvironment.UseInvariantNumbers();

    private static TestSessionEditorViewModel Editor(Sites site, Units unit, TestSession? existing = null) =>
        new(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!, existing);

    private static string FirstTestId(Units unit) => TestProtocolService.For(unit.Modality)!.Tests[0].Id;

    private static TestSession Draft(Units unit) => TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);

    // ------------------------------------------------------------------ Stage A step 5: the stamped suite version

    /// <summary>Stores a published suite version of the modality's suite with one test, and returns its id.</summary>
    private static int OneTestVersion(TestDatabase db, string modality, string testId, string testName)
    {
        var suites = new SuiteManager();
        var definition = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = testId, Name = testName, Kind = SuiteTest.Checklist, Inputs = { new SuiteInput { Id = "i1", Label = "Item 1" } } } }
        };
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = suites.GetSuiteByModality(modality)!.Id, State = SuiteStates.Published, VersionNumber = 101, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var connection = db.Open();
        using var transaction = connection.BeginTransaction();
        var id = SuiteManager.InsertVersion(transaction, version);
        transaction.Commit();
        return id;
    }

    [AvaloniaFact]
    public void ProtocolFor_a_stamped_session_lists_the_tests_of_its_suite_version()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (_, unit) = db.AddSiteAndUnit();
        var versionId = OneTestVersion(db, unit.Modality!, "only-test", "Only test");
        var session = new TestSession { UnitType = unit.Modality!, SuiteVersionId = versionId, ProtocolName = "Stamped", ProtocolVersion = 101 };

        var protocol = TestReportService.ProtocolFor(session)!;

        var test = Assert.Single(protocol.Tests);
        Assert.Equal("only-test", test.Id);
        Assert.Equal("Only test", test.Name);
        Assert.Equal("Stamped", protocol.Name);
        Assert.NotEqual(TestProtocolService.For(unit.Modality)!.Tests.Count, protocol.Tests.Count);
    }

    [AvaloniaFact]
    public void ProtocolFor_a_session_without_a_stamp_gives_the_legacy_protocol()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (_, unit) = db.AddSiteAndUnit();
        var session = new TestSession { UnitType = unit.Modality! };

        var protocol = TestReportService.ProtocolFor(session)!;

        Assert.Equal(TestProtocolService.For(unit.Modality)!.Tests.Select(t => t.Id), protocol.Tests.Select(t => t.Id));
    }

    [AvaloniaFact]
    public void ProtocolFor_where_suites_are_not_set_up_gives_the_legacy_protocol()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = new TestSession { UnitType = unit.Modality!, SuiteVersionId = 1 };

        var protocol = TestReportService.ProtocolFor(session)!;

        Assert.Equal(TestProtocolService.For(unit.Modality)!.Tests.Select(t => t.Id), protocol.Tests.Select(t => t.Id));
    }

    // ------------------------------------------------------------------ B9: testing dialog › Images tab

    [AvaloniaFact]
    public async Task Images_tab_lists_linked_series()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var linked = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id, tests: new[] { FirstTestId(unit) });
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water");

        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        Assert.Equal(4, TestSessionEditorViewModel.ImagesTab);
        Assert.Equal(new[] { linked.Id }, editor.LinkedSeries.Select(s => s.Id));
        Assert.True(editor.HasLinkedSeries);

        // The dialog renders on its Images tab (runtime binding pitfalls, CODEBASE.md §14.3).
        editor.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
        var window = new Avalonia.Controls.Window { Width = 1400, Height = 1000, Content = new Olympus_2.Views.TestSessionEditorView { DataContext = editor } };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Add_from_library_links_series_and_tests()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));
        Assert.Equal(new[] { s.Id }, editor.LibraryCandidates().Select(c => c.Id));

        editor.LinkFromLibrary(s.Id, new[] { FirstTestId(unit) });

        Assert.Equal(session.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);
        Assert.Equal(new[] { FirstTestId(unit) }, ImageSeriesManager.LinkedTests(s.Id));
        Assert.Equal(new[] { s.Id }, editor.LinkedSeries.Select(x => x.Id));
        Assert.Empty(editor.LibraryCandidates());
    }

    [AvaloniaFact]
    public async Task Unlink_on_signed_test_needs_reason()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        editor.UnlinkCommand.Execute(editor.LinkedSeries.Single());
        Assert.Equal(ImageSeriesManager.SignedLinkMessage, editor.ValidationMessage);
        Assert.Equal(session.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);

        editor.AmendmentReason = "Wrong series linked";
        editor.UnlinkCommand.Execute(editor.LinkedSeries.Single());
        Assert.Null(ImageSeriesManager.Get(s.Id)!.TestSessionId);
        Assert.Empty(editor.LinkedSeries);
    }

    [AvaloniaFact]
    public async Task New_test_is_saved_as_draft_before_linking()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = Editor(site, unit);
        Assert.True(editor.IsNew);

        Assert.True(editor.EnsureSessionSaved());

        Assert.Equal(TestSessionEditorViewModel.SavedAsDraftMessage, editor.ValidationMessage);
        var draft = Assert.Single(TestManager.GetSessions(unit.id!.Value));
        Assert.Equal(TestSession.Draft, draft.Status);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        editor.LinkFromLibrary(s.Id, Array.Empty<string>());
        Assert.Equal(draft.Id, ImageSeriesManager.Get(s.Id)!.TestSessionId);

        editor.CompleteCommand.Execute(null);
        var saved = Assert.Single(TestManager.GetSessions(unit.id!.Value));   // the draft was completed, not duplicated
        Assert.Equal(TestSession.Complete, saved.Status);
        Assert.Equal(draft.Id, saved.Id);
    }

    [AvaloniaFact]
    public async Task Test_entry_shows_image_count()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Draft(unit);
        var first = FirstTestId(unit);
        await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id, tests: new[] { first });
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water", sessionId: session.Id, tests: new[] { first });

        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value));

        var entry = editor.Tests.Single(t => t.Definition.Id == first);
        Assert.Equal(2, entry.ImageCount);
        Assert.True(entry.HasImages);
        Assert.Equal("🖼 2", entry.ImageChipText);
        Assert.All(editor.Tests.Where(t => t.Definition.Id != first), t => Assert.False(t.HasImages));
    }

    // ------------------------------------------------------------------ B10: follow-ups and Daily QC

    private static void SignInPhysicist() =>
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };

    private static TestIssue OpenIssue(Units unit)
    {
        TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), scale: 3.0);
        return TestIssues.Get(unit.id!.Value).First();
    }

    [AvaloniaFact]
    public async Task Follow_up_lists_linked_artifact_records()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var issue = OpenIssue(unit);
        var artifact = await UnitImagesTests.SaveCt(unit.id!.Value, "Ring check", kind: SeriesKinds.Artifact,
            description: "Ring artifact at the isocentre", issueId: issue.Id);
        SignInPhysicist();

        var page = new FollowUpsViewModel();

        var row = page.Items.Single(r => r.Issue.Id == issue.Id);
        Assert.Equal(1, row.ArtifactCount);
        Assert.All(page.Items.Where(r => r.Issue.Id != issue.Id), r => Assert.Equal(0, r.ArtifactCount));
        page.Selected = row;
        Assert.Equal(new[] { artifact.Id }, page.LinkedArtifacts.Select(s => s.Id));
        Assert.True(page.HasLinkedArtifacts);
        Render(new Olympus_2.Views.FollowUpsView { DataContext = page });
    }

    [AvaloniaFact]
    public void Resolve_also_saves_the_details()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var issue = OpenIssue(unit);
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);

        page.Severity = TestIssues.Critical;
        page.Responsible = "Service engineer";
        page.NotifiedText = "2026-11-08";
        page.Resolution = "Collimator recalibrated; retest passed";
        page.ResolveCommand.Execute(null);

        var saved = TestIssues.Get(unit.id!.Value, includeResolved: true).Single(i => i.Id == issue.Id);
        Assert.False(saved.IsOpen);
        Assert.Equal(TestIssues.Critical, saved.Severity);
        Assert.Equal("Service engineer", saved.Responsible);
        Assert.Equal(new DateTime(2026, 11, 8), saved.NotifiedDate);
        Assert.Equal("Collimator recalibrated; retest passed", saved.Resolution);
    }

    /// <summary>Shows a view headlessly so runtime binding and TreeDataGrid pitfalls (CODEBASE.md §14.3) surface in tests.</summary>
    private static void Render(Avalonia.Controls.Control view)
    {
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 1000, Content = view };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Link_artifact_record_to_follow_up_is_audited()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var issue = OpenIssue(unit);
        var artifact = await UnitImagesTests.SaveCt(unit.id!.Value, "Ring check", kind: SeriesKinds.Artifact, description: "Ring artifact");
        await UnitImagesTests.SaveCt(unit.id!.Value);   // a test series is not offered
        SignInPhysicist();
        var page = new FollowUpsViewModel();
        page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
        Assert.Equal(new[] { artifact.Id }, page.ArtifactCandidates.Select(s => s.Id));

        page.SelectedArtifactCandidate = page.ArtifactCandidates.Single();
        page.LinkArtifactCommand.Execute(null);

        Assert.Equal(issue.Id, ImageSeriesManager.Get(artifact.Id)!.TestIssueId);
        Assert.Contains(AuditTrail.For(ImageSeriesManager.Entity, artifact.Id.ToString()), a => a.Field == "FollowUp");
        Assert.Equal(1, page.Items.Single(r => r.Issue.Id == issue.Id).ArtifactCount);
        Assert.Equal(new[] { artifact.Id }, page.LinkedArtifacts.Select(s => s.Id));
        Assert.Empty(page.ArtifactCandidates);

        page.UnlinkArtifactCommand.Execute(page.LinkedArtifacts.Single());
        Assert.Null(ImageSeriesManager.Get(artifact.Id)!.TestIssueId);
    }

    [AvaloniaFact]
    public async Task Qc_record_attach_links_series()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit(serial: "SYN-DEVICE");
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Water CT number", LowLimit = -4, HighLimit = 4, Units = "HU" });
        var record = QualityControl.Record(checkId, DateTime.Today, 1.2, "Tester");
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 16);
        var scan = await DicomSeriesLoader.ScanAsync(new[] { t.Path }, null, TestContext.Current.CancellationToken);

        var dialog = new SaveSeriesViewModel(new DialogManager(), scan.Series,
            new SaveSeriesContext(unit.id!.Value, null, SeriesKinds.Test, QcRecordId: record.Id)) { IsPhantomConfirmed = true };
        dialog.Rows[0].ScanSetting = "Daily water";
        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Null(dialog.ValidationMessage);
        var saved = Assert.Single(ImageSeriesManager.ForQcRecord(record.Id));
        Assert.Equal("Daily water", saved.ScanSetting);
        Assert.Null(saved.TestSessionId);
    }

    [AvaloniaFact]
    public async Task Qc_row_shows_open_images_when_linked()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Water CT number", LowLimit = -4, HighLimit = 4, Units = "HU" });
        var linked = QualityControl.Record(checkId, DateTime.Today, 1.2, "Tester");
        var plain = QualityControl.Record(checkId, DateTime.Today.AddDays(-1), 0.4, "Tester");
        await UnitImagesTests.SaveCt(unit.id!.Value, "Daily water", qcRecordId: linked.Id);
        SignInPhysicist();

        var page = new QualityControlViewModel();

        Assert.Equal(checkId, page.SelectedCheck?.Check.Id);
        var row = page.History.Single(h => h.Record.Id == linked.Id);
        Assert.True(row.HasImages);
        Assert.Equal(1, row.ImageCount);
        Assert.False(page.History.Single(h => h.Record.Id == plain.Id).HasImages);
        Assert.True(page.History.Single(h => h.Record.Id == plain.Id).CanAttach);
        Render(new Olympus_2.Views.QualityControlView { DataContext = page });
    }
}
