using System.Text;
using Olympus.Sync.Contracts.Calendar;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>The calendar file writer (RFC 5545) and the entries Export to Calendar makes from tasks and due dates.</summary>
public class IcsWriterTests
{
    private static readonly DateTime Stamp = new(2026, 12, 8, 15, 30, 0, DateTimeKind.Utc);

    private static string[] Lines(string ics) => ics.Split("\r\n");

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b;c", @"a\,b\;c")]
    [InlineData(@"back\slash", @"back\\slash")]
    [InlineData("line one\r\nline two\nthree", @"line one\nline two\nthree")]
    [InlineData("", "")]
    public void Text_is_escaped(string text, string expected) => Assert.Equal(expected, IcsWriter.Escape(text));

    [Fact]
    public void A_short_line_is_not_folded_and_ends_in_crlf() => Assert.Equal("SUMMARY:Hi\r\n", IcsWriter.Fold("SUMMARY:Hi"));

    [Fact]
    public void A_long_line_is_folded_at_75_octets_with_a_leading_space()
    {
        var line = "DESCRIPTION:" + new string('x', 200);

        var folded = IcsWriter.Fold(line);

        var parts = folded.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.True(parts.Length > 2);
        Assert.All(parts, p => Assert.True(Encoding.UTF8.GetByteCount(p) <= IcsWriter.MaxLineOctets, p));
        Assert.All(parts.Skip(1), p => Assert.StartsWith(" ", p));
        Assert.Equal(75, Encoding.UTF8.GetByteCount(parts[0]));
        Assert.Equal(line, string.Concat(parts.Select((p, i) => i == 0 ? p : p[1..])));   // unfolding gives the line back
    }

    [Fact]
    public void Folding_never_splits_a_multi_byte_character()
    {
        var line = "SUMMARY:" + string.Concat(Enumerable.Repeat("µGy é 😀 ", 30));

        var parts = IcsWriter.Fold(line).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.All(parts, p => Assert.True(Encoding.UTF8.GetByteCount(p) <= IcsWriter.MaxLineOctets));
        Assert.Equal(line, string.Concat(parts.Select((p, i) => i == 0 ? p : p[1..])));
        Assert.DoesNotContain(parts, p => p.Length > 0 && char.IsHighSurrogate(p[^1]));
    }

    [Fact]
    public void An_all_day_entry_uses_dates_and_ends_the_next_day()
    {
        var ics = IcsWriter.Build(new[] { new IcsEvent("task-7@olympus", new DateTime(2026, 12, 10), new DateTime(2026, 12, 10), true, "Test due: Ysio") }, Stamp);

        var lines = Lines(ics);
        Assert.Contains("DTSTART;VALUE=DATE:20261210", lines);
        Assert.Contains("DTEND;VALUE=DATE:20261211", lines);
        Assert.Contains("TRANSP:TRANSPARENT", lines);
    }

    [Fact]
    public void A_timed_entry_is_written_in_utc()
    {
        var start = new DateTime(2026, 12, 10, 9, 0, 0);
        var end = new DateTime(2026, 12, 10, 10, 30, 0);

        var lines = Lines(IcsWriter.Build(new[] { new IcsEvent("task-1@olympus", start, end, false, "Survey") }, Stamp));

        var utcStart = DateTime.SpecifyKind(start, DateTimeKind.Local).ToUniversalTime();
        var utcEnd = DateTime.SpecifyKind(end, DateTimeKind.Local).ToUniversalTime();
        Assert.Contains($"DTSTART:{utcStart:yyyyMMdd'T'HHmmss}Z", lines);
        Assert.Contains($"DTEND:{utcEnd:yyyyMMdd'T'HHmmss}Z", lines);
        Assert.Contains("TRANSP:OPAQUE", lines);
    }

    [Fact]
    public void The_file_has_the_calendar_frame_stable_uids_a_stamp_and_a_sequence_that_grows_with_each_export()
    {
        var events = new[] { new IcsEvent("task-42@olympus", new DateTime(2026, 12, 10), new DateTime(2026, 12, 11), true, "A, B",
            "Test Hospital, 1 Main St", "Line 1\nLine 2") };

        var first = IcsWriter.Build(events, Stamp);
        var later = IcsWriter.Build(events, Stamp.AddHours(1));

        var lines = Lines(first);
        Assert.Equal("BEGIN:VCALENDAR", lines[0]);
        Assert.Equal("END:VCALENDAR", lines[^2]);
        Assert.Equal("", lines[^1]);
        Assert.Contains("VERSION:2.0", lines);
        Assert.Contains("PRODID:" + IcsWriter.ProductId, lines);
        Assert.Contains("UID:task-42@olympus", lines);
        Assert.Contains("DTSTAMP:20261208T153000Z", lines);
        Assert.Contains(@"SUMMARY:A\, B", lines);
        Assert.Contains(@"LOCATION:Test Hospital\, 1 Main St", lines);
        Assert.Contains(@"DESCRIPTION:Line 1\nLine 2", lines);
        Assert.Contains("UID:task-42@olympus", Lines(later));
        Assert.True(IcsWriter.Sequence(Stamp.AddHours(1)) > IcsWriter.Sequence(Stamp));
        Assert.Contains($"SEQUENCE:{IcsWriter.Sequence(Stamp)}", lines);
        Assert.DoesNotContain(first.Replace("\r\n", "", StringComparison.Ordinal), c => c == '\n');   // only CRLF line ends
    }

    // ------------------------------------------------------------- tasks and due dates to entries

    private static readonly DateTime Today = new(2026, 12, 8);

    private static Sites Site => new() { SiteID = 1, Name = "Test Hospital", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501" };

    private static Units Unit(int id, int siteId = 1) => new() { id = id, SiteID = siteId, Modality = "X-Ray", Make = "Siemens", Model = "Ysio", SerialNumber = "SN-" + id };

    private static CalendarTask Task(int id, DateTime start, DateTime end, int assignee = 1, int? unitId = null) =>
        new() { Id = id, Name = "Task " + id, StartAt = start, EndAt = end, AssignedUserId = assignee, AssignedUserName = "Pat", UnitId = unitId };

    private static DueItem Due(Units unit, DateTime? next) =>
        new(unit, "Test Hospital", 12, false, next?.AddMonths(-12), next, DueState.DueSoon, Today);

    [Fact]
    public void Tasks_become_entries_with_their_id_as_uid_all_day_when_they_run_midnight_to_midnight_and_the_site_as_location()
    {
        var tasks = new[]
        {
            Task(1, Today.AddDays(2), Today.AddDays(3), unitId: 5),
            Task(2, Today.AddDays(2).AddHours(9), Today.AddDays(2).AddHours(11))
        };
        var options = new CalendarExportOptions(CalendarExportRange.Next30Days, OnlyMyTasks: false, IncludeDueUnits: false);

        var events = CalendarExport.Events(tasks, [], [Site], [Unit(5)], new HashSet<int>(), options, Today, 1);

        Assert.Equal(new[] { "task-1@olympus", "task-2@olympus" }, events.Select(e => e.Uid));
        Assert.True(events[0].AllDay);
        Assert.False(events[1].AllDay);
        Assert.Equal("Test Hospital, 1 Main St, Anchorage, Alaska 99501", events[0].Location);   // through the linked unit
        Assert.Null(events[1].Location);
        Assert.Contains("Assigned to: Pat", events[0].Description);
    }

    [Fact]
    public void Only_my_tasks_leaves_out_other_accounts_tasks()
    {
        var tasks = new[] { Task(1, Today, Today.AddDays(1), assignee: 1), Task(2, Today, Today.AddDays(1), assignee: 2) };
        var options = new CalendarExportOptions(CalendarExportRange.Next30Days, OnlyMyTasks: true, IncludeDueUnits: false);

        var events = CalendarExport.Events(tasks, [], [], [], new HashSet<int>(), options, Today, 1);

        Assert.Equal("task-1@olympus", Assert.Single(events).Uid);
    }

    [Fact]
    public void Due_dates_in_the_range_become_all_day_test_due_entries_unless_the_unit_already_has_an_open_task()
    {
        var due = new[]
        {
            Due(Unit(1), Today.AddDays(10)),      // in range
            Due(Unit(2), Today.AddDays(60)),      // beyond 30 days
            Due(Unit(3), Today.AddDays(-5)),      // overdue: no date ahead
            Due(Unit(4), null),                   // never tested
            Due(Unit(5), Today.AddDays(12)),      // has an open task
        };
        var options = new CalendarExportOptions(CalendarExportRange.Next30Days, OnlyMyTasks: false, IncludeDueUnits: true);

        var events = CalendarExport.Events([], due, [Site], due.Select(d => d.Unit).ToList(), new HashSet<int> { 5 }, options, Today, 1);

        var entry = Assert.Single(events);
        Assert.Equal(CalendarExport.DueUid(1), entry.Uid);
        Assert.Equal("due-unit-1@olympus", entry.Uid);
        Assert.True(entry.AllDay);
        Assert.Equal(Today.AddDays(10), entry.Start);
        Assert.StartsWith(DueItem.TaskNamePrefix, entry.Summary);
        Assert.Equal("Test Hospital, 1 Main St, Anchorage, Alaska 99501", entry.Location);

        var ninety = options with { Range = CalendarExportRange.Next90Days };
        Assert.Equal(2, CalendarExport.Events([], due, [Site], due.Select(d => d.Unit).ToList(), new HashSet<int> { 5 }, ninety, Today, 1).Count);
    }

    [Theory]
    [InlineData(CalendarExportRange.Next30Days, 30)]
    [InlineData(CalendarExportRange.Next90Days, 90)]
    public void The_range_ends_that_many_days_after_today(CalendarExportRange range, int days) =>
        Assert.Equal(Today.AddDays(days), CalendarExport.LastDay(range, Today));
}
