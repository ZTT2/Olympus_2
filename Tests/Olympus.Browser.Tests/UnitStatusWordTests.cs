using Olympus.Browser.ViewModels;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Tests;

public sealed class UnitStatusWordTests
{
    private static readonly DateOnly Today = new(2026, 12, 15);

    [Theory]
    [InlineData(UnitDueState.NeverTested, null, "Never tested", "No completed test on record")]
    [InlineData(UnitDueState.Overdue, -1, "Overdue", "1 day overdue, since 14 Dec 2026")]
    [InlineData(UnitDueState.DueSoon, 0, "Due in 30 days", "Due today")]
    [InlineData(UnitDueState.DueSoon, 30, "Due in 30 days", "Due in 30 days, on 14 Jan 2027")]
    [InlineData(UnitDueState.UpToDate, 31, "Current", "Next due 15 Jan 2027")]
    [InlineData(UnitDueState.NotScheduled, null, "Not scheduled", "No test interval is set")]
    [InlineData(UnitDueState.Retired, null, "Retired", "No more tests are due")]
    public void A_due_state_reads_as_the_glossary_word_and_a_sentence(string state, int? days, string word, string detail)
    {
        var status = UnitStatusWord.Of(state, days is { } d ? Today.AddDays(d) : null, Today);
        Assert.Equal((word, detail), (status.Word, status.Detail));
    }

    [Theory]
    [InlineData("2026-12-15 09:05:00", "09:05")]
    [InlineData("2026-11-08 14:05:00", "8 Nov, 14:05")]
    [InlineData("2025-11-08 14:05:00", "8 Nov 2025, 14:05")]
    [InlineData("not a time", "not a time")]
    public void A_message_time_is_as_short_as_it_can_be(string stamp, string text) =>
        Assert.Equal(text, PageFormat.Time(stamp, new DateTime(2026, 12, 15, 12, 0, 0)));
}
