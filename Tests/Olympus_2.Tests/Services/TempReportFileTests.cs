using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

public class TempReportFileTests
{
    [Fact]
    public void Each_call_gets_its_own_folder_and_keeps_the_file_name()
    {
        var first = TempReportFile.PathFor("Site CT report.pdf");
        var second = TempReportFile.PathFor("Site CT report.pdf");

        Assert.NotEqual(first, second);
        Assert.Equal("Site CT report.pdf", Path.GetFileName(first));
        Assert.True(Directory.Exists(Path.GetDirectoryName(first)));
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "Olympus", "Reports"), first);
        File.WriteAllText(first, "a");
        File.WriteAllText(second, "b");   // the second copy is written although the first is still there
        Assert.Equal("a", File.ReadAllText(first));
        Directory.Delete(Path.GetDirectoryName(first)!, true);
        Directory.Delete(Path.GetDirectoryName(second)!, true);
    }
}
