using System.Globalization;
using System.Text;

namespace Olympus.Sync.Contracts.Calendar;

/// <summary>
/// One entry of a calendar file: an all-day entry (<see cref="Start"/> and <see cref="End"/> are days, <see cref="End"/> the day
/// after the last one) or a timed entry (local times, written in UTC). <see cref="Floating"/>: a timed entry written as clock time
/// with no zone (RFC 5545 "floating"), for a writer that does not know the practice's time zone (the calendar feed on the sync service).
/// </summary>
public sealed record IcsEvent(string Uid, DateTime Start, DateTime End, bool AllDay, string Summary,
    string? Location = null, string? Description = null, bool Floating = false);

/// <summary>
/// Writes an iCalendar file (RFC 5545) that Outlook, Google Calendar and Apple Calendar import. Each entry keeps its UID, so
/// importing a newer file updates the entries already imported instead of adding copies; every entry of one file carries the
/// same SEQUENCE, taken from the export time, so a later export always counts as the newer one.
/// </summary>
public static class IcsWriter
{
    /// <summary>The longest content line, in octets (UTF-8 bytes), before a line is folded.</summary>
    public const int MaxLineOctets = 75;

    public const string ProductId = "-//Olympus//Olympus 2//EN";

    private static readonly DateTime SequenceEpoch = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The whole file, with CRLF line ends. <paramref name="stampUtc"/> is the export time (DTSTAMP and SEQUENCE).</summary>
    public static string Build(IEnumerable<IcsEvent> events, DateTime stampUtc, string calendarName = "Olympus")
    {
        var stamp = Utc(DateTime.SpecifyKind(stampUtc, DateTimeKind.Utc));
        var sequence = Sequence(stampUtc);
        var builder = new StringBuilder();
        Line(builder, "BEGIN:VCALENDAR");
        Line(builder, "VERSION:2.0");
        Line(builder, "PRODID:" + ProductId);
        Line(builder, "CALSCALE:GREGORIAN");
        Line(builder, "METHOD:PUBLISH");
        Line(builder, "X-WR-CALNAME:" + Escape(calendarName));
        foreach (var e in events)
        {
            Line(builder, "BEGIN:VEVENT");
            Line(builder, "UID:" + e.Uid);
            Line(builder, "DTSTAMP:" + stamp);
            Line(builder, "SEQUENCE:" + sequence.ToString(CultureInfo.InvariantCulture));
            if (e.AllDay)
            {
                var end = e.End.Date > e.Start.Date ? e.End.Date : e.Start.Date.AddDays(1);
                Line(builder, "DTSTART;VALUE=DATE:" + Day(e.Start));
                Line(builder, "DTEND;VALUE=DATE:" + Day(end));
            }
            else
            {
                var end = e.End > e.Start ? e.End : e.Start;
                Line(builder, "DTSTART:" + (e.Floating ? Clock(e.Start) : Utc(ToUtc(e.Start))));
                Line(builder, "DTEND:" + (e.Floating ? Clock(end) : Utc(ToUtc(end))));
            }

            Line(builder, "SUMMARY:" + Escape(e.Summary));
            if (!string.IsNullOrWhiteSpace(e.Location)) Line(builder, "LOCATION:" + Escape(e.Location));
            if (!string.IsNullOrWhiteSpace(e.Description)) Line(builder, "DESCRIPTION:" + Escape(e.Description));
            // An all-day entry (a due date, a day's task) does not mark the day busy; a timed one does.
            Line(builder, e.AllDay ? "TRANSP:TRANSPARENT" : "TRANSP:OPAQUE");
            Line(builder, "END:VEVENT");
        }

        Line(builder, "END:VCALENDAR");
        return builder.ToString();
    }

    /// <summary>Minutes since 2020 at the export time: one SEQUENCE for the whole file that grows with every export.</summary>
    public static int Sequence(DateTime stampUtc) =>
        (int)Math.Max(0, (DateTime.SpecifyKind(stampUtc, DateTimeKind.Utc) - SequenceEpoch).TotalMinutes);

    /// <summary>A TEXT value: backslash, semicolon and comma escaped, a line break written as \n, carriage returns dropped.</summary>
    public static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            switch (c)
            {
                case '\\': builder.Append(@"\\"); break;
                case ';': builder.Append(@"\;"); break;
                case ',': builder.Append(@"\,"); break;
                case '\n': builder.Append(@"\n"); break;
                case '\r': break;
                default: builder.Append(c); break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Folds a content line into lines of at most <see cref="MaxLineOctets"/> octets: each continuation line starts with a
    /// space. A character is never split across lines (a UTF-8 sequence or a surrogate pair stays whole). Lines end in CRLF.
    /// </summary>
    public static string Fold(string line)
    {
        var builder = new StringBuilder();
        var octets = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var length = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
            var size = Encoding.UTF8.GetByteCount(line.AsSpan(i, length));
            if (octets + size > MaxLineOctets)
            {
                builder.Append("\r\n ");
                octets = 1;   // the leading space
            }

            builder.Append(line, i, length);
            octets += size;
            i += length - 1;
        }

        return builder.Append("\r\n").ToString();
    }

    private static void Line(StringBuilder builder, string line) => builder.Append(Fold(line));

    private static string Day(DateTime day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Clock(DateTime time) => time.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

    private static string Utc(DateTime utc) =>utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Stored task times are local clock times (Kind Unspecified): read them as this computer's local time.</summary>
    private static DateTime ToUtc(DateTime local) =>
        local.Kind == DateTimeKind.Utc ? local : DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();
}
