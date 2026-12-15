using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Notifications;

/// <summary>The practice notice bar (Q83): an administrator posts one line; staff see it until Got it, per account.</summary>
public class PracticeNoticeTests
{
    private static readonly DateTime Today = new(2026, 12, 8);

    [Fact]
    public void Only_an_administrator_posts_and_a_new_line_replaces_the_old_one_and_an_ended_line_does_not_show()
    {
        using var db = TestDatabase.Create();
        var physicist = TestUsers.AddAccount("notice-phys", AccessLevels.Physicist);
        GlobalConfig.currentUser = physicist;
        try
        {
            Assert.ThrowsAny<Exception>(() => PracticeNotices.Post("Closed Friday", null, Today));
            Assert.ThrowsAny<Exception>(PracticeNotices.Clear);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        TestUsers.SignInAsAdmin(db);
        try
        {
            Assert.Null(PracticeNotices.Current(Today));
            Assert.NotNull(PracticeNotices.Problem(" ", null, Today));
            Assert.NotNull(PracticeNotices.Problem("x", Today.AddDays(-1), Today));
            Assert.NotNull(PracticeNotices.Problem(new string('x', PracticeNotices.MaxLength + 1), null, Today));

            PracticeNotices.Post("Office closed Friday", Today.AddDays(3), Today);
            PracticeNotices.Post("Holiday hours from the 24th", Today.AddDays(5), Today);
            Assert.Equal("Holiday hours from the 24th", PracticeNotices.Current(Today)!.Text);
            Assert.Equal("Holiday hours from the 24th", PracticeNotices.Current(Today.AddDays(5))!.Text);   // the last day still shows
            Assert.Null(PracticeNotices.Current(Today.AddDays(6)));
            PracticeNotices.Clear();
            Assert.Null(PracticeNotices.Current(Today));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void Got_it_hides_the_line_for_that_account_only_and_a_new_line_shows_again()
    {
        var path = Path.Combine(Path.GetTempPath(), "olympus-notice-tests", Guid.NewGuid().ToString("N"), NotificationStateStore.FileName);
        var store = new NotificationStateStore(() => path);
        var notice = new PracticeNotice(1, "uid-one", "Office closed Friday", null, "admin", DateTime.UtcNow);
        PracticeNotice? current = notice;
        var staff = new User { UserId = 5, AccessLevel = AccessLevels.Physicist };
        var other = new User { UserId = 6, AccessLevel = AccessLevels.Physicist };
        var client = new User { UserId = 7, AccessLevel = AccessLevels.Client };

        User? signedIn = staff;
        var banner = new PracticeNoticeBannerViewModel(() => signedIn, store, () => Today, _ => current);
        banner.Refresh();
        Assert.True(banner.IsVisible);
        Assert.Equal("Office closed Friday", banner.Text);

        banner.GotItCommand.Execute(null);
        Assert.False(banner.IsVisible);
        banner.Refresh();
        Assert.False(banner.IsVisible);   // stays hidden for this account, also after a new window

        signedIn = other;
        banner.Refresh();
        Assert.True(banner.IsVisible);   // another account on this computer still sees it

        signedIn = client;
        banner.Refresh();
        Assert.False(banner.IsVisible);   // never a client

        signedIn = staff;
        current = new PracticeNotice(2, "uid-two", "New hours", null, "admin", DateTime.UtcNow);
        banner.Refresh();
        Assert.True(banner.IsVisible);
        Assert.Equal("New hours", banner.Text);
        Assert.DoesNotContain("uid-one", store.Load(5).DismissedNotices);   // the old dismissal is dropped

        current = null;
        banner.Refresh();
        Assert.False(banner.IsVisible);
    }
}
