using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Cbt;

/// <summary>One chapter of a CBT video or sound: where it starts and its title.</summary>
public sealed record CbtChapter(int Seconds, string Title)
{
    /// <summary>"6:20" or "1:02:05".</summary>
    public string TimeText => CbtChapters.Clock(Seconds);

    public string Line => $"{TimeText} {Title}";
}

/// <summary>
/// The chapters of a CBT video or sound (CBT.06; glossary: CBT chapter), stored as text in <see cref="CbtNode.Chapters"/>: one line
/// each, the start time then the title ("0:00 Beam hardening", "6:20 Ring artifacts"). The player lists them and jumps to one; the
/// CBT search finds a chapter's title and starts the video there. Pure.
/// </summary>
public static class CbtChapters
{
    /// <summary>The most chapters kept.</summary>
    public const int MaxChapters = 100;

    private static readonly Regex Line = new(@"^\s*(?<t>(\d+:)?\d{1,2}:\d{2})\s*[-–·:]?\s*(?<title>.+?)\s*$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>The chapters of the stored text, in time order; lines that are not "time title" are left out.</summary>
    public static List<CbtChapter> Parse(string? text) =>
        Read(text).Chapters;

    /// <summary>The chapters and the lines that could not be read (for the editor's message).</summary>
    public static (List<CbtChapter> Chapters, List<string> Problems) Read(string? text)
    {
        var chapters = new List<CbtChapter>();
        var problems = new List<string>();
        foreach (var raw in (text ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Trim().Length == 0) continue;
            var match = Line.Match(raw);
            if (!match.Success || ParseClock(match.Groups["t"].Value) is not { } seconds)
            {
                problems.Add(raw.Trim());
                continue;
            }
            chapters.Add(new CbtChapter(seconds, match.Groups["title"].Value));
        }
        return (chapters.OrderBy(c => c.Seconds).Take(MaxChapters).ToList(), problems);
    }

    /// <summary>The stored text of a list of chapters (null for none).</summary>
    public static string? Format(IEnumerable<CbtChapter> chapters)
    {
        var lines = chapters.OrderBy(c => c.Seconds).Select(c => c.Line).ToList();
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    /// <summary>The chapter playing at <paramref name="seconds"/>, or null before the first.</summary>
    public static CbtChapter? At(IReadOnlyList<CbtChapter> chapters, double seconds) =>
        chapters.LastOrDefault(c => c.Seconds <= seconds);

    /// <summary>"m:ss" or "h:mm:ss" in seconds; null when it is not a time.</summary>
    internal static int? ParseClock(string text)
    {
        var parts = text.Trim().Split(':');
        if (parts.Length is < 2 or > 3) return null;
        var values = new List<int>();
        foreach (var p in parts)
        {
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) return null;
            values.Add(v);
        }
        if (values[^1] >= 60 || (values.Count == 3 && values[1] >= 60)) return null;
        return values.Count == 3 ? (values[0] * 60 + values[1]) * 60 + values[2] : values[0] * 60 + values[1];
    }

    public static string Clock(int seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1
            ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }
}
