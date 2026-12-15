using System;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Help;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>What's New (Q24): the text in the app, who sees what, and once per account and update.</summary>
public sealed class WhatsNewTests
{
    private static User Account(int access) => new() { UserId = 41, Username = "other", AccessLevel = access };

    [Fact]
    public void The_text_covers_every_version_from_2_90_and_each_entry_has_a_page_it_opens()
    {
        var versions = WhatsNew.All.Select(v => v.Version.ToString(3)).ToList();
        foreach (var version in new[] { "2.90.0", "2.90.1", "2.90.2", "2.91.0", "2.92.0", "2.93.0" }) Assert.Contains(version, versions);
        Assert.All(WhatsNew.All.SelectMany(v => v.Items), i =>
        {
            Assert.Contains(SearchActions.Pages, p => p.Page == i.Page);
            Assert.True(i.Title.Length is > 3 and <= 50, i.Title);
            Assert.True(i.Text.Length is > 20 and <= 170, i.Title);
            Assert.DoesNotContain("(Q", i.Text);
        });
    }

    [Fact]
    public void An_account_sees_only_newer_versions_and_only_pages_it_may_open()
    {
        var current = new Version(2, 93, 0);
        Assert.Empty(WhatsNew.For(Account(AccessLevels.Client), null, current));
        Assert.Equal(new[] { "2.93.0" }, WhatsNew.For(Account(AccessLevels.Administrator), new Version(2, 92, 0), current).Select(v => v.Version.ToString(3)));
        Assert.Empty(WhatsNew.For(Account(AccessLevels.Administrator), current, current));

        var physicist = WhatsNew.For(Account(AccessLevels.Physicist), null, current).SelectMany(v => v.Items).ToList();
        Assert.DoesNotContain(physicist, i => i.Page == ApplicationPageNames.Admin);
        var trainee = WhatsNew.For(Account(AccessLevels.Trainee), null, current).SelectMany(v => v.Items).ToList();
        Assert.NotEmpty(trainee);
        Assert.DoesNotContain(trainee, i => i.Page == ApplicationPageNames.SiteWorkspace);
    }
}
