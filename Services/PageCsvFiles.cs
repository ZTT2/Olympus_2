using System;
using System.Collections.Generic;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// File names and disk writes for the CSV export of input pages (P5b). Names are built from the test, page and
/// table ids; a clash inside one export gets a numbered suffix. <see cref="WriteAll"/> never decides the ask:
/// the caller passes <c>replaceExisting</c> after the user answers.
/// </summary>
public static class PageCsvFiles
{
    /// <summary>The file name of one table: <c>&lt;test id&gt;-&lt;page&gt;-&lt;table&gt;.csv</c>.</summary>
    public static string FileName(string testId, string pageId, string tableId) =>
        Part(testId) + "-" + Part(pageId) + "-" + Part(tableId) + ".csv";

    /// <summary>The file name of the cell list of one page: <c>&lt;test id&gt;-&lt;page&gt;-cells.csv</c>.</summary>
    public static string CellsFileName(string testId, string pageId) =>
        Part(testId) + "-" + Part(pageId) + "-cells.csv";

    /// <summary>
    /// Gives each later name that equals an earlier one (ignoring case) the suffix <c>-2</c>, <c>-3</c> and so on,
    /// before the extension. The first name keeps its text.
    /// </summary>
    public static IReadOnlyList<string> MakeUnique(IReadOnlyList<string> names)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(names.Count);
        foreach (var name in names)
        {
            var candidate = name;
            for (var n = 2; used.Contains(candidate); n++)
                candidate = Numbered(name, n);
            used.Add(candidate);
            result.Add(candidate);
        }
        return result;
    }

    /// <summary>Returns the names that already have a file in <paramref name="folder"/>.</summary>
    public static IReadOnlyList<string> Existing(string folder, IReadOnlyList<string> names)
    {
        var existing = new List<string>();
        foreach (var name in names)
            if (File.Exists(Path.Combine(folder, name)))
                existing.Add(name);
        return existing;
    }

    /// <summary>
    /// Writes every file into <paramref name="folder"/>. With <paramref name="replaceExisting"/> true an existing
    /// file is overwritten. With false a name that already has a file gets the next free number suffix, so no file
    /// is overwritten. Returns the written paths in the order of <paramref name="files"/>.
    /// </summary>
    public static IReadOnlyList<string> WriteAll(string folder, IReadOnlyList<(string Name, byte[] Bytes)> files, bool replaceExisting)
    {
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException("The export folder does not exist: " + folder);

        var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets = new List<(string Path, byte[] Bytes)>(files.Count);
        foreach (var (name, bytes) in files)
        {
            var target = name;
            if (!replaceExisting)
                for (var n = 2; chosen.Contains(target) || File.Exists(Path.Combine(folder, target)); n++)
                    target = Numbered(name, n);
            chosen.Add(target);
            targets.Add((Path.Combine(folder, target), bytes));
        }

        var written = new List<string>(targets.Count);
        foreach (var (path, bytes) in targets)
        {
            File.WriteAllBytes(path, bytes);
            written.Add(path);
        }
        return written;
    }

    private static string Part(string id) => GlobalConfig.SafeFileName(id, "item");

    private static string Numbered(string name, int number) =>
        Path.GetFileNameWithoutExtension(name) + "-" + number + Path.GetExtension(name);
}
