namespace Olympus_2.Tests.TestSupport;

/// <summary>The repository folder: the first folder above the test output that holds Olympus_2.sln.</summary>
public static class RepoRoot
{
    public static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        Assert.True(dir is not null, "Olympus_2.sln was not found above the test output folder");
        return dir!.FullName;
    }
}
