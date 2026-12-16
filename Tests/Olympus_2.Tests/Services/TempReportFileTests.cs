using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>The temporary folders of reports, email drafts and the PDFs of expiring links are emptied at start, sign-out and exit (Q87).</summary>
public sealed class TempReportFileTests : IDisposable
{
    private readonly string _before = TempReportFile.Root;

    public TempReportFileTests() => TempReportFile.Root = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));

    public void Dispose() => TempReportFile.Root = _before;

    [Fact]
    public void Purge_empties_both_folders_and_leaves_a_file_in_use_for_the_next_time()
    {
        TempReportFile.Purge();   // no folders yet
        var draft = TempReportFile.PathFor("Link.eml");
        var report = TempReportFile.PathFor("report.pdf", TempReportFile.Links);
        var open = TempReportFile.PathFor("open.pdf", TempReportFile.Links);
        var other = Path.Combine(TempReportFile.Root, "DragOut", "kept.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        foreach (var path in new[] { draft, report, open, other }) File.WriteAllText(path, "x");
        using (OperatingSystem.IsWindows() ? File.Open(open, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
        {
            TempReportFile.Purge();
            Assert.False(File.Exists(draft) || Directory.Exists(Path.GetDirectoryName(draft)));
            Assert.False(File.Exists(report));
            if (OperatingSystem.IsWindows()) Assert.True(File.Exists(open));
        }

        TempReportFile.Purge();
        Assert.False(File.Exists(open));
        Assert.True(File.Exists(other));
    }
}
