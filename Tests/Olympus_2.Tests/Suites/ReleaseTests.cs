using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Suites.SuiteTestHelpers;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Releases: the draft / published / retired lifecycle, the practice default and its coverage warning, user release pins,
/// and every row of the suite assignment table in spec §6 (<see cref="ReleaseManager.ResolveFor(int?, Units)"/>).
/// </summary>
public sealed class ReleaseTests : IDisposable
{
    private readonly TestDatabase _db;
    private int _counter;

    public ReleaseTests()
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

    private int SeededVersion(string modality) => SuiteManager.GetLatestPublished(SuiteManager.GetSuiteByModality(modality)!.Id)!.Id;

    /// <summary>Inserts a published suite version of the modality's suite, optionally with a definition and a hash.</summary>
    private int NewVersion(string modality, SuiteDefinition? definition = null, string? hash = null, string state = SuiteStates.Published)
    {
        var suiteId = SuiteManager.GetSuiteByModality(modality)!.Id;
        var text = (definition ?? new SuiteDefinition()).ToJson();
        var version = new SuiteVersion
        {
            SuiteId = suiteId, State = state, VersionNumber = 100 + ++_counter, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = hash ?? SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    private static ReleaseItem Item(string modality, int versionId) => new() { Modality = modality, SuiteVersionId = versionId };

    private Release Draft(string? name = null, params ReleaseItem[] items)
    {
        var draft = ReleaseManager.CreateDraftRelease(name ?? "Release " + ++_counter, "notes", null);
        if (items.Length > 0) ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate, items);
        return draft;
    }

    private Release Published(string? name = null, params ReleaseItem[] items)
    {
        var draft = Draft(name, items);
        Assert.True(ReleaseManager.PublishRelease(draft.Id).Published);
        return ReleaseManager.GetRelease(draft.Id)!;
    }

    private int AddUser(string name) =>
        UserManager.AddUser(new User { Username = name, FirstName = "F", LastName = "L", AccessLevel = AccessLevels.Physicist }, "first-pass");

    private static Units Unit(string modality, string? make = null, string? model = null) => new() { Modality = modality, Make = make, Model = model };

    private void ClearDefault()
    {
        using var c = _db.Open();
        AppSettings.Remove(c, AppSettings.DefaultReleaseId);
    }

    private static SuiteDefinition WithLayers(params OverrideLayer[] layers)
    {
        var d = new SuiteDefinition();
        d.Overrides.AddRange(layers);
        return d;
    }

    // ------------------------------------------------------------------ spec §6: rule 1, the release

    [Fact]
    public void Row_no_pin_uses_the_practice_default()
    {
        var result = ReleaseManager.ResolveFor(AddUser("nopin"), Unit("CT"));
        var assignment = Assert.IsType<SuiteAssignment>(result.Assignment);
        Assert.Equal(AssignmentSources.Default, assignment.Source);
        Assert.Equal(ReleaseManager.DefaultRelease()!.Id, assignment.Release!.Id);
        Assert.Equal(SeededVersion("CT"), assignment.SuiteVersion.Id);
        Assert.Null(assignment.Notice);
        Assert.Null(result.Notice);
        Assert.Equal("CT", assignment.Suite!.Modality);
    }

    [Fact]
    public void Row_no_signed_in_user_id_uses_the_practice_default()
    {
        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("MRI")).Assignment!;
        Assert.Equal(AssignmentSources.Default, assignment.Source);
    }

    [Fact]
    public void Row_a_user_taken_from_the_record_resolves_like_its_id()
    {
        var user = new User { UserId = AddUser("viaRecord") };
        var pinned = Published("Via record", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(user.UserId!.Value, pinned.Id);
        Assert.Equal(pinned.Id, ReleaseManager.ResolveFor(user, Unit("CT")).Assignment!.Release!.Id);
        Assert.Equal(AssignmentSources.Default, ReleaseManager.ResolveFor((User?)null, Unit("CT")).Assignment!.Source);
    }

    [Fact]
    public void Row_pin_to_a_published_release_with_the_modality_gives_that_release()
    {
        var user = AddUser("pinned");
        var version = NewVersion("CT");
        var pinned = Published("Pinned release", Item("CT", version));
        ReleaseManager.SetPin(user, pinned.Id);

        var result = ReleaseManager.ResolveFor(user, Unit("CT"));
        var assignment = result.Assignment!;
        Assert.Equal(AssignmentSources.Pin, assignment.Source);
        Assert.Equal(pinned.Id, assignment.Release!.Id);
        Assert.Equal(version, assignment.SuiteVersion.Id);
        Assert.Null(assignment.Notice);
        Assert.Null(result.Notice);
    }

    [Fact]
    public void Row_pin_to_a_retired_release_falls_back_to_the_practice_default_with_a_notice()
    {
        var user = AddUser("retiredPin");
        var pinned = Published("Old release", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(user, pinned.Id);
        Assert.True(ReleaseManager.RetireRelease(pinned.Id, confirmedPinnedUsers: true).Retired);

        var result = ReleaseManager.ResolveFor(user, Unit("CT"));
        var assignment = result.Assignment!;
        Assert.Equal(AssignmentSources.PinFallback, assignment.Source);
        Assert.Equal(ReleaseManager.DefaultRelease()!.Id, assignment.Release!.Id);
        Assert.Equal("Your pinned release 'Old release' was retired; the practice default is used.", assignment.Notice);
        Assert.Equal(assignment.Notice, result.Notice);
    }

    // ------------------------------------------------------------------ spec §6: rule 2, the suite version

    [Fact]
    public void Row_pinned_release_without_the_modality_falls_back_to_the_practice_default_item()
    {
        var user = AddUser("noMri");
        var pinned = Published("CT only", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(user, pinned.Id);

        var assignment = ReleaseManager.ResolveFor(user, Unit("MRI")).Assignment!;
        Assert.Equal(AssignmentSources.PinFallback, assignment.Source);
        Assert.Equal(ReleaseManager.DefaultRelease()!.Id, assignment.Release!.Id);
        Assert.Equal(SeededVersion("MRI"), assignment.SuiteVersion.Id);
        Assert.Equal("'CT only' has no MRI suite; the practice default is used.", assignment.Notice);
    }

    [Fact]
    public void Row_the_modality_is_normalised_from_a_legacy_spelling()
    {
        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("Mammography")).Assignment!;
        Assert.Equal(Modalities.MammoRoom, assignment.Suite!.Modality);
    }

    [Fact]
    public void Row_no_default_and_no_pin_is_not_testable_with_the_released_text()
    {
        ClearDefault();
        var result = ReleaseManager.ResolveFor(AddUser("nodefault"), Unit("CT"));
        Assert.False(result.IsTestable);
        Assert.False(result.NotSetUp);
        Assert.Null(result.Assignment);
        Assert.Equal("No test suite is released for CT. Ask an administrator.", result.DisabledReason);
    }

    [Fact]
    public void Row_default_without_the_modality_is_not_testable()
    {
        var onlyCt = Published("Only CT", Item("CT", NewVersion("CT")));
        Assert.True(ReleaseManager.SetPracticeDefault(onlyCt.Id, acknowledgedGaps: true).Changed);
        var result = ReleaseManager.ResolveFor((int?)null, Unit("Ultrasound"));
        Assert.False(result.IsTestable);
        Assert.Equal("No test suite is released for Ultrasound. Ask an administrator.", result.DisabledReason);
    }

    [Fact]
    public void Row_pin_fallback_with_no_default_is_not_testable_and_keeps_the_notice()
    {
        var user = AddUser("fallbackNone");
        var pinned = Published("Soon retired", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(user, pinned.Id);
        ReleaseManager.RetireRelease(pinned.Id, true);
        ClearDefault();

        var result = ReleaseManager.ResolveFor(user, Unit("CT"));
        Assert.False(result.IsTestable);
        Assert.Equal("No test suite is released for CT. Ask an administrator.", result.DisabledReason);
        Assert.Equal("Your pinned release 'Soon retired' was retired; the practice default is used.", result.Notice);
    }

    [Fact]
    public void Row_a_modality_that_is_not_known_is_not_testable()
    {
        var result = ReleaseManager.ResolveFor((int?)null, Unit("Telepathy"));
        Assert.False(result.IsTestable);
        Assert.Equal("No test suite is released for Telepathy. Ask an administrator.", result.DisabledReason);
    }

    // ------------------------------------------------------------------ spec §6: rule 3, overrides

    [Fact]
    public void Row_a_unit_without_make_and_model_gets_the_base()
    {
        var version = NewVersion("CT", WithLayers(new OverrideLayer { Make = "Siemens" }));
        var release = Published("Layered", Item("CT", version));
        ReleaseSetDefault(release);

        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("CT")).Assignment!;
        Assert.Null(assignment.OverrideMake);
        Assert.Null(assignment.OverrideModel);
        Assert.Equal("base", assignment.Resolved!.Scope);
    }

    [Fact]
    public void Row_a_matching_make_stamps_the_make_layer_key()
    {
        var version = NewVersion("CT", WithLayers(new OverrideLayer { Make = "Siemens" }, new OverrideLayer { Make = "Siemens", Model = "Somatom" }));
        ReleaseSetDefault(Published("Make layer", Item("CT", version)));

        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("CT", " siemens ", "Other")).Assignment!;
        Assert.Equal("Siemens", assignment.OverrideMake);
        Assert.Null(assignment.OverrideModel);
    }

    [Fact]
    public void Row_a_matching_make_and_model_stamps_both_layer_keys()
    {
        var version = NewVersion("CT", WithLayers(new OverrideLayer { Make = "Siemens" }, new OverrideLayer { Make = "Siemens", Model = "Somatom" }));
        ReleaseSetDefault(Published("Model layer", Item("CT", version)));

        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("CT", "Siemens", "SOMATOM")).Assignment!;
        Assert.Equal("Siemens", assignment.OverrideMake);
        Assert.Equal("Somatom", assignment.OverrideModel);
    }

    [Fact]
    public void Row_a_make_with_no_layer_gets_the_base()
    {
        var version = NewVersion("CT", WithLayers(new OverrideLayer { Make = "Siemens" }));
        ReleaseSetDefault(Published("No match", Item("CT", version)));
        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("CT", "GE", "Revolution")).Assignment!;
        Assert.Null(assignment.OverrideMake);
        Assert.Null(assignment.OverrideModel);
    }

    private void ReleaseSetDefault(Release release) =>
        Assert.True(ReleaseManager.SetPracticeDefault(release.Id, acknowledgedGaps: true).Changed);

    // ------------------------------------------------------------------ spec §6: rule 4, the stamp (AssignmentFor)

    [Fact]
    public void Row_report_template_comes_from_the_release()
    {
        var assignment = ReleaseManager.ResolveFor((int?)null, Unit("CT")).Assignment!;
        Assert.Equal(Release.StandardTemplate, assignment.ReportTemplate);
        Assert.Equal(assignment.Suite!.Name, assignment.SuiteName);
    }

    [Fact]
    public void AssignmentFor_a_stamped_session_gives_its_own_version_and_layers_even_after_retirement()
    {
        var version = NewVersion("CT", WithLayers(new OverrideLayer { Make = "Siemens" }));
        var release = Published("Stamped", Item("CT", version));
        ReleaseSetDefault(Published("Replacement", Item("CT", NewVersion("CT"))));
        ReleaseManager.RetireRelease(release.Id, true);
        SuiteManager.Retire(version);

        var session = new TestSession { SuiteVersionId = version, ReleaseId = release.Id, OverrideMake = "Siemens" };
        var assignment = ReleaseManager.AssignmentFor(session)!;
        Assert.Equal(version, assignment.SuiteVersion.Id);
        Assert.Equal(SuiteStates.Retired, assignment.SuiteVersion.State);
        Assert.Equal(release.Id, assignment.Release!.Id);
        Assert.Equal(AssignmentSources.Retest, assignment.Source);
        Assert.Equal("Siemens", assignment.OverrideMake);
        Assert.Equal("Siemens", assignment.Resolved!.Make);
        Assert.Equal("CT", assignment.Suite!.Modality);
        Assert.Null(assignment.Notice);

        Assert.Equal(AssignmentSources.Legacy, ReleaseManager.AssignmentFor(session, AssignmentSources.Legacy)!.Source);
    }

    [Fact]
    public void AssignmentFor_a_session_without_a_suite_version_is_null()
    {
        Assert.Null(ReleaseManager.AssignmentFor(new TestSession()));
        Assert.Null(ReleaseManager.AssignmentFor(new TestSession { SuiteVersionId = 99999 }));
    }

    [Fact]
    public void AssignmentFor_a_legacy_session_has_no_release_and_the_standard_template()
    {
        var assignment = ReleaseManager.AssignmentFor(new TestSession { SuiteVersionId = SeededVersion("CT") }, AssignmentSources.Legacy)!;
        Assert.Null(assignment.Release);
        Assert.Equal(Release.StandardTemplate, assignment.ReportTemplate);
    }

    // ------------------------------------------------------------------ spec §6: seed pending / not set up

    [Fact]
    public void Row_suites_not_set_up_yet_answers_not_set_up_when_the_tables_are_missing()
    {
        using var bare = TestDatabase.Create(includeSuites: false);
        SuiteSeeder.ResetState();
        var result = ReleaseManager.ResolveFor(1, Unit("CT"));
        Assert.True(result.NotSetUp);
        Assert.False(result.IsTestable);
        Assert.Equal("Test suites aren't set up yet. Ask an administrator.", result.DisabledReason);
        Assert.Empty(ReleaseManager.GetPins());
        Assert.Empty(ReleaseManager.PinnedUserIds(1));
    }

    [Fact]
    public void Row_seed_pending_answers_not_set_up_without_reading_suites()
    {
        using var bare = TestDatabase.Create(includeSuites: false);
        AddSession("CT");
        SuiteSeeder.ResetState();
        SuiteSeeder.PrepareStartup(desktopLifetime: false, DateTime.Now);
        Assert.True(SuiteSeeder.State.Pending);

        var result = ReleaseManager.ResolveFor(1, Unit("CT"));
        Assert.True(result.NotSetUp);
        Assert.Equal("Test suites aren't set up yet. Ask an administrator.", result.DisabledReason);
    }

    [Fact]
    public void Row_a_failed_seed_with_no_test_sessions_answers_not_set_up()
    {
        using (var c = _db.Open()) AppSettings.Remove(c, AppSettings.SuiteSeedCompleted);
        Assert.False(SuiteSeeder.State.Pending);

        var result = ReleaseManager.ResolveFor(1, Unit("CT"));

        Assert.True(result.NotSetUp);
        Assert.False(result.IsTestable);
        Assert.Equal("Test suites aren't set up yet. Ask an administrator.", result.DisabledReason);
    }

    // ------------------------------------------------------------------ spec §2.4: reports keep their targets

    [Fact]
    public void A_report_of_a_stamped_test_session_keeps_the_targets_of_tests_whose_formula_reads_them()
    {
        var definition = new SuiteDefinition
        {
            Tests = new List<SuiteTest>
            {
                new()
                {
                    Id = "kvp", Name = "kVp accuracy", Section = "Tube", Formula = "{kv} - {kv.target}", ResultUnit = "kV",
                    Inputs = new List<SuiteInput> { new() { Id = "kv", Label = "Measured kVp", Unit = "kV", Nominal = 80 } }
                },
                new()
                {
                    Id = "depth", Name = "Depth", Section = "Tube", Formula = "{depth}", ResultUnit = "cm",
                    Inputs = new List<SuiteInput> { new() { Id = "depth", Label = "Depth", Unit = "cm", Nominal = 15 } }
                }
            }
        };
        var protocol = Olympus_2.Services.TestReportService.ProtocolFor(new TestSession { SuiteVersionId = NewVersion("CT", definition) })!;
        var kvp = new TestResult { TestId = "kvp" };
        kvp.Inputs["kv"] = "81";
        var changed = new TestResult { TestId = "kvp" };
        changed.Inputs["kv"] = "91";
        changed.Inputs["kv:target"] = "90";
        var depth = new TestResult { TestId = "depth" };
        depth.Inputs["depth"] = "15.2";

        Assert.Equal(("Measured kVp", "80 kV", "81 kV"), Assert.Single(Olympus_2.Services.Reporting.Blocks.TableBlocks.ReadingRows(kvp, protocol.Find("kvp"), null)));
        Assert.Equal(("Measured kVp", "90 kV", "91 kV"), Assert.Single(Olympus_2.Services.Reporting.Blocks.TableBlocks.ReadingRows(changed, protocol.Find("kvp"), null)));
        Assert.Equal(("Depth", "", "15.2 cm"), Assert.Single(Olympus_2.Services.Reporting.Blocks.TableBlocks.ReadingRows(depth, protocol.Find("depth"), null)));
    }

    // ------------------------------------------------------------------ lifecycle: draft releases

    [Fact]
    public void A_draft_release_is_created_empty_with_the_standard_template_and_is_not_audited()
    {
        var before = AuditTrail.Recent().Count;
        var draft = ReleaseManager.CreateDraftRelease("  Spring 2027 ", "first", null);
        Assert.Equal("Spring 2027", draft.Name);
        Assert.Equal(SuiteStates.Draft, draft.State);
        Assert.Equal(Release.StandardTemplate, draft.ReportTemplate);
        Assert.Empty(ReleaseManager.GetItems(draft.Id));
        Assert.Equal(before, AuditTrail.Recent().Count);
    }

    [Fact]
    public void A_draft_release_can_be_copied_from_any_release()
    {
        var source = Published("Source", Item("CT", NewVersion("CT")), Item("MRI", SeededVersion("MRI")));
        var copy = ReleaseManager.CreateDraftRelease("Copy", null, source.Id);
        Assert.Equal(SuiteStates.Draft, copy.State);
        Assert.Equal(source.ReportTemplate, copy.ReportTemplate);
        Assert.Equal(ReleaseManager.GetItems(source.Id).Select(i => (i.Modality, i.SuiteVersionId)),
            ReleaseManager.GetItems(copy.Id).Select(i => (i.Modality, i.SuiteVersionId)));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.CreateDraftRelease("From nothing", null, 99999));
    }

    [Fact]
    public void A_release_name_is_required_and_unique()
    {
        Assert.Throws<ArgumentException>(() => ReleaseManager.CreateDraftRelease("  ", null, null));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.CreateDraftRelease(SuiteSeeder.ImportedReleaseName.ToUpperInvariant(), null, null));
        var other = Draft("Another");
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(other.Id, SuiteSeeder.ImportedReleaseName, null, Release.StandardTemplate, Array.Empty<ReleaseItem>()));
    }

    [Fact]
    public void Saving_a_draft_release_replaces_name_notes_template_and_items()
    {
        var draft = Draft("Before", Item("CT", SeededVersion("CT")));
        ReleaseManager.SaveDraftRelease(draft.Id, " After ", "n2", "standard", new[] { Item("MRI", SeededVersion("MRI")) });
        var saved = ReleaseManager.GetRelease(draft.Id)!;
        Assert.Equal("After", saved.Name);
        Assert.Equal("n2", saved.Notes);
        var item = Assert.Single(ReleaseManager.GetItems(draft.Id));
        Assert.Equal("MRI", item.Modality);
    }

    [Fact]
    public void Saving_a_draft_release_refuses_a_second_item_for_a_modality_a_draft_version_or_a_wrong_modality()
    {
        var draft = Draft();
        var twice = new[] { Item("CT", SeededVersion("CT")), Item("ct", NewVersion("CT")) };
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", twice));

        var draftVersion = NewVersion("CT", state: SuiteStates.Draft);
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", new[] { Item("CT", draftVersion) }));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", new[] { Item("MRI", SeededVersion("CT")) }));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", new[] { Item("CT", 99999) }));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", new[] { Item("Telepathy", 1) }));
        Assert.Empty(ReleaseManager.GetItems(draft.Id));
    }

    [Fact]
    public void Saving_a_draft_release_refuses_a_retired_suite_version()
    {
        var retired = NewVersion("CT", state: SuiteStates.Retired);
        var draft = Draft("No retired");

        var refused = Assert.Throws<SuiteLifecycleException>(() =>
            ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, null, "standard", new[] { Item("CT", retired) }));

        Assert.Equal("The CT item must be a published suite version of the CT suite.", refused.Message);
        Assert.Empty(ReleaseManager.GetItems(draft.Id));
    }

    [Fact]
    public void A_draft_release_is_deleted_with_its_items_but_a_published_or_retired_release_never_is()
    {
        var draft = Draft("Doomed", Item("CT", SeededVersion("CT")));
        ReleaseManager.DeleteDraftRelease(draft.Id);
        Assert.Null(ReleaseManager.GetRelease(draft.Id));
        Assert.Empty(ReleaseManager.GetItems(draft.Id));

        var published = Published("Kept", Item("CT", NewVersion("CT")));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.DeleteDraftRelease(published.Id));
        ReleaseManager.RetireRelease(published.Id, true);
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.DeleteDraftRelease(published.Id));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.DeleteDraftRelease(99999));
        Assert.NotNull(ReleaseManager.GetRelease(published.Id));
    }

    [Fact]
    public void A_published_release_is_frozen()
    {
        var published = Published("Frozen", Item("CT", NewVersion("CT")));
        Assert.Throws<SuiteLifecycleException>(() =>
            ReleaseManager.SaveDraftRelease(published.Id, "Renamed", null, "standard", new[] { Item("MRI", SeededVersion("MRI")) }));
        Assert.Equal("Frozen", ReleaseManager.GetRelease(published.Id)!.Name);
        Assert.Equal("CT", Assert.Single(ReleaseManager.GetItems(published.Id)).Modality);
    }

    // ------------------------------------------------------------------ lifecycle: publish

    [Fact]
    public void Publishing_needs_at_least_one_item()
    {
        var draft = Draft("Empty");
        var result = ReleaseManager.PublishRelease(draft.Id);
        Assert.False(result.Published);
        Assert.Single(result.Problems);
        Assert.Equal(SuiteStates.Draft, ReleaseManager.GetRelease(draft.Id)!.State);
    }

    [Fact]
    public void Publishing_refuses_an_item_whose_suite_version_was_retired_meanwhile()
    {
        var version = NewVersion("CT");
        var draft = Draft("Stale", Item("CT", version));
        SuiteManager.Retire(version);
        var result = ReleaseManager.PublishRelease(draft.Id);
        Assert.False(result.Published);
        Assert.Contains(result.Problems, p => p.Contains("CT") && p.Contains("retired"));
        Assert.Equal(SuiteStates.Draft, ReleaseManager.GetRelease(draft.Id)!.State);
    }

    [Fact]
    public void Publishing_refuses_an_item_with_a_hash_that_no_longer_matches()
    {
        var version = NewVersion("CT", hash: new string('0', 64));
        var draft = Draft("Tampered", Item("CT", version));
        var result = ReleaseManager.PublishRelease(draft.Id);
        Assert.False(result.Published);
        Assert.Contains(result.Problems, p => p.Contains("hash"));
    }

    [Fact]
    public void Publishing_freezes_the_release_records_who_and_when_and_is_audited()
    {
        var draft = Draft("To publish", Item("CT", NewVersion("CT")), Item("MRI", SeededVersion("MRI")));
        var result = ReleaseManager.PublishRelease(draft.Id);
        Assert.True(result.Published);
        Assert.Empty(result.Problems);
        var release = ReleaseManager.GetRelease(draft.Id)!;
        Assert.Equal(SuiteStates.Published, release.State);
        Assert.NotNull(release.PublishedDate);
        Assert.Equal("Admin", release.PublishedBy);
        Assert.Contains(AuditTrail.For("Release", draft.Id.ToString()), e => e.Action == "Published" && e.NewValue!.Contains("To publish"));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.PublishRelease(draft.Id));
    }

    [Fact]
    public void Draft_release_edits_are_not_audited_but_publish_and_retire_are()
    {
        var draft = Draft("Audit me", Item("CT", NewVersion("CT")));
        Assert.Empty(AuditTrail.For("Release", draft.Id.ToString()));
        ReleaseManager.PublishRelease(draft.Id);
        ReleaseManager.RetireRelease(draft.Id, false);
        var actions = AuditTrail.For("Release", draft.Id.ToString()).Select(e => e.Action).ToList();
        Assert.Contains("Published", actions);
        Assert.Contains("Retired", actions);
    }

    // ------------------------------------------------------------------ lifecycle: retire

    [Fact]
    public void Retiring_a_published_release_with_no_pins_retires_it()
    {
        var published = Published("Retire me", Item("CT", NewVersion("CT")));
        var result = ReleaseManager.RetireRelease(published.Id, confirmedPinnedUsers: false);
        Assert.True(result.Retired);
        Assert.False(result.IsPracticeDefault);
        Assert.Empty(result.PinnedUserIds);
        var release = ReleaseManager.GetRelease(published.Id)!;
        Assert.Equal(SuiteStates.Retired, release.State);
        Assert.Equal("Admin", release.RetiredBy);
        Assert.NotNull(release.RetiredDate);
    }

    [Fact]
    public void Retiring_the_practice_default_is_refused()
    {
        var result = ReleaseManager.RetireRelease(ReleaseManager.DefaultRelease()!.Id, confirmedPinnedUsers: true);
        Assert.False(result.Retired);
        Assert.True(result.IsPracticeDefault);
        Assert.Equal(SuiteStates.Published, ReleaseManager.DefaultRelease()!.State);
    }

    [Fact]
    public void Retiring_a_release_with_pinned_users_waits_for_confirmation_and_lists_them()
    {
        var a = AddUser("pinA");
        var b = AddUser("pinB");
        var published = Published("Pinned by two", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(a, published.Id);
        ReleaseManager.SetPin(b, published.Id);
        Assert.Equal(new[] { a, b }.OrderBy(x => x), ReleaseManager.PinnedUserIds(published.Id));

        var asked = ReleaseManager.RetireRelease(published.Id, confirmedPinnedUsers: false);
        Assert.False(asked.Retired);
        Assert.False(asked.IsPracticeDefault);
        Assert.Equal(new[] { a, b }.OrderBy(x => x), asked.PinnedUserIds);
        Assert.Equal(SuiteStates.Published, ReleaseManager.GetRelease(published.Id)!.State);

        Assert.True(ReleaseManager.RetireRelease(published.Id, confirmedPinnedUsers: true).Retired);
        Assert.Equal(SuiteStates.Retired, ReleaseManager.GetRelease(published.Id)!.State);
    }

    [Fact]
    public void Only_a_published_release_can_be_retired()
    {
        var draft = Draft("Still draft");
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.RetireRelease(draft.Id, true));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.RetireRelease(99999, true));
    }

    [Fact]
    public void A_suite_version_in_a_published_release_cannot_be_retired_until_the_release_is()
    {
        var version = NewVersion("CT");
        var published = Published("Holds version", Item("CT", version));
        Assert.Throws<SuiteLifecycleException>(() => SuiteManager.Retire(version));
        ReleaseManager.RetireRelease(published.Id, true);
        SuiteManager.Retire(version);
        Assert.Equal(SuiteStates.Retired, SuiteManager.GetVersion(version)!.State);
    }

    // ------------------------------------------------------------------ practice default and coverage warning

    [Fact]
    public void Coverage_gaps_list_modalities_with_units_but_no_item_with_their_unit_counts()
    {
        _db.AddSiteAndUnit();
        var site = EquipmentManager.GetSites().Single();
        foreach (var (modality, serial) in new[] { (Modalities.MammoRoom, "M1"), (Modalities.MammoRoom, "M2"), ("Mammography", "M3"), (Modalities.FluoroRoom, "F1"), (Modalities.CT, "C1") })
            EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "X", Model = "Y", SerialNumber = serial });
        var release = Published("Gaps", Item("CT", NewVersion("CT")), Item(Modalities.XRayRoom, SeededVersion(Modalities.XRayRoom)));

        var gaps = ReleaseManager.CoverageGaps(release.Id);
        Assert.Equal(new[] { Modalities.FluoroRoom, Modalities.MammoRoom }, gaps.Select(g => g.Modality));
        Assert.Equal(1, gaps.Single(g => g.Modality == Modalities.FluoroRoom).ActiveUnitCount);
        Assert.Equal(3, gaps.Single(g => g.Modality == Modalities.MammoRoom).ActiveUnitCount);
        Assert.Empty(ReleaseManager.CoverageGaps(ReleaseManager.DefaultRelease()!.Id));
    }

    [Fact]
    public void Setting_the_practice_default_with_gaps_changes_nothing_until_acknowledged_and_the_answer_is_audited()
    {
        var site = _db.AddSiteAndUnit().Site;
        EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = Modalities.MammoRoom, Make = "X", Model = "Y", SerialNumber = "M1" });
        var original = ReleaseManager.DefaultRelease()!.Id;
        var narrow = Published("Narrow", Item("CT", NewVersion("CT")));

        var asked = ReleaseManager.SetPracticeDefault(narrow.Id, acknowledgedGaps: false);
        Assert.False(asked.Changed);
        Assert.Contains(asked.Gaps, g => g.Modality == Modalities.MammoRoom && g.ActiveUnitCount == 1);
        Assert.Equal(original, ReleaseManager.DefaultRelease()!.Id);

        var done = ReleaseManager.SetPracticeDefault(narrow.Id, acknowledgedGaps: true);
        Assert.True(done.Changed);
        Assert.Equal(narrow.Id, ReleaseManager.DefaultRelease()!.Id);
        var entries = AuditTrail.For("PracticeDefaultRelease", "default");
        Assert.Contains(entries, e => e.Field == "ReleaseID" && e.OldValue == original.ToString() && e.NewValue == narrow.Id.ToString());
        Assert.Contains(entries, e => e.Field == "CoverageGapsAcknowledged" && e.NewValue!.Contains(Modalities.MammoRoom));
    }

    [Fact]
    public void Setting_a_release_with_full_coverage_as_the_practice_default_needs_no_acknowledgement()
    {
        var full = Published("Full", Modalities.All.Select(m => Item(m, SeededVersion(m))).ToArray());
        var result = ReleaseManager.SetPracticeDefault(full.Id, acknowledgedGaps: false);
        Assert.True(result.Changed);
        Assert.Empty(result.Gaps);
        Assert.Equal(full.Id, ReleaseManager.DefaultRelease()!.Id);
        Assert.DoesNotContain(AuditTrail.For("PracticeDefaultRelease", "default"), e => e.Field == "CoverageGapsAcknowledged");
    }

    [Fact]
    public void Only_a_published_release_can_become_the_practice_default()
    {
        var draft = Draft("Draft default", Item("CT", NewVersion("CT")));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SetPracticeDefault(draft.Id, true));
        var retired = Published("Retired default", Item("CT", NewVersion("CT")));
        ReleaseManager.RetireRelease(retired.Id, true);
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SetPracticeDefault(retired.Id, true));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SetPracticeDefault(99999, true));
    }

    // ------------------------------------------------------------------ pins

    [Fact]
    public void A_pin_is_set_replaced_listed_cleared_and_audited()
    {
        var user = AddUser("pinUser");
        var first = Published("First", Item("CT", NewVersion("CT")));
        var second = Published("Second", Item("CT", NewVersion("CT")));
        ReleaseManager.SetPin(user, first.Id);
        ReleaseManager.SetPin(user, second.Id);

        var pin = Assert.Single(ReleaseManager.GetPins());
        Assert.Equal(user, pin.UserId);
        Assert.Equal(second.Id, pin.ReleaseId);
        Assert.Equal("Admin", pin.PinnedBy);

        ReleaseManager.ClearPin(user);
        Assert.Null(ReleaseManager.GetPin(user));
        Assert.Empty(ReleaseManager.GetPins());
        ReleaseManager.ClearPin(user);

        var entries = AuditTrail.For("UserReleasePin", user.ToString());
        Assert.Contains(entries, e => e.Action == AuditTrail.Created && e.NewValue == first.Id.ToString());
        Assert.Contains(entries, e => e.Action == AuditTrail.Changed && e.OldValue == first.Id.ToString() && e.NewValue == second.Id.ToString());
        Assert.Single(entries, e => e.Action == AuditTrail.Deleted);
    }

    [Fact]
    public void A_user_can_only_be_pinned_to_a_published_release()
    {
        var user = AddUser("badPin");
        var draft = Draft("Draft pin", Item("CT", NewVersion("CT")));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SetPin(user, draft.Id));
        Assert.Throws<SuiteLifecycleException>(() => ReleaseManager.SetPin(user, 99999));
        Assert.Null(ReleaseManager.GetPin(user));
    }

    [Fact]
    public void A_pin_to_a_draft_or_missing_release_is_ignored_when_resolving()
    {
        var user = AddUser("ghostPin");
        using (var c = _db.Open())
            Db.Execute(c, "INSERT INTO UserReleasePins (UserID, ReleaseID) VALUES ($u, 99999)", ("$u", user));
        var assignment = ReleaseManager.ResolveFor(user, Unit("CT")).Assignment!;
        Assert.Equal(AssignmentSources.Default, assignment.Source);
        Assert.Null(assignment.Notice);
    }

    // ------------------------------------------------------------------ access

    [Fact]
    public void Every_release_write_needs_an_administrator()
    {
        var draft = Draft("Guarded", Item("CT", NewVersion("CT")));
        var published = Published("Guarded published", Item("CT", NewVersion("CT")));
        var user = AddUser("guardUser");
        ReleaseManager.SetPin(user, published.Id);
        GlobalConfig.currentUser = new User { Username = "phys", AccessLevel = AccessLevels.Physicist };

        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.CreateDraftRelease("Nope", null, null));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.SaveDraftRelease(draft.Id, "Nope", null, "standard", Array.Empty<ReleaseItem>()));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.DeleteDraftRelease(draft.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.PublishRelease(draft.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.RetireRelease(published.Id, true));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.SetPracticeDefault(published.Id, true));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.SetPin(user, published.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ReleaseManager.ClearPin(user));

        // Reading and resolving stay open: a physicist runs the suites.
        Assert.True(ReleaseManager.ResolveFor(user, Unit("CT")).IsTestable);
        Assert.NotEmpty(ReleaseManager.GetPins());
    }
}
