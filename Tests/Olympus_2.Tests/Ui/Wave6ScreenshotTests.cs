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
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Reporting;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the wave 6 screens the page and tab screenshots do not reach: sections further down a tab, side sheets,
/// dialogs and states (a held email, a recording, the Ask row). Each scenario opens the shell with demonstration data, goes to its
/// screen and is saved dark and light at the laptop (2133 × 1200) and narrow (1700 × 1060) sizes. Set OLYMPUS_UI_SHOTS to an output
/// folder (skipped otherwise); OLYMPUS_UI_SHOTS_ONLY filters by scenario name prefix (or names "Wave6" for all).
/// </summary>
public sealed class Wave6ScreenshotTests
{
    private static readonly (string Name, double Width, double Height)[] Sizes = [("laptop", 2133, 1200), ("narrow", 1700, 1060)];

    private static void Settle(int rounds = 15)
    {
        for (var i = 0; i < rounds; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static PageViewModel Create(ApplicationPageNames page) =>
        page == ApplicationPageNames.DailyQc ? new DailyQcViewModel() : PageScreenshotTests.Create(page);

    private static void Run(HomeViewModel home, string command) =>
        ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(command)!.GetValue(home)!).Execute(null);

    private static void Exec(object vm, string command) =>
        ((System.Windows.Input.ICommand)vm.GetType().GetProperty(command)!.GetValue(vm)!).Execute(null);

    private static void Notify(object vm, params string[] names)
    {
        var raise = typeof(CommunityToolkit.Mvvm.ComponentModel.ObservableObject).GetMethod("OnPropertyChanged",
            BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string)])!;
        foreach (var name in names) raise.Invoke(vm, [name]);
    }

    /// <summary>Scrolls the first visible text block that reads <paramref name="text"/> into view (its section's heading).</summary>
    private static void Reveal(Window window, string text)
    {
        Settle(5);
        var block = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == text)
                    ?? throw new InvalidOperationException($"No visible text \"{text}\".");
        // The heading at the top, with what follows it under (BringIntoView of the block alone leaves it at the bottom edge).
        block.BringIntoView(new Avalonia.Rect(0, 0, block.Bounds.Width, 700));
        Settle(5);
    }

    [AvaloniaFact]
    public void Screenshots_of_the_wave_6_screens()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        var only = (Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        DemoDataService.Add(new DateTime(2026, 12, 1), includeImages: false);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

        var scenarios = new List<(string Name, Action<HomeViewModel, Window> Go)>
        {
            ("Admin-practice-whoreviews", (h, w) => { Run(h, "GoToAdminCommand"); ((AdminViewModel)h.CurrentView!).SelectedTab = AdminViewModel.PracticeTab; Reveal(w, "Who reviews"); }),
            ("Admin-usereditor", (h, w) => { Run(h, "GoToAdminCommand"); Exec(h.CurrentView!, "AddUserCommand"); Reveal(w, "Senior reviewer"); }),
            ("Admin-mailserver", (h, w) =>
            {
                Run(h, "GoToAdminCommand");
                var admin = (AdminViewModel)h.CurrentView!;
                admin.SelectedTab = AdminViewModel.SyncTab;
                Settle();
                admin.MultiUserSync.IsConnected = true;
                admin.MultiUserSync.IsJoined = true;
                Notify(admin.MultiUserSync, "ShowsMailServer");
                Reveal(w, "Mail server");
            }),
            ("Admin-inviteclient", (h, _) => { Run(h, "GoToAdminCommand"); Exec(h.CurrentView!, "InviteClientCommand"); }),
            ("Settings-calendar", (h, _) => { Run(h, "GoToSettingsCommand"); ShowSection(h, "Calendar"); }),
            ("Settings-notifications", (h, _) => { Run(h, "GoToSettingsCommand"); ShowSection(h, "Notifications"); }),
            ("Settings-workdefaults", (h, _) => { Run(h, "GoToSettingsCommand"); ShowSection(h, "Work defaults"); }),
            ("TestEquipment-packinglist", (h, _) => { Run(h, "GoToTestEquipmentCommand"); Settle(); Exec(h.CurrentView!, "PackingListCommand"); }),
            ("DailyQc-scan", (h, _) => OpenDailyQc(h)),
            ("DailyQc-keypad", (h, _) => { OpenDailyQc(h); Settle(); ((DailyQcViewModel)h.CurrentView!).LargeKeypad = true; }),
            ("QualityControl-checklists", (h, _) => { Run(h, "GoToQualityControlCommand"); Settle(); Exec(h.CurrentView!, "OpenChecklistLibraryCommand"); }),
            // The console header with Record Session (the recording pill itself needs a running screen recorder)
            ("SimMed-console", (h, _) => Run(h, "GoToSimMedCommand")),
            ("Shielding-floorplan", (h, _) =>
            {
                Run(h, "GoToShieldingCommand");
                Settle();
                var design = ShieldingManager.GetAllDesigns().First(d => d.UnitID is not null);
                var designUnit = EquipmentManager.GetUnit(design.UnitID!.Value)!;
                var shielding = (ShieldingViewModel)h.CurrentView!;
                shielding.DesignEditor = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, EquipmentManager.GetSite(designUnit.SiteID!.Value)!,
                    designUnit, ShieldingManager.GetDesign(design.DesignID!.Value), shielding.Dialog);
            }),
            ("Search-ask", (h, _) => { h.SearchText = "which units are overdue for testing?"; Settle(40); }),
        };

        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        var failures = new List<string>();
        try
        {
            foreach (var (name, go) in scenarios)
            {
                if (only.Length > 0 && !only.Contains("Wave6") && !only.Any(o => name.StartsWith(o, StringComparison.Ordinal))) continue;
                foreach (var (size, width, height) in Sizes)
                foreach (var theme in new[] { "Dark", "Light" })
                {
                    try
                    {
                        ThemeService.Apply(theme);
                        var home = new HomeViewModel(new PageFactory(Create));
                        var window = new Window { Width = width, Height = height, Content = new HomeView { DataContext = home } };
                        window.Show();
                        Settle();
                        home.Tour.IsOffered = false;
                        go(home, window);
                        Settle();
                        Save(window, folder, $"W6-{name}-{theme.ToLowerInvariant()}-{size}");
                        window.Close();
                        (home.CurrentView as IDisposable)?.Dispose();
                    }
                    catch (Exception e)
                    {
                        failures.Add($"{name} {theme} {size}: {e.GetType().Name}: {e.Message}");
                    }
                }
            }

            // Dialogs opened from the testing screen, in a dialog host the size of the shell.
            var dialogs = new List<(string Name, Action<DialogManager> Show)>
            {
                ("RequestReview-self", d =>
                {
                    d.Register<RequestReviewView, RequestReviewViewModel>();
                    var others = UserManager.GetUsers().Where(u => u.Username != "Admin").Take(3).ToList();
                    d.CreateDialog(new RequestReviewViewModel(d, 1, "Annual survey, 12/1/2026", others, ReviewerRule.SelfApproval, canSelfApprove: true)).Show();
                }),
                ("PackingList-visit", d =>
                {
                    d.Register<PackingListView, PackingListViewModel>();
                    var day = new DateTime(2026, 12, 14);
                    var data = new PackingListData(
                        [new Olympus_2.Models.Dashboard.UpcomingVisit(7, "Annual testing", 3, "North Clinic", day.AddHours(9), day.AddHours(12),
                            [new Olympus_2.Models.Dashboard.VisitUnit(1, "CT 1", "CT", null), new Olympus_2.Models.Dashboard.VisitUnit(2, "Room 2", "DX", null)])],
                        [new InstrumentKit { Name = "CT kit", Modality = "CT", InstrumentIds = { 1, 2 } }],
                        [
                            new TestInstrument { Id = 1, Name = "CT pencil chamber (10 cm)", CalibrationDue = day.AddMonths(6) },
                            new TestInstrument { Id = 2, Name = "RaySafe X2 R/F and MAM", CalibrationDue = day.AddDays(-1) }
                        ],
                        []);
                    d.CreateDialog(new PackingListViewModel(d, data, 1, day)).Show();
                }),
                ("InteractiveReport", d =>
                {
                    d.Register<InteractiveReportView, InteractiveReportViewModel>();
                    var layout = new ReportLayout { Body = [ReportTestContext.Block("heading", "{\"text\":\"Results of the unit\"}", "h"),
                        ReportTestContext.Block("summaryTable", null, "t"), ReportTestContext.Block("readings", null, "r"),
                        ReportTestContext.Block("text", "{\"text\":\"The unit meets the practice's performance criteria.\"}", "x")] };
                    d.CreateDialog(new InteractiveReportViewModel(d, InteractiveReport.Build(layout, ReportTestContext.Sample(), new RenderOptions(ClientCopy: true)))).Show();
                }),
            };
            foreach (var (name, show) in dialogs)
            {
                if (only.Length > 0 && !only.Contains("Wave6") && !only.Any(o => name.StartsWith(o, StringComparison.Ordinal))) continue;
                foreach (var (size, width, height) in Sizes)
                foreach (var theme in new[] { "Dark", "Light" })
                {
                    try
                    {
                        ThemeService.Apply(theme);
                        var manager = new DialogManager();
                        var window = new Window { Width = width, Height = height, Content = new DialogHost { Manager = manager } };
                        window.Show();
                        show(manager);
                        Settle();
                        Save(window, folder, $"W6-{name}-{theme.ToLowerInvariant()}-{size}");
                        window.Close();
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
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>Daily QC opens only for a client technologist (GoToDailyQc); the shell's Open is called directly.</summary>
    private static void OpenDailyQc(HomeViewModel home) =>
        typeof(HomeViewModel).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == "Open" && m.IsGenericMethodDefinition && m.GetParameters().Length == 3).MakeGenericMethod(typeof(DailyQcViewModel))
            .Invoke(home, [ApplicationPageNames.DailyQc, DailyQcViewModel.Title, (Action<DailyQcViewModel>)(_ => { })]);

    private static void ShowSection(HomeViewModel home, string title)
    {
        Settle();
        var settings = (SettingsViewModel)home.CurrentView!;
        var section = settings.AccountSections.Concat(settings.ComputerSections).First(s => s.Title == title);
        settings.ShowSection(section.Key);
    }

    private static void Save(Window window, string folder, string name)
    {
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }
}
