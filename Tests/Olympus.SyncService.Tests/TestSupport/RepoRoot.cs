namespace Olympus.SyncService.Tests.TestSupport;

/// <summary>The repository folder: walks up from the test output folder to the folder that holds the .sln file.</summary>
internal static class RepoRoot
{
    public static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (dir.GetFiles("*.sln").Length > 0) return dir.FullName;
        throw new InvalidOperationException($"No folder with a .sln file above {AppContext.BaseDirectory}");
    }
}
