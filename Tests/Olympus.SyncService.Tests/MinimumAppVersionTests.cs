using System.Xml.Linq;
using Olympus.SyncService;

namespace Olympus.SyncService.Tests;

/// <summary>Release version rule (CLAUDE.md §0c, S§8.3): the app version, the Info.plist strings and MinimumAppVersion agree.</summary>
public sealed class MinimumAppVersionTests
{
    /// <summary>Walks up from the test output folder to the folder that holds the .sln file.</summary>
    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (dir.GetFiles("*.sln").Length > 0) return dir.FullName;
        throw new InvalidOperationException($"No folder with a .sln file above {AppContext.BaseDirectory}");
    }

    /// <summary>The &lt;Version&gt; element of Olympus_2.csproj.</summary>
    private static string AppVersion()
    {
        var project = XDocument.Load(Path.Combine(RepoRoot(), "Olympus_2.csproj"));
        return project.Descendants().First(e => e.Name.LocalName == "Version").Value.Trim();
    }

    /// <summary>The string that follows the given key in Packaging/macOS/Info.plist.</summary>
    private static string PlistString(string key)
    {
        var plist = XDocument.Load(Path.Combine(RepoRoot(), "Packaging", "macOS", "Info.plist"));
        return plist.Descendants("key").First(k => k.Value == key).ElementsAfterSelf("string").First().Value.Trim();
    }

    [Fact]
    public void Minimum_app_version_equals_the_app_version()
    {
        Assert.Equal(AppVersion(), new SyncOptions().MinimumAppVersion);
    }

    [Fact]
    public void Info_plist_version_strings_equal_the_app_version()
    {
        var version = AppVersion();
        Assert.Equal(version, PlistString("CFBundleVersion"));
        Assert.Equal(version, PlistString("CFBundleShortVersionString"));
    }
}
