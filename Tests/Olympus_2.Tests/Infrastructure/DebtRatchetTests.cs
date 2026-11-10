namespace Olympus_2.Tests.Infrastructure;

/// <summary>
///     The debt ratchet: patterns that later clean-up tasks remove module by module. A file may leave an exemption
///     list (in <c>DebtAllowLists/</c>) but nothing may be added to one, so progress only goes one way.
///     The lists hold one repository-relative path per line (forward slashes, ordinal order); lines starting
///     <c>#</c> are comments and stay attached to the path line that follows them.
///     To rewrite the lists from the current source (lead only, after a clean-up lands):
///     <c>$env:OLYMPUS_DEBT_UPDATE='1'; dotnet test Olympus_2.sln --no-build -nologo --logger "console;verbosity=minimal" --filter "FullyQualifiedName~DebtRatchetTests"; $env:OLYMPUS_DEBT_UPDATE=$null</c>
/// </summary>
public class DebtRatchetTests
{
    private const int MaxLines = 800;

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.Ordinal)
    {
        "bin", "obj", ".claude", ".git", ".idea", ".superpowers", "Tests", "Olympus.SyncService", "Olympus.Sync.Contracts"
    };

    private static readonly Lazy<string> Root = new(FindRoot);
    private static readonly Lazy<IReadOnlyList<SourceFile>> Files = new(ScanFiles);

    private static bool UpdateMode => Environment.GetEnvironmentVariable("OLYMPUS_DEBT_UPDATE") == "1";

    private sealed record SourceFile(string Path, string Text, int LineCount);

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(System.IO.Path.Combine(folder.FullName, "Olympus_2.sln"))) folder = folder.Parent;
        Assert.True(folder is not null, "Olympus_2.sln was not found above the test output folder");
        return folder!.FullName;
    }

    private static string ListsFolder => System.IO.Path.Combine(Root.Value, "Tests", "Olympus_2.Tests", "Infrastructure", "DebtAllowLists");

    private static IReadOnlyList<SourceFile> ScanFiles()
    {
        var result = new List<SourceFile>();
        Walk(new DirectoryInfo(Root.Value), "", result);
        return result.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
    }

    private static void Walk(DirectoryInfo folder, string prefix, List<SourceFile> result)
    {
        foreach (var file in folder.EnumerateFiles("*.cs"))
            result.Add(new SourceFile(prefix + file.Name, File.ReadAllText(file.FullName), File.ReadAllLines(file.FullName).Length));
        foreach (var sub in folder.EnumerateDirectories())
        {
            if (SkippedFolders.Contains(sub.Name)) continue;
            Walk(sub, prefix + sub.Name + "/", result);
        }
    }

    private static List<string> Offenders(Func<SourceFile, bool> offends, params string[] alwaysExempt) =>
        Files.Value.Where(f => !alwaysExempt.Contains(f.Path, StringComparer.Ordinal) && offends(f)).Select(f => f.Path).ToList();

    /// <summary>The path lines of a list file, plus the comment lines attached to each path and any leading header.</summary>
    private sealed class ListFile
    {
        public List<string> Header { get; } = [];
        public Dictionary<string, List<string>> Comments { get; } = new(StringComparer.Ordinal);
        public List<string> Paths { get; } = [];
    }

    private static ListFile ReadList(string name)
    {
        var list = new ListFile();
        var file = System.IO.Path.Combine(ListsFolder, name);
        if (!File.Exists(file)) return list;
        var pending = new List<string>();
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                if (list.Paths.Count == 0) list.Header.AddRange(pending);
                pending.Clear();
                continue;
            }
            if (line.StartsWith('#')) { pending.Add(line); continue; }
            var path = line.Replace('\\', '/');
            list.Paths.Add(path);
            if (pending.Count > 0) list.Comments[path] = [.. pending];
            pending.Clear();
        }
        return list;
    }

    private static void WriteList(string name, ListFile existing, IEnumerable<string> offenders)
    {
        var lines = new List<string>();
        if (existing.Header.Count > 0) { lines.AddRange(existing.Header); lines.Add(""); }
        foreach (var path in offenders.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (existing.Comments.TryGetValue(path, out var comments)) lines.AddRange(comments);
            lines.Add(path);
        }
        File.WriteAllText(System.IO.Path.Combine(ListsFolder, name), string.Join("\n", lines) + (lines.Count > 0 ? "\n" : ""));
    }

    private static void AssertMatchesList(string name, string rule, List<string> offenders)
    {
        var list = ReadList(name);
        if (UpdateMode)
        {
            WriteList(name, list, offenders);
            return;
        }

        var listed = list.Paths.ToHashSet(StringComparer.Ordinal);
        var added = offenders.Where(p => !listed.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        var stale = list.Paths.Where(p => !offenders.Contains(p, StringComparer.Ordinal)).OrderBy(p => p, StringComparer.Ordinal).ToList();
        Assert.True(added.Count == 0,
            $"{rule}: these files now offend and are not in DebtAllowLists/{name}. Fix the file, don't add it to the list:\n  " + string.Join("\n  ", added));
        Assert.True(stale.Count == 0,
            $"{rule}: these files are listed in DebtAllowLists/{name} but no longer offend. Remove them from the list:\n  " + string.Join("\n  ", stale));
    }

    [Fact]
    public void No_raw_connections()
    {
        var offenders = Offenders(f => f.Text.Contains("new SqliteConnection(", StringComparison.Ordinal),
            "Data/Db.cs", "Services/BackupService.cs", "Models/Testing/Suites/SuiteSeeder.cs");
        Assert.True(offenders.Count == 0,
            "No_raw_connections: these files open a SqliteConnection themselves. Use Db.Open() (it applies the busy timeout):\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void No_console_writes() =>
        AssertMatchesList("console-writes.txt", "No_console_writes",
            Offenders(f => f.Text.Contains("Console.WriteLine", StringComparison.Ordinal), "Services/LogService.cs", "Program.cs"));

    [Fact]
    public void No_sqlite_in_view_models() =>
        AssertMatchesList("sqlite-in-viewmodels.txt", "No_sqlite_in_view_models",
            Offenders(f => (f.Path.StartsWith("ViewModels/", StringComparison.Ordinal) || f.Path.StartsWith("Views/", StringComparison.Ordinal))
                           && f.Text.Contains("using Microsoft.Data.Sqlite", StringComparison.Ordinal)));

    [Fact]
    public void No_long_files() =>
        AssertMatchesList("long-files.txt", "No_long_files", Offenders(f => f.LineCount > MaxLines));

    /// <summary>The one error path: these files are where a view model's exceptions are meant to be caught.</summary>
    private static readonly string[] ErrorPathFiles =
        { "ViewModels/LoadState.cs", "ViewModels/Loader.cs", "ViewModels/ViewModelBase.cs" };

    [Fact]
    public void Catch_count_only_falls()
    {
        var count = Files.Value.Where(f => f.Path.StartsWith("ViewModels/", StringComparison.Ordinal)
                                           && !ErrorPathFiles.Contains(f.Path, StringComparer.Ordinal))
            .Sum(f => CountOccurrences(f.Text, "catch (Exception"));
        var file = System.IO.Path.Combine(ListsFolder, "catch-count.txt");
        if (UpdateMode)
        {
            File.WriteAllText(file, "# Total of 'catch (Exception' under ViewModels/. It may only fall: lower it when a clean-up lands.\n" + count + "\n");
            return;
        }

        var limit = File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => int.Parse(l, System.Globalization.CultureInfo.InvariantCulture)).Single();
        Assert.True(count <= limit,
            $"Catch_count_only_falls: {count} 'catch (Exception' under ViewModels/ exceeds the {limit} in DebtAllowLists/catch-count.txt. Catch the specific exception (or let it propagate) instead of raising the number.");
        Assert.True(count == limit,
            $"Catch_count_only_falls: only {count} 'catch (Exception' remain under ViewModels/. Lower the {limit} in DebtAllowLists/catch-count.txt to {count}.");
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        for (var i = text.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = text.IndexOf(needle, i + needle.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}
