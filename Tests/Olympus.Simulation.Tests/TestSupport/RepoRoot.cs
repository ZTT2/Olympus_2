namespace Olympus.Simulation.Tests.TestSupport;

/// <summary>The repository folder: the first folder above the test output that holds Olympus_2.sln.</summary>
internal static class RepoRoot
{
    public static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Olympus_2.sln not found above the test output folder.");
    }
}
