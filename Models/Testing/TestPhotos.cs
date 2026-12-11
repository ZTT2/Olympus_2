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
