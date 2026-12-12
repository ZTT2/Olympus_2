using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Olympus_2.Services;

/// <summary>One error from the log (ADM.14): when, the first line, and the rest (the stack trace).</summary>
public sealed record LogError(DateTime At, string Message, string Details)
{
    /// <summary>"2026-12-10 12:49:24".</summary>
    public string AtDisplay => At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.CurrentCulture);

    /// <summary>The first line of the details (the exception type and message), for the list.</summary>
    public string FirstDetail => Details.Split('\n', 2)[0].TrimEnd('\r');

    /// <summary>The whole entry as it stands in the log, for Copy for Support.</summary>
    public string FullText => Details.Length == 0
        ? $"{At.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [ERROR] {Message}"
        : $"{At.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)} [ERROR] {Message}{Environment.NewLine}{Details}";
}

/// <summary>
/// Reads the errors back out of the daily log files (ADM.14, ADM.13): an entry starts with "yyyy-MM-dd HH:mm:ss.fff [LEVEL]"
/// (<see cref="LogService"/>) and runs until the next such line, so an error's stack trace stays with it. Files are read
/// shared, while Olympus writes today's. An unreadable file is skipped.
/// </summary>
public static class LogReader
{
    private const string StampFormat = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>
    /// The errors written at or after <paramref name="since"/> (local time), newest first, at most <paramref name="max"/>,
    /// from the log files in <paramref name="folder"/> (the log folder by default).
    /// </summary>
    public static List<LogError> RecentErrors(DateTime since, int max = 100, string? folder = null)
    {
        var errors = new List<LogError>();
        var dir = folder ?? LogService.Folder;
        if (!Directory.Exists(dir)) return errors;
        foreach (var file in Directory.GetFiles(dir, "olympus-*.log").OrderByDescending(f => f, StringComparer.Ordinal))
        {
            // A day's file holds only that day: older files than the cut-off day are not opened.
            var day = Path.GetFileNameWithoutExtension(file)["olympus-".Length..];
            if (DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fileDay) && fileDay < since.Date)
                break;
            var inFile = Parse(ReadShared(file)).Where(e => e.At >= since).OrderByDescending(e => e.At).ToList();
            errors.AddRange(inFile);
            if (errors.Count >= max) break;
        }

        return errors.OrderByDescending(e => e.At).Take(max).ToList();
    }

    /// <summary>How many errors were written at or after <paramref name="since"/>.</summary>
    public static int CountErrors(DateTime since, string? folder = null) => RecentErrors(since, int.MaxValue, folder).Count;

    /// <summary>The error entries of one log file's text.</summary>
    internal static IEnumerable<LogError> Parse(string text)
    {
        DateTime? at = null;
        string? message = null;
        var details = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (TryStamp(line, out var stamp, out var level, out var rest))
            {
                if (at is { } done) yield return new LogError(done, message!, details.ToString().TrimEnd());
                at = level == "ERROR" ? stamp : null;
                message = rest;
                details.Clear();
                continue;
            }

            if (at is not null) details.AppendLine(line);
        }

        if (at is { } last) yield return new LogError(last, message!, details.ToString().TrimEnd());
    }

    private static bool TryStamp(string line, out DateTime stamp, out string level, out string rest)
    {
        stamp = default;
        level = rest = string.Empty;
        if (line.Length < StampFormat.Length + 3 || line[StampFormat.Length] != ' ' || line[StampFormat.Length + 1] != '[') return false;
        if (!DateTime.TryParseExact(line[..StampFormat.Length], StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out stamp)) return false;
        var close = line.IndexOf(']', StampFormat.Length + 2);
        if (close < 0) return false;
        level = line[(StampFormat.Length + 2)..close];
        rest = close + 2 <= line.Length ? line[Math.Min(line.Length, close + 2)..] : string.Empty;
        return true;
    }

    private static string ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Empty;   // logging the failure would write to the log being read
        }
    }
}
