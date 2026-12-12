using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The weekly admin digest (ADM.15).</summary>
public class AdminDigestTests
{
    [Fact]
    public void The_week_starts_on_monday_and_a_dismissed_week_is_not_due()
    {
        Assert.Equal(new DateTime(2026, 12, 7), AdminDigest.WeekOf(new DateTime(2026, 12, 11, 15, 0, 0)));   // Friday
        Assert.Equal(new DateTime(2026, 12, 7), AdminDigest.WeekOf(new DateTime(2026, 12, 13)));             // Sunday
        Assert.Equal(new DateTime(2026, 12, 14), AdminDigest.WeekOf(new DateTime(2026, 12, 14)));            // Monday
        var friday = new DateTime(2026, 12, 11);
        Assert.True(AdminDigest.IsDue(new AdminDigest.State(), friday));
        Assert.False(AdminDigest.IsDue(new AdminDigest.State(DismissedWeek: new DateTime(2026, 12, 7)), friday));
        Assert.True(AdminDigest.IsDue(new AdminDigest.State(DismissedWeek: new DateTime(2026, 12, 7)), new DateTime(2026, 12, 14)));
        Assert.False(AdminDigest.IsDue(new AdminDigest.State(Enabled: false), friday));
    }

    [Fact]
    public void The_lines_warn_about_what_needs_a_look()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0);
        var lines = AdminDigest.Lines(new AdminDigestFacts
        {
            LastBackup = now.AddDays(-9), NewAccounts = 2, SyncConflicts = null, FailedSignIns = 3, DormantAccounts = 1
        }, now);
        Assert.Equal(new[] { "Last backup", "New accounts", "Failed sign-ins", "Not used for 90 days" }, lines.Select(l => l.Title));
        Assert.Equal(StatusBadgeCell.Warn, lines[0].Tone);
        Assert.Equal("1 account", lines[3].Value);
        Assert.Contains(AdminDigest.Lines(new AdminDigestFacts { SyncConflicts = 0 }, now), l => l.Title == "Sync conflicts" && l.Tone == StatusBadgeCell.Ok);
    }

    [AvaloniaFact]
    public async Task The_digest_shows_once_a_week_until_dismissed_or_hidden()
    {
        using var db = TestDatabase.Create();
        var folder = Path.Combine(Path.GetTempPath(), "olympus-digest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel { DigestFolder = folder };
            if (page.DigestLoad is { } started) await started;
            await page.LoadDigestAsync();
            Assert.True(page.IsDigestVisible);
            Assert.Contains(page.DigestLines, l => l.Title == "New accounts");

            page.DismissDigestCommand.Execute(null);
            Assert.False(page.IsDigestVisible);
            await page.LoadDigestAsync();
            Assert.False(page.IsDigestVisible);
            Assert.Equal(AdminDigest.WeekOf(DateTime.Now), AdminDigest.Read(folder).DismissedWeek);

            page.HideDigestCommand.Execute(null);
            Assert.False(AdminDigest.Read(folder).Enabled);
            page.IsDigestEnabled = true;
            Assert.True(AdminDigest.Read(folder).Enabled);
            page.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            Directory.Delete(folder, true);
        }
    }
}
