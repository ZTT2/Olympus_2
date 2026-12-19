using System.Text.RegularExpressions;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// Every path of a practice comes from <c>GlobalConfig</c> (Q86). Code that finds the data folder by itself would read or write the
/// first practice while another one is open, so it fails here. No file may be added to the two that are allowed.
/// </summary>
public sealed partial class DataFolderRatchetTests
{
    private static readonly string[] Allowed = ["Data/GlobalConfig.cs", "Data/PracticeStore.cs", "Services/ReleaseSmoke.cs" /* the release smoke test runs the packed app on a scratch data folder */];

    private static readonly string[] Skipped = ["bin", "obj", ".claude", ".git", ".idea", "Tests", "Olympus.SyncService", "Olympus.Sync.Contracts", "Firmware", "spikes", "tools"];

    // A folder of the user, the names of the shipped data folder and its database, or the override variable.
    [GeneratedRegex("""SpecialFolder\.(ApplicationData|LocalApplicationData|CommonApplicationData|UserProfile|Personal)\b|"Olympus2"|Olympus2_Test\.db"|"OLYMPUS_DATA_DIR"|GetEnvironmentVariable\("(APPDATA|LOCALAPPDATA|USERPROFILE|HOME|XDG_DATA_HOME)"|GlobalConfig\.appDataFolder""")]
    private static partial Regex OwnPath();

    // A static field filled once from a GlobalConfig path keeps the folder of the moment it was first used.
    [GeneratedRegex("""^\s*(public|internal|private)\s+static\s+(readonly\s+)?[\w<>?\[\]., ]+\s+\w+\s*(\{[^}]*\}\s*)?=(?!>)(?!.*=>).*GlobalConfig\.(appFolder|assetsRoot|assetPath_\w+|dbLocation_test|currentDBPath)""", RegexOptions.Multiline)]
    private static partial Regex KeptPath();

    // Set again by GlobalConfig whenever the data folder changes.
    private const string KnownKept = "Models/Testing/TestProtocolService.cs";

    private static IEnumerable<(string Path, string Text)> Sources(DirectoryInfo folder, string prefix = "")
    {
        foreach (var file in folder.EnumerateFiles("*.cs")) yield return (prefix + file.Name, File.ReadAllText(file.FullName));
        foreach (var sub in folder.EnumerateDirectories().Where(d => !Skipped.Contains(d.Name)))
            foreach (var source in Sources(sub, prefix + sub.Name + "/"))
                yield return source;
    }

    [Fact]
    public void Nothing_but_GlobalConfig_finds_the_data_folder()
    {
        var offenders = Sources(new DirectoryInfo(RepoRoot.Find()))
            .Where(s => !Allowed.Contains(s.Path))
            .SelectMany(s => s.Text.Split('\n')
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && OwnPath().IsMatch(line))
                .Select(line => $"{s.Path}: {line.Trim()}"))
            .ToList();
        Assert.True(offenders.Count == 0, "Build the path from GlobalConfig.appFolder (or GlobalConfig.assetsRoot):\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void No_static_field_keeps_a_path_of_the_data_folder()
    {
        var offenders = Sources(new DirectoryInfo(RepoRoot.Find()))
            .Where(s => !Allowed.Contains(s.Path) && s.Path != KnownKept && KeptPath().IsMatch(s.Text))
            .Select(s => $"{s.Path}: {KeptPath().Match(s.Text).Value.Trim()}").ToList();
        Assert.True(offenders.Count == 0, "Use a property (=>) or a function, so the path follows the open practice:\n  " + string.Join("\n  ", offenders));
    }

    [Theory]
    [InlineData("var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), x);", true)]
    [InlineData("""var f = Path.Combine(root, "Olympus", "Olympus2");""", true)]
    [InlineData("""var f = Path.Combine(GlobalConfig.appFolder, "x.json");""", false)]
    public void The_first_rule_sees_what_it_must(string line, bool offends) => Assert.Equal(offends, OwnPath().IsMatch(line));

    [Theory]
    [InlineData("    private static readonly string F = Path.Combine(GlobalConfig.appFolder, FileName);", true)]
    [InlineData("    public static string F { get; set; } = Path.Combine(GlobalConfig.assetsRoot, FileName);", true)]
    [InlineData("    public static string F => Path.Combine(GlobalConfig.appFolder, FileName);", false)]
    [InlineData("    public static XStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));", false)]
    public void The_second_rule_sees_what_it_must(string line, bool offends) => Assert.Equal(offends, KeptPath().IsMatch(line));
}
