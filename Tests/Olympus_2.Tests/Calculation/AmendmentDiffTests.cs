using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Calculation;

/// <summary>The amendment diff (<see cref="AmendmentDiff"/>): an amended signed test's changes, rebuilt from audit entries.</summary>
public class AmendmentDiffTests
{
    private static readonly DateTime Signed = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime First = new(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Second = new(2026, 3, 9, 15, 30, 0, DateTimeKind.Utc);
    private long _id;

    private AuditEntry Entry(DateTime at, string entity, string entityId, string action, string? field, string? old, string? now, string user = "jsmith") =>
        new(++_id, at, user, entity, entityId, action, field, old, now);

    private IEnumerable<AuditEntry> Amendment(DateTime at, int from, int to, string reason, string user = "jsmith")
    {
        yield return Entry(at, "TestSession", "7", AuditTrail.Amended, "Version", from.ToString(), to.ToString(), user);
        yield return Entry(at, "TestSession", "7", AuditTrail.Amended, "Reason", null, reason, user);
    }

    private AuditEntry Result(DateTime at, string testId, string field, string? old, string? now, string user = "jsmith") =>
        Entry(at, "TestResult", "7/" + testId, AuditTrail.Changed, field, old, now, user);

    /// <summary>Saves before signing (not amendments), the signature, then two amendments.</summary>
    private List<AuditEntry> History()
    {
        var list = new List<AuditEntry>
        {
            Entry(Signed.AddDays(-1), "TestSession", "7", AuditTrail.Created, null, null, "Unit S/N 1"),
            Result(Signed.AddHours(-2), "kvp", "Status", "Incomplete", "Fail"),
            Entry(Signed, "TestSession", "7", AuditTrail.Signed, null, null, "Dr Test, DABR"),
            Result(First, "kvp", "Status", "Fail", "Pass"),
            Result(First, "kvp", "Inputs", """{"kv#1":"80","kv#2":"91"}""", """{"kv#1":"80","kv#2":"81"}"""),
            Result(First, "hvl", "Notes", null, "Re-measured with the new filter"),
            Entry(First, "TestSession", "7", AuditTrail.Changed, "OverallResult", "Fail", "Pass"),
        };
        list.AddRange(Amendment(First, 1, 2, "Transcription error in kV reading 2"));
        list.Add(Result(Second, "hvl", "Notes", "Re-measured with the new filter", null, "mlee"));
        list.Add(Result(Second, "hvl", "ResultValue", "2.9", "3.1", "mlee"));
        list.AddRange(Amendment(Second, 2, 3, "Wrong filter recorded", "mlee"));
        return list;
    }

    private static readonly (string, string)[] Tests = { ("kvp", "kVp accuracy"), ("hvl", "Half-value layer") };

    [Fact]
    public void The_amendments_are_read_with_their_versions_users_and_reasons()
    {
        var amendments = AmendmentDiff.Amendments(History());

        Assert.Equal(new[] { (1, 2), (2, 3) }, amendments.Select(a => (a.FromVersion, a.ToVersion)));
        Assert.Equal(new[] { "jsmith", "mlee" }, amendments.Select(a => a.UserName));
        Assert.Equal("Transcription error in kV reading 2", amendments[0].Reason);
        Assert.Equal(Second, amendments[1].At);
    }

    [Fact]
    public void The_signed_version_against_the_current_one_lists_each_reading_status_and_note_changed()
    {
        var changes = AmendmentDiff.Between(History(), 1, 3, Tests);

        // The test session's own fields first, then the tests in the session's order; the saves before signing are not amendments.
        Assert.Equal(new[] { "Test session", "kVp accuracy", "kVp accuracy", "Half-value layer" }, changes.Select(c => c.TestName));
        var overall = changes[0];
        Assert.True(overall.IsSessionField);
        Assert.True(overall.IsStatus);
        Assert.Equal(("Overall result", "Fail", "Pass"), (overall.Item, overall.Before, overall.After));

        var status = changes.Single(c => c.TestId == "kvp" && c.Item == "Status");
        Assert.Equal(("Fail", "Pass", 2), (status.Before, status.After, status.ChangedIn.ToVersion));
        var reading = changes.Single(c => c.Item.StartsWith("Reading", StringComparison.Ordinal));
        Assert.Equal(("Reading kv #2", "91", "81"), (reading.Item, reading.Before, reading.After));

        // The note added in version 2 and cleared in version 3 is no difference; the HVL value changed in version 3 by mlee.
        Assert.DoesNotContain(changes, c => c.Item == "Notes");
        var hvl = changes.Single(c => c.TestId == "hvl");
        Assert.Equal(("Result", "2.9", "3.1", "mlee"), (hvl.Item, hvl.Before, hvl.After, hvl.ChangedIn.UserName));
    }

    [Fact]
    public void Any_two_versions_can_be_compared_in_either_order()
    {
        var firstOnly = AmendmentDiff.Between(History(), 1, 2, Tests);
        var note = firstOnly.Single(c => c.Item == "Notes");
        Assert.Equal((null, "Re-measured with the new filter"), (note.Before, note.After));
        Assert.DoesNotContain(firstOnly, c => c.Item == "Result");

        var secondOnly = AmendmentDiff.Between(History(), 3, 2, Tests);
        Assert.Equal(new[] { "Notes", "Result" }, secondOnly.Select(c => c.Item));
        Assert.Equal(new[] { 3 }, AmendmentDiff.AmendmentsBetween(History(), 3, 2).Select(a => a.ToVersion));
        Assert.Empty(AmendmentDiff.Between(History(), 2, 2, Tests));
    }

    [Fact]
    public void A_test_added_or_removed_by_an_amendment_is_one_line_and_added_then_removed_is_none()
    {
        var list = new List<AuditEntry>
        {
            Entry(First, "TestResult", "7/new", AuditTrail.Created, "TestName", null, "Focal spot"),
            Entry(First, "TestResult", "7/old", AuditTrail.Deleted, "TestName", "Collimation", null),
            Entry(First, "TestResult", "7/temp", AuditTrail.Created, "TestName", null, "Temporary"),
        };
        list.AddRange(Amendment(First, 1, 2, "Suite changed"));
        list.Add(Result(Second, "new", "Status", "Incomplete", "Pass"));
        list.Add(Entry(Second, "TestResult", "7/temp", AuditTrail.Deleted, "TestName", "Temporary", null));
        list.AddRange(Amendment(Second, 2, 3, "Tidy up"));

        var changes = AmendmentDiff.Between(list, 1, 3);

        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, c => c.TestName == "Focal spot" && c.Item == AmendmentDiff.TestItem && c.After == AmendmentDiff.Added);
        Assert.Contains(changes, c => c.TestName == "Collimation" && c.Before == AmendmentDiff.Included && c.After == AmendmentDiff.Removed);
    }

    [Fact]
    public void Entries_of_another_test_session_or_without_a_test_are_left_out()
    {
        var list = History();
        list.Add(Entry(First, "TestResult", "", AuditTrail.Changed, "Status", "Fail", "Pass"));   // synced from another computer: no link
        list.Add(Entry(First, "TestIssue", "3", AuditTrail.Changed, "ResolvedDate", null, "2026-03-05"));

        Assert.Equal(AmendmentDiff.Between(History(), 1, 3, Tests).Count, AmendmentDiff.Between(list, 1, 3, Tests).Count);
    }

    [Theory]
    [InlineData("kv#2", "Reading kv #2")]
    [InlineData("kv", "Input kv")]
    [InlineData("a#b", "Input a#b")]
    [InlineData(":markedNotPerformed", "Marked not performed")]
    [InlineData(":strictLimits", "Strict limits")]
    [InlineData(":custom", "custom")]
    public void A_reading_key_reads_as_its_input_and_reading_number(string key, string expected) =>
        Assert.Equal(expected, AmendmentDiff.ReadingLabel(key));
}
