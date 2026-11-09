using System.Text.RegularExpressions;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

public class LogTimingTests
{
    [Fact]
    public void Time_logs_the_name_and_elapsed_milliseconds()
    {
        // Info writes to the log file (it reaches the console only once LogService.Start has run, which tests don't do).
        var name = $"Schema {Guid.NewGuid():N}";
        using (LogService.Time(name)) { }

        using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var text = new StreamReader(stream).ReadToEnd();
        Assert.Matches(new Regex($@"\[INFO\] {name}: \d+ ms"), text);
    }
}
