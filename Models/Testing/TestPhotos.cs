using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Photos on one test of a test session (TST.02, glossary "Test photo"): record attachments (shared block 1) on the session's
/// <c>TestSessions</c> row, whose file name starts with the test id and <see cref="Separator"/> ("kvp~tube label.jpg"). A session's results
/// are written again on every save, so a photo can't be kept on a result row; the name carries the test instead.
/// </summary>
public static class TestPhotos
{
    /// <summary>The record table the photos are kept on.</summary>
    public const string Table = "TestSessions";

    /// <summary>Between the test id and the file's own name.</summary>
    public const char Separator = '~';

    /// <summary>The stored name of <paramref name="fileName"/> on the test <paramref name="testId"/> (characters a file name refuses become "_").</summary>
    public static string NameFor(string testId, string fileName) => $"{KeyOf(testId)}{Separator}{Path.GetFileName(fileName)}";

    /// <summary>The test id as stored in a name (and the key of <see cref="For"/>).</summary>
    public static string KeyOf(string testId) => new(testId.Select(c => c is '/' or '\\' or ':' or Separator ? '_' : c).ToArray());

    /// <summary>The test id a stored name belongs to, or null for a file of the whole session.</summary>
    public static string? TestIdOf(string storedName)
    {
        var cut = storedName.IndexOf(Separator);
        return cut > 0 ? storedName[..cut] : null;
    }

    /// <summary>The name to show: the file's own name without the test id.</summary>
    public static string DisplayName(string storedName)
    {
        var cut = storedName.IndexOf(Separator);
        return cut > 0 ? storedName[(cut + 1)..] : storedName;
    }

    /// <summary>True when the test id <paramref name="testId"/> owns the stored name.</summary>
    public static bool Belongs(string storedName, string testId) =>
        string.Equals(TestIdOf(storedName), KeyOf(testId), StringComparison.OrdinalIgnoreCase);

    /// <summary>Ends the name of a marked copy the user did not pick for the report ("Plate-marked (not in report).png").</summary>
    public const string NotInReport = " (not in report)";

    private static readonly System.Text.RegularExpressions.Regex MarkedStem =
        new(@"^(?<original>.+)-marked(?: \(\d+\))?(?<off> \(not in report\))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>The name a marked copy is saved under: plain when it is picked for the report, with <see cref="NotInReport"/> when it is not.</summary>
    public static string MarkedCopyName(string markedName, bool inReport) =>
        inReport ? markedName : Path.GetFileNameWithoutExtension(markedName) + NotInReport + Path.GetExtension(markedName);

    /// <summary>
    /// The pictures of a test that print in its report (Q20): every picture, except that a marked copy the user picked prints where its
    /// original would (the original is kept but left out of the report) and a marked copy the user did not pick is left out.
    /// </summary>
    public static IReadOnlyList<RecordAttachment> PrintedPhotos(IEnumerable<RecordAttachment> files)
    {
        var pictures = files.Where(f => f.IsImage).ToList();
        string Stem(RecordAttachment f) => Path.GetFileNameWithoutExtension(DisplayName(f.FileName));
        var picked = pictures.Select(f => (File: f, Match: MarkedStem.Match(Stem(f)))).Where(x => x.Match.Success && !x.Match.Groups["off"].Success).ToList();
        var replaced = picked.Select(x => x.Match.Groups["original"].Value.ToLowerInvariant()).ToHashSet();
        return pictures.Where(f =>
        {
            var match = MarkedStem.Match(Stem(f));
            if (match.Success) return !match.Groups["off"].Success;                     // a marked copy prints only when picked
            return !replaced.Contains(Stem(f).ToLowerInvariant());                      // an original with a picked copy does not
        }).ToList();
    }

    /// <summary>The photos and files of a saved session, by <see cref="KeyOf"/> of the test id (files of the whole session left out).</summary>
    public static Dictionary<string, List<RecordAttachment>> For(int sessionId)
    {
        var byTest = new Dictionary<string, List<RecordAttachment>>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in RecordAttachments.For(Table, sessionId))
        {
            if (TestIdOf(file.FileName) is not { } test) continue;
            if (!byTest.TryGetValue(test, out var list)) byTest[test] = list = new List<RecordAttachment>();
            list.Add(file);
        }
        return byTest;
    }
}
