using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Compliance;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of every sidebar page in the shell, with demonstration data, in the dark and light themes at the
/// narrowest layout the app gives (the 0.6 minimum scale on a 1024-wide screen: 1700 × 1060 logical), a common laptop (1920 × 1080
/// at 150 %: 2133 × 1200) and an ultrawide
/// one (3440 × 1440). Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class PageScreenshotTests
{
    // desktop: a 2560 × 1440 monitor at 100 % with the window maximized (the size Zack reviews at).
    private static readonly (string Name, double Width, double Height)[] Sizes =
        [("narrow", 1700, 1060), ("laptop", 2133, 1200), ("desktop", 2530, 1420), ("wide", 3440, 1440)];

    internal static readonly (ApplicationPageNames Page, string Command)[] Pages =
    [
        (ApplicationPageNames.Dashboard, "GoToDashboardCommand"),
        (ApplicationPageNames.SiteWorkspace, "GoToSiteWorkspaceCommand"),
        (ApplicationPageNames.EquipmentManager, "GoToEquipmentManagerCommand"),
        (ApplicationPageNames.Boards, "GoToBoardsCommand"),
        (ApplicationPageNames.Messages, "GoToMessagesCommand"),
        (ApplicationPageNames.FollowUps, "GoToFollowUpsCommand"),
        (ApplicationPageNames.QualityControl, "GoToQualityControlCommand"),
        (ApplicationPageNames.Dosimetry, "GoToDosimetryCommand"),
        (ApplicationPageNames.TestEquipment, "GoToTestEquipmentCommand"),
        (ApplicationPageNames.Shielding, "GoToShieldingCommand"),
        (ApplicationPageNames.DicomViewer, "GoToDicomViewerCommand"),
        (ApplicationPageNames.Simulation, "GoToSimulationCommand"),
        (ApplicationPageNames.SimMed, "GoToSimMedCommand"),
        (ApplicationPageNames.SimPhysics, "GoToSimPhysicsCommand"),
        (ApplicationPageNames.Cbt, "GoToCbtCommand"),
        (ApplicationPageNames.Resource, "GoToResourcesCommand"),
        (ApplicationPageNames.TestSuites, "GoToTestSuitesCommand"),
        (ApplicationPageNames.ReportTemplates, "GoToReportTemplatesCommand"),
        (ApplicationPageNames.Compliance, "GoToComplianceCommand"),
        (ApplicationPageNames.Admin, "GoToAdminCommand"),
        (ApplicationPageNames.Settings, "GoToSettingsCommand"),
        (ApplicationPageNames.ClientDashboard, "GoToClientDashboardCommand"),
        (ApplicationPageNames.ClientReportViewer, "GoToClientReportViewerCommand"),
        (ApplicationPageNames.HealthSystems, "GoToHealthSystemsCommand"),
        (ApplicationPageNames.ServiceAgreements, "GoToServiceAgreementsCommand"),
        (ApplicationPageNames.DailyQc, "GoToDailyQcCommand"),
        (ApplicationPageNames.Logbook, "GoToLogbookCommand"),
    ];

    /// <summary>
    /// Opens a page of <see cref="Pages"/> in the shell by its sidebar command. Daily QC (a client technologist) and the Logbook (a
    /// trainee) have a command that does nothing for the administrator of these tests: the shell's Open is called directly for them.
    /// </summary>
    internal static void Go(HomeViewModel home, ApplicationPageNames page, string command)
    {
        switch (page)
        {
            case ApplicationPageNames.DailyQc:
                OpenDirectly<DailyQcViewModel>(home, page, DailyQcViewModel.Title);
                break;
            case ApplicationPageNames.Logbook:
                OpenDirectly<LogbookViewModel>(home, page, LogbookViewModel.Title);
                break;
            default:
                ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(command)!.GetValue(home)!).Execute(null);
                break;
        }
    }

    private static void OpenDirectly<TPage>(HomeViewModel home, ApplicationPageNames page, string title) where TPage : PageViewModel =>
        typeof(HomeViewModel).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == "Open" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3).MakeGenericMethod(typeof(TPage))
            .Invoke(home, [page, title, (Action<TPage>)(_ => { })]);

    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    internal static PageViewModel Create(ApplicationPageNames page) => page switch
    {
        ApplicationPageNames.Dashboard => new DashboardViewModel(),
        ApplicationPageNames.EquipmentManager => new EquipmentManagerViewModel(),
        ApplicationPageNames.Resource => new ResourceViewModel(),
        ApplicationPageNames.Shielding => new ShieldingViewModel(),
        ApplicationPageNames.Admin => new AdminViewModel(),
        ApplicationPageNames.TestSuites => new TestSuitesViewModel(),
        ApplicationPageNames.Settings => new SettingsViewModel(),
        ApplicationPageNames.ClientDashboard => new ClientDashboardViewModel(),
        ApplicationPageNames.ClientReportViewer => new ClientReportViewerViewModel(),
        ApplicationPageNames.TestEquipment => new TestEquipmentViewModel(),
        ApplicationPageNames.QualityControl => new QualityControlViewModel(),
        ApplicationPageNames.Dosimetry => new DosimetryViewModel(),
        ApplicationPageNames.FollowUps => new FollowUpsViewModel(),
        ApplicationPageNames.DicomViewer => new DicomViewerViewModel(),
        ApplicationPageNames.ReportTemplates => new ReportTemplatesViewModel(),
        ApplicationPageNames.Boards => new Olympus_2.ViewModels.Boards.BoardsViewModel(),
        ApplicationPageNames.Messages => new Olympus_2.ViewModels.Messages.MessagesViewModel(),
        ApplicationPageNames.Simulation => new Olympus_2.ViewModels.Simulation.SimulationViewModel(),
        ApplicationPageNames.SimMed => new SimMedViewModel(),
        ApplicationPageNames.Cbt => new CbtViewModel(),
        ApplicationPageNames.SimPhysics => new SimPhysicsViewModel(),
        ApplicationPageNames.SiteWorkspace => new SiteWorkspaceViewModel(),
        ApplicationPageNames.Compliance => new Olympus_2.ViewModels.Compliance.ComplianceViewModel(),
        ApplicationPageNames.HealthSystems => new HealthSystemsViewModel(),
        ApplicationPageNames.ServiceAgreements => new Olympus_2.ViewModels.Money.AgreementsViewModel(),
        ApplicationPageNames.DailyQc => new DailyQcViewModel(),
        ApplicationPageNames.Logbook => new LogbookViewModel(),
        _ => new PageViewModel { PageName = page },
    };

    /// <summary>
    ///     The Style the screenshots are taken in: OLYMPUS_UI_SHOTS_STYLE, else the default style (Crystal). Applied for the
    ///     run and set back to Modern (the style tests run in) afterwards.
    /// </summary>
    internal static void ApplyShotStyle()
    {
        // OLYMPUS_UI_SHOTS_SOLID=1: with Reduce transparency on (the translucent styles draw their panels solid).
        UiScaleService.Settings.ReduceTransparency = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_SOLID") == "1";
        UiStyleService.Apply(Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_STYLE") is { Length: > 0 } style ? style : UiStyleService.DefaultName);
        UiStyleService.Refresh();
    }

    internal static void RestoreStyle()
    {
        UiScaleService.Settings.ReduceTransparency = false;
        UiStyleService.Apply(UiStyleService.ModernName);
        UiStyleService.Refresh();
    }

    internal static void Settle()
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_every_page()
    {
        var folder = Folder();
        if (folder is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var failures = new List<string>();
        try
        {
            // OLYMPUS_UI_SHOTS_STYLE: the style to shoot in, each file named with it. Unset: the default style (Crystal), names without it.
            ApplyShotStyle();
            var shotStyle = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_STYLE") ?? "";
            // OLYMPUS_UI_SHOTS_CODING: colour coding levels to shoot ("Off,Quiet,Balanced,Bold"), each file named with its level;
            // OLYMPUS_UI_SHOTS_SIZES: sizes to shoot ("laptop"). Unset: the account's level and every size.
            var levels = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_CODING") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var sizes = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_SIZES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            foreach (var level in levels.Length == 0 ? [""] : levels)
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                foreach (var (page, command) in Pages)
                {
                    if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(page.ToString())) continue;
                    foreach (var (size, width, height) in Sizes)
                    {
                        if (sizes.Length > 0 && !sizes.Contains(size)) continue;
                        try
                        {
                            var home = new HomeViewModel(new PageFactory(Create));
                            if (level.Length > 0) ColourCodingService.Apply(ColourCodingService.Parse(level));
                            var window = new Window { Width = width, Height = height, Content = new HomeView { DataContext = home } };
                            window.Show();
                            Settle();
                            Go(home, page, command);
                            Settle();
                            using var frame = window.CaptureRenderedFrame();
                            frame!.Save(Path.Combine(folder, $"{page}-{theme.ToLowerInvariant()}-{size}{(level.Length > 0 ? "-" + level.ToLowerInvariant() : "")}{(shotStyle.Length > 0 ? "-" + shotStyle.ToLowerInvariant() : "")}.png"), new PngBitmapEncoderOptions());
                            window.Close();
                            (home.CurrentView as IDisposable)?.Dispose();
                        }
                        catch (Exception e)
                        {
                            failures.Add($"{page} {theme} {size}: {e.GetType().Name}: {e.Message}");
                        }
                    }
                }
            }
        }
        finally
        {
            RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    /// Each tab of each page's main tab bar (the largest <see cref="TabControl"/> on screen), with a site or unit open where the
    /// page needs one: dark at the narrow layout and light at the wide one. Files are &lt;scenario&gt;-tab&lt;n&gt;-&lt;header&gt;-….png.
    /// </summary>
    [AvaloniaFact]
    public void Screenshots_of_every_tab()
    {
        var folder = Folder();
        if (folder is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var unit = EquipmentManager.GetUnits().First(u => u.SiteID is not null);
        var siteId = unit.SiteID!.Value;
        var unitId = unit.id!.Value;

        var scenarios = new List<(string Name, Action<HomeViewModel> Go)>
        {
            ("SiteWorkspace-site", h => h.OpenSiteWorkspace(siteId, null)),
            ("SiteWorkspace-unit", h => h.OpenSiteWorkspace(siteId, unitId)),
            ("EquipmentManager-unit", h => h.OpenDashboardDestination(new DashboardDestination(ApplicationPageNames.EquipmentManager, siteId, unitId, 0))),
        };
        // A conversation open on the Messages page (item 30), with a record card.
        var conversation = Olympus_2.Models.Messages.Conversations.StartAndSend(siteId, "Room 2 door interlock",
            Olympus.Sync.Contracts.ClientWrites.MessageConversation, null, null, "The door interlock sticks after the service. Can you check it on your next visit?",
            new Olympus_2.Models.Messages.MessageCard(Olympus_2.Models.Messages.MessageCardKind.Unit, unitId), null, DateTime.Now);
        scenarios.Add(("Messages-open", h => h.OpenMessages(Olympus_2.Models.Messages.ConversationList.MessageKey(conversation))));
        // The Equipment Manager's Insights view (EQM.18): the analytics cards and their labelled bars.
        scenarios.Add(("EquipmentManager-insights", h =>
        {
            h.GoToEquipmentManagerCommand.Execute(null);
            if ((h.CurrentView as EquipmentManagerViewModel)?.Register is { } register)
                register.Filters.ViewMode = EquipmentRegisterViewModel.InsightsMode;
        }));
        // The header search box (Ctrl+K) with text typed and its results list open (the list draws in the window's overlay, so it is in the same shot).
        scenarios.Add(("Search-typed", h => h.SearchText = "CT"));
        // Test Suites › Suites with the New suite form open.
        scenarios.Add(("TestSuites-newsuite", h =>
        {
            h.GoToTestSuitesCommand.Execute(null);
            if (h.CurrentView is TestSuitesViewModel suites) suites.List.IsNewSuiteOpen = true;
        }));
        foreach (var (page, command) in Pages)
            if (page is not ApplicationPageNames.SiteWorkspace and not ApplicationPageNames.EquipmentManager)
                scenarios.Add((page.ToString(), h => Go(h, page, command)));

        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var failures = new List<string>();
        try
        {
            // The same OLYMPUS_UI_SHOTS_STYLE, _CODING (one level) and _SIZES (each size in both themes) as above.
            ApplyShotStyle();
            var shotStyle = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_STYLE") ?? "";
            var level = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_CODING") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var sizes = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_SIZES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var shots = sizes.Length == 0
                ? new[] { ("Dark", "narrow", 1700.0, 1060.0), ("Light", "wide", 3440.0, 1440.0) }
                : Sizes.Where(s => sizes.Contains(s.Name)).SelectMany(s => new[] { ("Dark", s.Name, s.Width, s.Height), ("Light", s.Name, s.Width, s.Height) }).ToArray();
            var suffix = (level.Length > 0 ? "-" + level.ToLowerInvariant() : "") + (shotStyle.Length > 0 ? "-" + shotStyle.ToLowerInvariant() : "");
            foreach (var (name, go) in scenarios)
            {
                if (!string.IsNullOrEmpty(only) && !only.Split(',').Any(o => name.StartsWith(o, StringComparison.Ordinal))) continue;
                foreach (var (theme, size, width, height) in shots)
                {
                    try
                    {
                        ThemeService.Apply(theme);
                        var home = new HomeViewModel(new PageFactory(Create));
                        if (level.Length > 0) ColourCodingService.Apply(ColourCodingService.Parse(level));
                        var window = new Window { Width = width, Height = height, Content = new HomeView { DataContext = home } };
                        window.Show();
                        Settle();
                        go(home);
                        Settle();
                        var tabs = window.GetVisualDescendants().OfType<TabControl>().Where(t => t.IsEffectivelyVisible && t.ItemCount > 1)
                            .OrderByDescending(t => t.Bounds.Width * t.Bounds.Height).FirstOrDefault();
                        var count = tabs?.ItemCount ?? 1;
                        for (var i = 0; i < count; i++)
                        {
                            var header = "only";
                            if (tabs is not null)
                            {
                                tabs.SelectedIndex = i;
                                Settle();
                                header = (tabs.ContainerFromIndex(i) as TabItem)?.Header?.ToString() ?? i.ToString();
                                header = new string(header.Where(char.IsLetterOrDigit).Take(24).ToArray());
                            }

                            using var frame = window.CaptureRenderedFrame();
                            frame!.Save(Path.Combine(folder, $"{name}-tab{i}-{header}-{theme.ToLowerInvariant()}-{size}{suffix}.png"), new PngBitmapEncoderOptions());
                        }

                        window.Close();
                        (home.CurrentView as IDisposable)?.Dispose();
                    }
                    catch (Exception e)
                    {
                        failures.Add($"{name} {theme} {size}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }
        }
        finally
        {
            RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
