using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The command bar's commands (<see cref="AppCommands"/>) and its list: access, what each opens, order and recent use.</summary>
public sealed class CommandBarTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), "olympus-command-bar-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        if (File.Exists(_file)) File.Delete(_file);
    }

    private static User Account(string who) => who switch
    {
        "client" => new User { UserId = 81, Username = "client.bar", FirstName = "Clara", AccessLevel = AccessLevels.Client },
        "trainee" => new User { UserId = 82, Username = "trainee.bar", FirstName = "Tess", AccessLevel = AccessLevels.Trainee },
        "physicist" => new User { UserId = 83, Username = "phys.bar", FirstName = "Pat", AccessLevel = AccessLevels.Physicist },
        "admin" => new User { UserId = 84, Username = "admin.bar", FirstName = "Ada", AccessLevel = AccessLevels.Administrator },
        _ => throw new ArgumentOutOfRangeException(nameof(who))
    };

    private static readonly ShellViewActions View = new(() => { }, () => { }, () => { }, () => { }, () => { });

    private static HomeViewModel Home(Func<PageViewModel>? settings = null) => new(new PageFactory(name =>
        name == ApplicationPageNames.Settings && settings is not null ? settings() : new PageViewModel { PageName = name }));

    private CommandBarViewModel Bar(params string[] titles)
    {
        var commands = titles.Select(t => new AppCommand(t, t, AppCommands.ActionCategory, () => _ran.Add(t))).ToList();
        return new CommandBarViewModel(() => commands, () => 7) { Store = new CommandBarStore(() => _file) };
    }

    private readonly List<string> _ran = [];

    private static List<string> Titles(CommandBarViewModel bar) => bar.Rows.Select(r => r.Title).ToList();

    [AvaloniaTheory]
    [InlineData("client")]
    [InlineData("trainee")]
    [InlineData("physicist")]
    [InlineData("admin")]
    public void Every_page_command_opens_its_page_and_only_allowed_pages_are_listed(string who)
    {
        var user = GlobalConfig.currentUser = Account(who);
        var home = Home();
        var commands = AppCommands.For(home, user, View);
        Assert.Equal(commands.Count, commands.Select(c => c.Id).Distinct().Count());
        Assert.Equal(commands.Count, commands.Select(c => c.Title).Distinct().Count());

        var pages = commands.Where(c => c.Category == AppCommands.PageCategory).ToList();
        Assert.Equal(SearchActions.Pages.Where(p => p.CanOpen(user)).Select(p => "Open " + p.Label), pages.Select(c => c.Title));
        foreach (var command in pages)
        {
            command.Execute();
            Assert.Equal(command.Id, "page." + home.CurrentPageName);
        }
    }

    [AvaloniaFact]
    public void Commands_that_write_or_manage_follow_the_account()
    {
        bool Offers(string who, string id) => AppCommands.For(Home(), GlobalConfig.currentUser = Account(who), View).Any(c => c.Id == id);
        Assert.True(Offers("physicist", "add-site"));
        Assert.True(Offers("admin", "page.Admin"));
        Assert.False(Offers("physicist", "page.Admin"));
        foreach (var who in new[] { "client", "trainee" })
        {
            foreach (var id in new[] { "add-site", "new-task", "quick-capture", "switch-site", "page.Dashboard", "settings.calendar" })
                Assert.False(Offers(who, id), $"{who}: {id}");
            Assert.True(Offers(who, "sign-out"));
            Assert.True(Offers(who, "page.Settings"));
        }

        Assert.Empty(AppCommands.For(Home(), null, View));
        Assert.DoesNotContain(AppCommands.For(Home(), Account("admin"), null), c => c.Id is "exit" or "search" or "wall-display");
    }

    [AvaloniaFact]
    public void The_shells_newer_actions_are_commands_too()
    {
        var switched = new List<string>();
        var view = View with { OtherPractices = () => [new ShellPractice("p2", "North Physics", () => switched.Add("p2"))] };
        List<AppCommand> Of(string who) => AppCommands.For(Home(), GlobalConfig.currentUser = Account(who), view);

        foreach (var who in new[] { "client", "trainee", "physicist", "admin" }) Assert.Contains(Of(who), c => c.Id == "report-problem");
        Assert.Contains(Of("physicist"), c => c.Id == "new-follow-up");
        Assert.DoesNotContain(Of("client"), c => c.Id == "new-follow-up");
        Assert.DoesNotContain(Of("trainee"), c => c.Id == "new-follow-up");
        Assert.DoesNotContain(Of("physicist"), c => c.Id.StartsWith("tab-", StringComparison.Ordinal));   // no record on screen, no tabs

        var practice = Assert.Single(Of("client"), c => c.Title == "Switch Practice to North Physics");
        practice.Execute();
        Assert.Equal(["p2"], switched);
        Assert.DoesNotContain(AppCommands.For(Home(), Account("admin"), View), c => c.Id.StartsWith("practice.", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public void A_request_from_outside_the_window_closes_the_open_bar()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Account("physicist");
        var home = Home();
        home.CommandBar.Store = new CommandBarStore(() => _file);
        home.CommandBar.Open();
        Assert.True(home.CommandBar.IsOpen);
        home.Take(new AppRequest(AppRequestKind.QuickCapture));
        Assert.Equal((false, true), (home.CommandBar.IsOpen, home.QuickCapture.IsOpen));
    }

    [AvaloniaTheory]
    [InlineData("client")]
    [InlineData("trainee")]
    [InlineData("physicist")]
    [InlineData("admin")]
    public void Every_settings_command_shows_a_section_the_account_has(string who)
    {
        using var db = TestDatabase.Create();
        var user = GlobalConfig.currentUser = Account(who);
        var keys = SettingsIdeasTests.Settings().SectionKeys;
        var offered = AppCommands.For(Home(), user, View).Where(c => c.Category == AppCommands.SettingsCategory).Select(c => c.Id).ToList();
        Assert.NotEmpty(offered);
        Assert.All(offered, id => Assert.Contains(SettingsViewModel.CanonicalSection(id["settings.".Length..]), keys));
    }

    [AvaloniaFact]
    public void A_settings_command_opens_settings_at_its_section()
    {
        using var db = TestDatabase.Create();
        var user = GlobalConfig.currentUser = Account("physicist");
        var home = Home(SettingsIdeasTests.Settings);
        AppCommands.For(home, user, View).Single(c => c.Id == "settings.appearance").Execute();
        Assert.Equal(SettingsViewModel.AppearanceSection, Assert.IsType<SettingsViewModel>(home.CurrentView).CurrentSection!.Key);
    }

    [AvaloniaTheory]
    [InlineData("open settings", "Open Settings")]
    [InlineData("settings", "Open Settings")]
    [InlineData("opset", "Open Settings")]
    [InlineData("go to settings", "Open Settings")]
    [InlineData("preferences", "Open Settings")]
    [InlineData("dash", "Open Dashboard")]
    [InlineData("open site work", "Open Site Workspace")]
    [InlineData("add site", "Add Site")]
    [InlineData("logout", "Sign out")]
    [InlineData("updates", "Check for Updates")]
    [InlineData("appearance", "Open Settings › Appearance")]
    [InlineData("follow ups", "Open Follow-ups")]
    [InlineData("dicom", "Open DICOM Viewer")]
    [InlineData("units", "Open Equipment Manager")]
    [InlineData("shortcuts", "Show the Keyboard Shortcuts")]
    [InlineData("quit", "Exit Olympus…")]
    public void What_people_type_finds_the_command_first(string typed, string title)
    {
        var commands = AppCommands.For(Home(), GlobalConfig.currentUser = Account("physicist"), View);
        Assert.Equal(title, CommandBarViewModel.Find(commands, typed, []).First().Title);
    }

    [Fact]
    public void An_empty_bar_lists_the_recently_used_commands_first()
    {
        var bar = Bar("Open Alpha", "Open Beta", "Open Gamma");
        bar.Open();
        Assert.Equal(["Open Alpha", "Open Beta", "Open Gamma"], Titles(bar));
        bar.Query = "gam";
        bar.Run();
        Assert.False(bar.IsOpen);
        Assert.Equal(["Open Gamma"], _ran);

        bar.Open();
        Assert.Equal(string.Empty, bar.Query);
        Assert.Equal(["Open Gamma", "Open Alpha", "Open Beta"], Titles(bar));
        Assert.Equal([true, false, false], bar.Rows.Select(r => r.IsRecent));
        bar.Query = "open";   // equal matches: the last used first
        Assert.Equal("Open Gamma", bar.Rows[0].Title);

        // Kept per account on this computer.
        Assert.Equal(["Open Gamma"], new CommandBarStore(() => _file).Load(7).Recent);
        Assert.Empty(new CommandBarStore(() => _file).Load(8).Recent);
    }

    [Fact]
    public void Up_and_down_go_round_and_no_match_runs_nothing()
    {
        var bar = Bar("Open Alpha", "Open Beta", "Open Gamma");
        bar.Open();
        Assert.Equal("Open Alpha", bar.Selected!.Title);
        bar.Move(-1);
        Assert.Equal("Open Gamma", bar.Selected!.Title);
        bar.Move(1);
        Assert.Equal("Open Alpha", bar.Selected!.Title);
        bar.MovePage(8);
        Assert.Equal("Open Gamma", bar.Selected!.Title);

        bar.Query = "xyzzy";
        Assert.True(bar.HasNoMatch);
        bar.Run();
        Assert.True(bar.IsOpen);
        Assert.Empty(_ran);
    }

    [AvaloniaFact]
    public void The_key_shown_is_the_accounts_own()
    {
        var search = AppCommands.For(Home(), GlobalConfig.currentUser = Account("physicist"), View).Single(c => c.Id == "search");
        Assert.Equal(KeyMap.FormatKey("Ctrl+K"), new CommandBarRow(search, [], false).KeyText);
        try
        {
            ShortcutBindings.Apply(new Dictionary<string, string> { [KeyMap.Search.Id] = "Ctrl+Shift+J" });
            Assert.Equal(KeyMap.FormatKey("Ctrl+Shift+J"), new CommandBarRow(search, [], false).KeyText);
        }
        finally
        {
            ShortcutBindings.Apply(null);
        }
    }
}
