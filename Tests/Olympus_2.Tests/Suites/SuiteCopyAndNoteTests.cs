
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.10 (start a suite from another suite) and SUI.11 (the change note written from the diff).</summary>
public sealed class SuiteCopyAndNoteTests : AdminDatabaseTests
{
    private static int PublishedCt()
    {
        var ct = SuiteManager.GetSuiteByModality("CT")!;
        var published = SuiteManager.GetLatestPublished(ct.Id);
        if (published is not null) return published.Id;
        var draft = SuiteManager.GetDraft(ct.Id) ?? SuiteManager.CreateDraft(ct.Id, null);
        var d = new SuiteDefinition();
        d.Tests.Add(new SuiteTest { Id = "t1", Name = "One", Kind = SuiteTest.Checklist });
        SuiteManager.SaveDraft(draft.Id, d);
        var result = SuiteManager.Publish(draft.Id, "First", SuiteValidator.Validate(d, null, null, "CT", null).Select(p => p.Code).ToList());
        Assert.True(result.Published);
        return draft.Id;
    }

    [Fact]
    public void A_new_suite_can_start_as_a_copy_of_another_suites_version()
    {
        var source = PublishedCt();
        // Every modality has a suite in the seeded database: use another modality's suite without its draft.
        var suite = SuiteManager.GetSuites().First(s => s.Modality != "CT");
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);

        Assert.Contains(SuiteCopy.Sources(), s => s.Version.Id == source);
        var draft = SuiteCopy.CreateDraftFrom(suite.Id, source);

        Assert.Equal(SuiteStates.Draft, draft.State);
        Assert.Null(draft.BasedOnVersionId);
        Assert.Equal(SuiteManager.GetVersion(source)!.Definition, draft.Definition);
        Assert.StartsWith("Copied from ", draft.Source);
        Assert.Throws<SuiteLifecycleException>(() => SuiteCopy.CreateDraftFrom(suite.Id, source));
    }

    [Fact]
    public void A_copy_from_the_same_suite_is_based_on_that_version()
    {
        var source = PublishedCt();
        var ct = SuiteManager.GetSuiteByModality("CT")!;
        if (SuiteManager.GetDraft(ct.Id) is { } existing) SuiteManager.DeleteDraft(existing.Id);
        var draft = SuiteCopy.CreateDraftFrom(ct.Id, source);
        Assert.Equal(source, draft.BasedOnVersionId);
    }

    private static SuiteTest Numeric(string id, string name, string max) =>
        new() { Id = id, Name = name, Formula = "1", Limits = new SuiteLimits { Max = max } };

    [Fact]
    public void The_note_spells_out_added_tests_and_limit_values()
    {
        var older = new SuiteDefinition { Tests = { Numeric("kvp", "kVp accuracy", "5"), Numeric("noise", "Noise", "10") } };
        var newer = new SuiteDefinition { Tests = { Numeric("kvp", "kVp accuracy", "3"), Numeric("noise", "Noise", "10"), Numeric("mtf", "MTF", "1"), Numeric("hvl", "HVL", "2") } };
        newer.Tests[1].Formula = "2";

        var note = SuiteChangeNote.Draft(SuiteDiff.Compare(older, newer), older, newer);

        Assert.StartsWith("2 tests added (MTF; HVL)", note);
        Assert.Contains("kVp accuracy: limit max 5 → 3", note);
        Assert.Contains("formula changed: Noise", note);
    }

    [Fact]
    public void A_first_version_and_an_unchanged_draft_get_short_notes()
    {
        var d = new SuiteDefinition { Tests = { Numeric("a", "A", "1") } };
        Assert.Equal("First version: 1 test", SuiteChangeNote.Draft(SuiteDiff.Compare(new SuiteDefinition(), d), new SuiteDefinition(), d));
        Assert.Equal("No changes to the tests", SuiteChangeNote.Draft(SuiteDiff.Compare(d, d), d, d));
    }
}
