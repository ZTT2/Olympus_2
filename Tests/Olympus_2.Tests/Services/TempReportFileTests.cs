using System.Diagnostics;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>The temporary folders of reports, email drafts and the PDFs of expiring links are emptied at start, sign-out and exit (Q87).</summary>
public sealed class TempReportFileTests : IDisposable
{
    private readonly string _before = TempReportFile.Root;

    public void Dispose() => TempReportFile.Root = _before;

    [Fact]
    public void Each_call_gets_its_own_folder_and_keeps_the_file_name()
    {
        var first = TempReportFile.PathFor("Site CT report.pdf");
        var second = TempReportFile.PathFor("Site CT report.pdf");

        Assert.NotEqual(first, second);
        Assert.Equal("Site CT report.pdf", Path.GetFileName(first));
        Assert.True(Directory.Exists(Path.GetDirectoryName(first)));
        Assert.StartsWith(Path.Combine(TempReportFile.Root, "Reports"), first);
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), "Olympus"), TempReportFile.Root);
        File.WriteAllText(first, "a");
        File.WriteAllText(second, "b");   // the second copy is written although the first is still there
        Assert.Equal("a", File.ReadAllText(first));
        Directory.Delete(Path.GetDirectoryName(first)!, true);
        Directory.Delete(Path.GetDirectoryName(second)!, true);
    }

    [Fact]
    public void Purge_empties_both_folders_and_leaves_a_file_in_use_for_the_next_time()
    {
        TempReportFile.Root = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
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

    /// <summary>Sign-out and exit: a mail app that is slow still finds the draft; the start removes everything.</summary>
    [Fact]
    public void A_file_of_the_last_ten_minutes_stays_until_the_next_start()
    {
        TempReportFile.Root = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
        var old = TempReportFile.PathFor("old.eml");
        var draft = TempReportFile.PathFor("new.eml");
        var copied = TempReportFile.PathFor("Photo.jpg");
        foreach (var path in new[] { old, draft, copied }) File.WriteAllText(path, "x");
        var before = DateTime.UtcNow - TempReportFile.StillRead - TimeSpan.FromMinutes(1);
        File.SetCreationTimeUtc(old, before);
        File.SetLastWriteTimeUtc(old, before);
        if (OperatingSystem.IsWindows()) File.SetLastWriteTimeUtc(copied, before);   // a copy keeps the time of its source

        TempReportFile.Purge(TempReportFile.StillRead);
        Assert.False(File.Exists(old) || Directory.Exists(Path.GetDirectoryName(old)));
        Assert.True(File.Exists(draft) && File.Exists(copied));

        TempReportFile.Purge();
        Assert.False(File.Exists(draft) || File.Exists(copied));
    }

    [Fact]
    public void A_folder_that_is_a_link_is_left_alone()
    {
        var elsewhere = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(elsewhere, "sub"));
        var mine = new[] { Path.Combine(elsewhere, "mine.pdf"), Path.Combine(elsewhere, "sub", "mine.pdf") };
        foreach (var path in mine) File.WriteAllText(path, "x");
        TempReportFile.Root = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
        var draft = TempReportFile.PathFor("Link.eml");
        File.WriteAllText(draft, "x");
        var links = new[] { Path.Combine(TempReportFile.Root, TempReportFile.Reports, "link"), Path.Combine(TempReportFile.Root, TempReportFile.Links) };
        foreach (var link in links) Link(link, elsewhere);
        try
        {
            TempReportFile.Purge();
            Assert.False(File.Exists(draft));
            Assert.All(mine, path => Assert.True(File.Exists(path)));
        }
        finally
        {
            foreach (var link in links) Directory.Delete(link);   // the link only
        }
    }

    [Fact]
    public void Only_the_user_may_open_the_folders_on_Linux()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The temporary folder of Windows belongs to the user.");
        if (OperatingSystem.IsWindows()) return;   // for the analyser
        TempReportFile.Root = Path.Combine(TestEnvironment.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempReportFile.Root);   // there before, open to others
        var folder = Path.GetDirectoryName(TempReportFile.PathFor("report.pdf"))!;
        foreach (var path in new[] { TempReportFile.Root, Path.GetDirectoryName(folder)!, folder })
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(path));
    }

    /// <summary>A junction on Windows, which needs no special rights; a symbolic link elsewhere.</summary>
    private static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        using var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        made.StandardOutput.ReadToEnd();
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }
}
