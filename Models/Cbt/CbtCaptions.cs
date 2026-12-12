using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Cbt;

/// <summary>One caption of a caption file: the text shown from <see cref="StartMs"/> until <see cref="EndMs"/>.</summary>
public sealed record CaptionCue(long StartMs, long EndMs, string Text);

/// <summary>
/// The captions of a CBT video or sound (CBT.05; glossary: CBT captions): a SubRip (.srt) or WebVTT (.vtt) file attached to the
/// block. The player shows the caption at the playing time; the CBT search reads the caption text. Pure, apart from <see cref="Read"/>.
/// </summary>
public static class CbtCaptions
{
    /// <summary>The caption file types, without the dot.</summary>
    public static IReadOnlyList<string> FileTypes { get; } = ["srt", "vtt"];

    /// <summary>The largest caption file read (a caption file is text; a bigger one is not a caption file).</summary>
    public const long MaxFileBytes = 4L * 1024 * 1024;

    public static bool IsCaptionFile(string? path) =>
        FileTypes.Contains(Path.GetExtension(path ?? string.Empty).TrimStart('.'), StringComparer.OrdinalIgnoreCase);

    private static readonly Regex Timing = new(
        @"^\s*(?<a>(\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})\s*-->\s*(?<b>(\d+:)?\d{1,2}:\d{2}[.,]\d{1,3})",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>
    /// The cues of a caption file's text (SubRip or WebVTT: a timing line "00:01:02,500 --> 00:01:05,000", then the text lines up to a
    /// blank line). Numbers, the WEBVTT header, notes and markup tags are left out; a cue with no text is dropped. In time order.
    /// </summary>
    public static List<CaptionCue> Parse(string? text)
    {
        var cues = new List<CaptionCue>();
        var lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var match = Timing.Match(lines[i]);
            if (!match.Success || ParseTime(match.Groups["a"].Value) is not { } start || ParseTime(match.Groups["b"].Value) is not { } end) continue;
            var body = new List<string>();
            for (i++; i < lines.Length && lines[i].Trim().Length > 0; i++)
                body.Add(Tags.Replace(lines[i], string.Empty).Trim());
            var joined = string.Join('\n', body.Where(b => b.Length > 0));
            if (joined.Length > 0 && end >= start) cues.Add(new CaptionCue(start, end, joined));
        }
        return cues.OrderBy(c => c.StartMs).ToList();
    }

    /// <summary>"01:02:03,450", "02:03.4" or "2:03.450" in milliseconds; null when it is not a time.</summary>
    internal static long? ParseTime(string text)
    {
        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length is < 2 or > 3) return null;
        var hours = parts.Length == 3 ? parts[0] : "0";
        if (!int.TryParse(hours, NumberStyles.None, CultureInfo.InvariantCulture, out var h)
            || !int.TryParse(parts[^2], NumberStyles.None, CultureInfo.InvariantCulture, out var m)
            || !double.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var s)) return null;
        return (long)Math.Round(((h * 60L + m) * 60 + s) * 1000);
    }

    /// <summary>The caption shown at <paramref name="ms"/>, or null between captions.</summary>
    public static CaptionCue? At(IReadOnlyList<CaptionCue> cues, long ms) =>
        cues.LastOrDefault(c => c.StartMs <= ms && ms < c.EndMs);

    /// <summary>All the caption text, one line per cue (the search index).</summary>
    public static string PlainText(IEnumerable<CaptionCue> cues) => string.Join(' ', cues.Select(c => c.Text.Replace('\n', ' ')));

    /// <summary>Reads and parses a caption file; empty when it is missing, too big or unreadable (logged).</summary>
    public static List<CaptionCue> Read(string? file)
    {
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return new List<CaptionCue>();
        try
        {
            return new FileInfo(file).Length > MaxFileBytes ? new List<CaptionCue>() : Parse(File.ReadAllText(file));
        }
        catch (IOException e)
        {
            Services.LogService.Warn($"Could not read the caption file '{file}': {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            Services.LogService.Warn($"Could not read the caption file '{file}': {e.Message}");
        }
        return new List<CaptionCue>();
    }
}
