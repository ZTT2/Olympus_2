using System;
using System.IO;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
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
        foreach (var version in new[] { "2.90.0", "2.90.1", "2.90.2", "2.91.0", "2.92.0", "2.93.0", "2.94.0", "2.97.0" }) Assert.Contains(version, versions);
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

    [AvaloniaFact]
    public void The_card_opens_once_after_an_update_for_staff_and_never_for_a_client()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var folder = Directory.CreateTempSubdirectory("olympus-whats-new");
        try
        {
            var store = new StartPageStore(() => Path.Combine(folder.FullName, StartPageStore.FileName));
            HomeViewModel SignIn(int id, int access, Version build)
            {
                GlobalConfig.currentUser = null;   // the window opens before anyone signs in
                var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name })) { ShellOptionsStore = store, BuildVersion = build };
                GlobalConfig.currentUser = new User { UserId = id, Username = "u" + id, FirstName = "U", LastName = "Test", AccessLevel = access };
                home.GoToDashboardCommand.Execute(null);
                return home;
            }

            foreach (var id in new[] { 41, 42 })
            {
                var state = store.Load(id);
                state.LastPage = nameof(ApplicationPageNames.Boards);   // an account that worked here before
                store.Save(id, state);
            }

            var first = SignIn(41, AccessLevels.Physicist, new Version(2, 93, 0));
            var item = first.WhatsNewCard!.Items.First(i => i.Page != ApplicationPageNames.Dashboard);
            first.WhatsNewCard.ShowMeCommand.Execute(item);
            Assert.Equal(item.Page, first.CurrentPageName);
            Assert.Null(SignIn(41, AccessLevels.Physicist, new Version(2, 93, 0)).WhatsNewCard);        // once
            Assert.NotNull(SignIn(41, AccessLevels.Physicist, new Version(2, 95, 0)).WhatsNewCard);     // and again after the next update
            Assert.Null(SignIn(42, AccessLevels.Client, new Version(2, 93, 0)).WhatsNewCard);
            Assert.False(SignIn(42, AccessLevels.Client, new Version(2, 93, 0)).CanOpenWhatsNew);
            Assert.Null(SignIn(43, AccessLevels.Physicist, new Version(2, 93, 0)).WhatsNewCard);        // a new account gets the tour
        }
        finally
        {
            GlobalConfig.currentUser = null;
            folder.Delete(recursive: true);
        }
    }
}
