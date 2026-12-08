using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>Standard findings: storage and audit, the starter set seeded once, the picker's order and the text it inserts.</summary>
public class StandardFindingsTests
{
    private static StandardFinding Entry(string title, string? modality = null, string? pattern = null, bool active = true,
        string finding = "Found it.", string? recommendation = "Fix it.") =>
        new() { Title = title, Finding = finding, Recommendation = recommendation, Modality = modality, TestPattern = pattern, IsActive = active };

    [Fact]
    public void An_entry_is_added_edited_retired_and_audited()
    {
        using var db = TestDatabase.Create();
        var added = StandardFindings.Save(Entry("  HVL low  ", Modalities.XRayRoom.ToUpperInvariant(), "hvl", recommendation: "  "));
        Assert.NotNull(added.Id);
        var stored = StandardFindings.Get(added.Id!.Value)!;
        Assert.Equal("HVL low", stored.Title);
        Assert.Equal(Modalities.XRayRoom, stored.Modality);               // the listed spelling
        Assert.Null(stored.Recommendation);

        StandardFindings.Save(stored with { Finding = "The HVL was low.", Recommendation = "Add filtration." });
        StandardFindings.SetActive(added.Id.Value, false);

        Assert.DoesNotContain(StandardFindings.List(), e => e.Id == added.Id);
        var retired = Assert.Single(StandardFindings.List(includeRetired: true));
        Assert.False(retired.IsActive);
        Assert.Equal("Add filtration.", retired.Recommendation);

        var audit = AuditTrail.For(StandardFindings.AuditEntity, added.Id.Value.ToString());
        Assert.Contains(audit, a => a.Action == AuditTrail.Created);
        Assert.Contains(audit, a => a.Field == "Finding" && a.NewValue == "The HVL was low.");
        Assert.Contains(audit, a => a.Field == "Active" && a.OldValue == "Yes" && a.NewValue == "No");
    }

    [Fact]
    public void An_entry_needs_a_title_a_finding_and_a_known_modality_and_a_client_cannot_save_one()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => StandardFindings.Save(Entry(" ")));
        Assert.Throws<ArgumentException>(() => StandardFindings.Save(Entry("Title", finding: "")));
        Assert.Throws<ArgumentException>(() => StandardFindings.Save(Entry("Title", modality: "Telescope")));

        var client = TestUsers.AddAccount("client1", AccessLevels.Client);
        GlobalConfig.currentUser = client;
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => StandardFindings.Save(Entry("Title")));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
        Assert.Empty(StandardFindings.List(includeRetired: true));
    }

    private static void MakeAppSettings(TestDatabase db)
    {
        using var c = db.Open();
        Db.Execute(c, "CREATE TABLE IF NOT EXISTS AppSettings (Key TEXT NOT NULL PRIMARY KEY, Value TEXT, Uid TEXT)");
    }

    [Fact]
    public void The_starter_set_is_seeded_once_into_an_empty_table_only()
    {
        using var db = TestDatabase.Create();
        MakeAppSettings(db);
        StandardFindings.Enabled = true;
        try
        {
            Assert.Equal(StandardFindings.StarterSet.Count, StandardFindings.Seed());
            Assert.InRange(StandardFindings.StarterSet.Count, 10, 20);
            Assert.Equal("1", AppSettings.Get(StandardFindings.SeedMarker));
            var seeded = StandardFindings.List();
            Assert.Equal(StandardFindings.StarterSet.Count, seeded.Count);

            // The same Uid on every installation: computed from the entry's seed key.
            var first = StandardFindings.StarterSet[0];
            Assert.Equal(SyncStore.Seeded("StandardFindings", first.Key),
                Db.Query("SELECT Uid FROM StandardFindings WHERE Title = $t", r => r.Str(0), ("$t", first.Title)).Single());

            // Once: a second run adds nothing, even after every entry was removed.
            Assert.Equal(0, StandardFindings.Seed());
            using (var c = db.Open()) Db.Execute(c, "DELETE FROM StandardFindings");
            Assert.Equal(0, StandardFindings.Seed());
            Assert.Empty(StandardFindings.List(includeRetired: true));

        }
        finally
        {
            StandardFindings.Enabled = false;
        }
    }

    [Fact]
    public void A_table_that_already_holds_entries_gets_no_starter_set_but_the_marker()
    {
        using var db = TestDatabase.Create();
        MakeAppSettings(db);
        StandardFindings.Save(Entry("Our own"));
        StandardFindings.Enabled = true;
        try
        {
            Assert.Equal(0, StandardFindings.Seed());
            Assert.Equal("1", AppSettings.Get(StandardFindings.SeedMarker));
            Assert.Equal("Our own", Assert.Single(StandardFindings.List()).Title);
        }
        finally
        {
            StandardFindings.Enabled = false;
        }
    }

    [Fact]
    public void Without_the_settings_table_nothing_is_seeded()
    {
        using var db = TestDatabase.Create();
        StandardFindings.Enabled = true;
        try
        {
            Assert.Equal(0, StandardFindings.Seed());
            Assert.Empty(StandardFindings.List());
        }
        finally
        {
            StandardFindings.Enabled = false;
        }
    }

    [Theory]
    [InlineData("kvp", "Tube voltage", true)]                    // by suite test id
    [InlineData("kvp@tube2", "Tube voltage", true)]              // a for-each instance by its base id
    [InlineData("t9", "kVp accuracy", true)]                     // by the test's name, ignoring case
    [InlineData("t9", "Half-value layer", true)]                 // the second term
    [InlineData("t9", "Uniformity", false)]
    public void A_test_matches_by_id_or_name(string testId, string testName, bool expected) =>
        Assert.Equal(expected, StandardFindings.MatchesTest(Entry("x", pattern: "KVP; half-value"), testId, testName));

    [Fact]
    public void An_entry_without_a_pattern_matches_no_test() =>
        Assert.False(StandardFindings.MatchesTest(Entry("x"), "kvp", "kVp accuracy"));

    [Fact]
    public void Entries_for_the_test_come_first_then_the_rest_for_the_modality()
    {
        var entries = new[]
        {
            Entry("Zeta generic"),
            Entry("Beta CT noise", Modalities.CT, "noise"),
            Entry("Alpha MRI ghosting", Modalities.MRI, "noise"),
            Entry("Gamma any noise", null, "noise"),
            Entry("Delta retired noise", null, "noise", active: false),
            Entry("Alpha CT other", Modalities.CT, "uniformity"),
        };
        var ordered = StandardFindings.Ordered(entries, Modalities.CT, e => StandardFindings.MatchesTest(e, "n1", "Image noise"));
        Assert.Equal(new[] { "Beta CT noise", "Gamma any noise", "Alpha CT other", "Zeta generic" }, ordered.Select(x => x.Entry.Title));
        Assert.Equal(new[] { true, true, false, false }, ordered.Select(x => x.Matches));
    }

    [Fact]
    public void The_inserted_text_is_the_finding_then_the_recommendation_appended_on_a_new_line()
    {
        var entry = Entry("x", finding: " Output low. ", recommendation: " Call service. ");
        Assert.Equal("Output low.\nRecommendation: Call service.", StandardFindings.TextOf(entry));
        Assert.Equal("Output low.", StandardFindings.TextOf(entry with { Recommendation = null }));
        Assert.Equal("Seen twice.\nOutput low.\nRecommendation: Call service.", StandardFindings.Append("Seen twice.  \n", entry));
        Assert.Equal(StandardFindings.TextOf(entry), StandardFindings.Append("  ", entry));
    }

    private static TestProtocol Protocol() => new()
    {
        UnitType = Modalities.XRayRoom, Name = "X-ray survey",
        Tests =
        [
            new TestDefinition
            {
                Id = "kvp", Name = "kVp accuracy", Section = "Generator", Method = TestMethods.Value, Decimals = 1,
                Limits = new TestLimits { Max = 5 }, Inputs = [new TestInput { Id = "err", Label = "Error" }]
            }
        ]
    };

    [AvaloniaFact]
    public void A_failed_tests_card_offers_its_standard_findings_first_and_inserting_one_appends_to_its_notes()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        StandardFindings.Save(Entry("Any display", pattern: "display"));
        StandardFindings.Save(Entry("kVp out", pattern: "kvp", finding: "kVp was out.", recommendation: "Calibrate the generator."));
        StandardFindings.Save(Entry("CT only", Modalities.CT));
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Protocol());
        var test = editor.Tests.Single();
        test.Notes = "Checked twice.";

        Assert.False(test.ShowFindingPicker);                                    // not failed yet
        test.Inputs[0].Value = "9";
        Assert.True(test.IsFail);
        Assert.True(test.ShowFindingPicker);
        Assert.True(editor.ShowSessionFindingPicker);

        test.FindingPicker.Refresh();
        Assert.Equal(new[] { "kVp out", "Any display" }, test.FindingPicker.Rows.Select(r => r.Title)); // CT only: another modality
        Assert.True(test.FindingPicker.Rows[0].IsMatch);
        test.FindingPicker.Filter = "display";
        Assert.Equal("Any display", Assert.Single(test.FindingPicker.Rows).Title);
        test.FindingPicker.Filter = "nothing like it";
        Assert.True(test.FindingPicker.NoMatches);
        test.FindingPicker.Filter = null;

        var closed = false;
        test.FindingPicker.Inserted += (_, _) => closed = true;
        test.FindingPicker.InsertCommand.Execute(test.FindingPicker.Rows[0]);
        Assert.Equal("Checked twice.\nkVp was out.\nRecommendation: Calibrate the generator.", test.Notes);
        Assert.True(test.ShowNotes);
        Assert.True(closed);

        editor.SessionFindingPicker.Refresh();
        Assert.Equal("kVp out", editor.SessionFindingPicker.Rows[0].Title);       // matches a failed test
        editor.SessionFindingPicker.InsertCommand.Execute(editor.SessionFindingPicker.Rows[1]);
        Assert.Equal("Found it.\nRecommendation: Fix it.", editor.SessionNotes);
        Assert.Equal(test.Notes, test.ToResult().Notes);                         // saved with the test's result
    }

    [AvaloniaFact]
    public void A_read_only_session_shows_no_picker()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, Protocol(), readOnly: true);
        var test = editor.Tests.Single();
        test.Inputs[0].Value = "9";
        Assert.False(test.ShowFindingPicker);
        Assert.False(editor.ShowSessionFindingPicker);
    }

    [AvaloniaFact]
    public async Task The_dialog_adds_an_entry_and_retiring_it_hides_it_unless_retired_ones_are_shown()
    {
        using var db = TestDatabase.Create();
        var dialog = new StandardFindingsViewModel(null);
        await dialog.Reload();
        Assert.True(dialog.HasNoEntries);

        dialog.SaveCommand.Execute(null);
        Assert.True(dialog.HasValidationMessage);                                 // no title

        dialog.EditTitle = "Collimation";
        dialog.EditFinding = "Light field misaligned.";
        dialog.EditModality = Modalities.XRayRoom;
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.False(dialog.HasValidationMessage, dialog.ValidationMessage);
        Assert.False(dialog.IsNew);
        Assert.Equal("Collimation", Assert.Single(dialog.Rows).Title);
        Assert.Same(dialog.Rows[0], dialog.Selected);

        dialog.EditActive = false;
        await dialog.SaveCommand.ExecuteAsync(null);
        Assert.Empty(dialog.Rows);
        Assert.True(dialog.HasNoEntries);
        dialog.ShowRetired = true;
        Assert.True(Assert.Single(dialog.Rows).IsRetired);
        Assert.Equal(Modalities.XRayRoom, StandardFindings.List(includeRetired: true).Single().Modality);

        dialog.AddCommand.Execute(null);
        Assert.True(dialog.IsNew);
        Assert.Null(dialog.EditTitle);
    }
}
