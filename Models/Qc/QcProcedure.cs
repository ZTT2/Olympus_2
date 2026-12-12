using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Qc;

/// <summary>
/// A QC check's procedure card (QC.13): the steps to do it the same way every time (phantom position, scan settings, window,
/// ROI), kept as text on the check (<see cref="QcCheck.Procedure"/>, one step per line), and a reference photo kept as a
/// <see cref="RecordAttachments"/> file on the check (shared block 1). Shown where a value is recorded: the QC page's detail
/// pane and the Daily QC page's rows.
/// </summary>
public static class QcProcedure
{
    /// <summary>The longest procedure text kept.</summary>
    public const int MaxLength = 4000;

    /// <summary>The table the reference photo is attached to.</summary>
    public const string PhotoTable = "QcChecks";

    /// <summary>The text as stored: trimmed, line ends made "\n", blank lines at the ends dropped; null when empty. Refused over <see cref="MaxLength"/>.</summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        var clean = string.Join("\n", lines);
        if (clean.Length > MaxLength) throw new ArgumentException($"The procedure is over {MaxLength} characters.", nameof(text));
        return clean;
    }

    /// <summary>The steps: the non-blank lines, trimmed, without a leading number ("1.", "2)") or bullet ("-", "*", "•").</summary>
    public static IReadOnlyList<string> Steps(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        var steps = new List<string>();
        foreach (var raw in text.Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var start = 0;
            while (start < line.Length && char.IsDigit(line[start])) start++;
            if (start > 0 && start < line.Length && line[start] is '.' or ')') line = line[(start + 1)..].TrimStart();
            else if (line[0] is '-' or '*' or '•') line = line[1..].TrimStart();
            if (line.Length > 0) steps.Add(line);
        }

        return steps;
    }

    /// <summary>The reference photo of a check: its first picture file, or null.</summary>
    public static RecordAttachment? Photo(int checkId) => RecordAttachments.For(PhotoTable, checkId).FirstOrDefault(f => f.IsImage);
}
