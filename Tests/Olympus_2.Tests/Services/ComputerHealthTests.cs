using Olympus_2.Controls;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Tests.Services;

/// <summary>Settings › About Olympus › Computer health (SET.16): each check's tone and fix hint from the facts.</summary>
public sealed class ComputerHealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static HealthCheckFacts Facts(bool writable = true, long? free = 50L * 1024 * 1024 * 1024, GpuState gpu = GpuState.Ready,
        bool gpuOff = false, DateTime? backup = null, bool sync = true, DateTimeOffset? synced = null) =>
        new("C:/data", writable, free, gpu, gpuOff, backup ?? Now.LocalDateTime.AddHours(-3), sync, synced ?? Now.AddMinutes(-10), Now);

    private static HealthCheckItem Line(HealthCheckFacts facts, string title) =>
        ComputerHealth.Evaluate(facts).Single(i => i.Title == title);

    [Fact]
    public void A_healthy_computer_has_only_ok_lines_and_no_fix_hints()
    {
        var items = ComputerHealth.Evaluate(Facts());
        Assert.Equal(5, items.Count);
        Assert.All(items, i => Assert.Equal(StatusBadgeCell.Ok, i.Tone));
        Assert.All(items, i => Assert.False(i.HasFix));
    }

    [Fact]
    public void Each_problem_has_its_tone_and_a_fix_hint()
    {
        Assert.Equal(StatusBadgeCell.Bad, Line(Facts(writable: false), "Data folder").Tone);
        Assert.Equal(StatusBadgeCell.Warn, Line(Facts(free: 3L * 1024 * 1024 * 1024), "Disk space").Tone);
        Assert.Equal(StatusBadgeCell.Bad, Line(Facts(free: 1L * 1024 * 1024 * 1024), "Disk space").Tone);
        Assert.Equal(StatusBadgeCell.Info, Line(Facts(free: null), "Disk space").Tone);
        Assert.Equal(StatusBadgeCell.Warn, Line(Facts(gpu: GpuState.Unavailable), "GPU").Tone);
        Assert.Equal(StatusBadgeCell.Info, Line(Facts(gpu: GpuState.Unavailable, gpuOff: true), "GPU").Tone);

        var old = Line(Facts(backup: Now.LocalDateTime.AddDays(-9)), "Last backup");
        Assert.Equal(StatusBadgeCell.Bad, old.Tone);
        Assert.Contains("9 days ago", old.Detail);
        Assert.True(old.HasFix);
        Assert.Equal(StatusBadgeCell.Warn, Line(Facts(backup: Now.LocalDateTime.AddDays(-3)), "Last backup").Tone);

        Assert.Equal(StatusBadgeCell.Info, Line(Facts(sync: false), "Sync").Tone);
        Assert.Equal(StatusBadgeCell.Warn, Line(Facts(synced: Now.AddDays(-2)), "Sync").Tone);
        Assert.Equal(StatusBadgeCell.Bad, Line(Facts(synced: Now.AddDays(-8)), "Sync").Tone);
    }

    [Fact]
    public void A_writable_folder_is_found_and_the_probe_file_is_removed()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-health-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Assert.True(ComputerHealth.CanWrite(folder));
            Assert.Empty(Directory.GetFiles(folder));
            Assert.False(ComputerHealth.CanWrite(Path.Combine(folder, "missing", "deeper")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
