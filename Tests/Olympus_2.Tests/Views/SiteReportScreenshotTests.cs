using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Sync.Contracts;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Tests.Ui;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Messages;
using Olympus_2.Views;
using Olympus_2.Views.Messages;
using SkiaSharp;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5) of a site's reports and the service desk email (QoL D2), as a client and as staff, in both themes and with invented
/// data. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public class SiteReportScreenshotTests
{
    private static readonly DateTime Today = DateTime.Today;
    private static string _folder = "";
    private static string _theme = "";

    private static void Settle(int rounds = 10)
    {
        for (var i = 0; i < rounds; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    /// <summary>Shows the page, runs each step and takes a picture after it, named with the step.</summary>
    private static void Shoot(string name, Control view, params (string Step, Action Do)[] steps)
    {
        var window = new Window { Width = 1500, Height = 950, Content = view };
        window.Show();
        try
        {
            Settle();
            foreach (var (step, act) in steps)
            {
                act();
                Settle();
                using var frame = window.CaptureRenderedFrame();
                frame!.Save(Path.Combine(_folder, $"{name}-{step}-{_theme}.png".Replace("--", "-")), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void ScrollDown(Control view)
    {
        foreach (var scroll in view.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.Classes.Contains("DialogBody"))) scroll.ScrollToEnd();
    }

    private static void None() { }

    [AvaloniaFact]
    public void Screenshots_of_the_sites_reports()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(_folder = folder);
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                _theme = theme.ToLowerInvariant();
                using var seed = new ClientSiteSeed();
                var rated = seed.Session(seed.Ct, Today.AddDays(-20), acknowledged: true);
                seed.Session(seed.Mr, Today.AddMonths(-11), acknowledged: true);
                seed.AddUnit("SN-US", "Ultrasound", "Sono 4", "5");
                var client = seed.AddAccount("jo", AccessLevels.Client);
                Client(seed, client, rated);
                Staff(seed);
                ServiceDesk(seed);
                Limits(seed);
                Groups(seed, client);
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }

    private static void Client(ClientSiteSeed seed, User client, int rated)
    {
        seed.As(client);
        var page = new ClientDashboardViewModel();
        var view = new ClientDashboardView { DataContext = page };
        Shoot("client-dashboard", view,
            ("start", None),
            ("report-change", () => page.ReportUnitChangeCommand.Execute(null)),
            ("report-change-replaced", () => view.GetVisualDescendants().OfType<UnitChangeReportView>().Single().FindControl<RadioButton>("ReplacedChoice")!.IsChecked = true));

        page = new ClientDashboardViewModel();
        view = new ClientDashboardView { DataContext = page };
        Shoot("client-dashboard", view, ("mark-down", () => page.MarkUnitCommand.Execute(page.UnitRows.Single(r => r.Unit.id == seed.Ct.id))));
        page = new ClientDashboardViewModel();
        view = new ClientDashboardView { DataContext = page };
        Shoot("client-dashboard", view, ("rate", () =>
        {
            page.RateVisitCommand.Execute(page.Reports.Single(r => r.SessionId == rated));
            Settle(3);
            var stars = view.GetVisualDescendants().OfType<RateVisitView>().Single().FindControl<ItemsControl>("StarList")!.GetVisualDescendants().OfType<Button>().ToList();
            stars[3].Command!.Execute(stars[3].CommandParameter);
        }));
        page = new ClientDashboardViewModel();
        view = new ClientDashboardView { DataContext = page };
        Shoot("client-dashboard", view, ("download", () => page.DownloadReportsCommand.Execute(null)));

        ClientRequests.ReportUnitChange(seed.Site, SiteReportWrites.UnitReplaced, seed.Mr.id, new ReportedUnit("MRI", "Example", "Signa Two", null, "2"), Today.AddDays(-2), "Installed on Friday", DateTime.Now);
        UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, SiteReportWrites.Down, "No X-rays since this morning", DateTime.Now);
        VisitRatings.Rate(rated, 4, "On time and clear", DateTime.Now);
        Shoot("client-dashboard", new ClientDashboardView { DataContext = new ClientDashboardViewModel() }, ("reported", None));
        var reports = new ClientReportViewerViewModel();
        Shoot("client-reports", new ClientReportViewerView { DataContext = reports }, ("unit-down", () => reports.Reveal(seed.Site, seed.Ct.id)));
    }

    private static void Staff(ClientSiteSeed seed)
    {
        seed.As(seed.Admin);
        var page = new DashboardViewModel();
        var view = new DashboardView { DataContext = page };
        Shoot("staff-dashboard", view, ("reports", None), ("answer-down", () => page.AnswerDownMarkCommand.Execute(page.DownMarkRows.Single())));
        var ratings = new DashboardViewModel();
        Shoot("staff-dashboard", new DashboardView { DataContext = ratings }, ("ratings", () => ratings.ShowVisitRatingsCommand.Execute(null)));

        var site = new SiteWorkspaceViewModel();
        Shoot("staff-site-workspace", new SiteWorkspaceView { DataContext = site },
            ("site", () => site.Show(SiteWorkspaceRequest.Site(seed.Site))), ("unit", () => site.Show(SiteWorkspaceRequest.Unit(seed.Site, seed.Ct.id!.Value))));
        Shoot("staff-equipment-register", new EquipmentManagerView { DataContext = new EquipmentManagerViewModel() }, ("units", None));
        var messages = new MessagesViewModel();
        var request = ClientRequests.Open().First(r => r.Kind == SiteReportWrites.UnitReplaced);
        Shoot("staff-messages", new MessagesView { DataContext = messages }, ("request", () => messages.OpenKey(Olympus_2.Models.Messages.ConversationList.RequestKey(request.Id))));

        var accept = new DashboardViewModel();
        var acceptView = new DashboardView { DataContext = accept };
        Shoot("staff-dashboard", acceptView, ("accepted", () =>
        {
            var button = acceptView.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Equals(b.Content, "Accept"));
            button.Command!.Execute(button.CommandParameter);
        }));
        UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.Confirmed, "We come on Monday", seed.Admin, DateTime.Now);
        Shoot("staff-equipment-register", new EquipmentManagerView { DataContext = new EquipmentManagerViewModel() }, ("confirmed", None));
    }

    private static void ServiceDesk(ClientSiteSeed seed)
    {
        var (id, failed) = ServiceDeskEmailTests.FailedTest(seed);
        TestIssues.OpenForFailures(TestManager.GetSession(id)!, DateTime.Now);
        var issue = TestIssues.Get(seed.Ct.id).First(i => i.TestId == failed.TestId);
        RecordAttachments.Add("TestIssues", issue.Id, "Phantom plate.jpg", ServiceDeskEmailTests.Photo(SKColors.DarkOliveGreen), DateTime.Now);
        var page = new FollowUpsViewModel();
        var view = new FollowUpsView { DataContext = page };
        Shoot("staff-follow-ups", view,
            ("sheet", () =>
            {
                page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
                Settle(4);
                view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SheetEmailServiceDesk").BringIntoView();
            }),
            ("service-desk", () => page.EmailServiceDeskCommand.Execute(null)),
            ("service-desk-end", () => ScrollDown(view)));

        var source = ServiceDeskEmail.ForSession(id);
        var compose = new ServiceDeskEmailViewModel(new ShadUI.DialogManager(), source, service: true) { To = "desk@example.com", SendsLater = true };
        compose.Photos[0].IsIncluded = true;
        var dialog = new ServiceDeskEmailView { DataContext = compose };
        Shoot("staff-service-desk", dialog, ("findings", None), ("send-later", () =>
        {
            compose.SendCommand.Execute(null);
            ScrollDown(dialog);
        }));
    }

    /// <summary>Two sites with a mark each: every number of the Dashboard is the group's once one is chosen; and a unit that stayed Out of service after an answer.</summary>
    private static void Groups(ClientSiteSeed seed, User client)
    {
        seed.As(seed.Admin);
        var (other, unit) = seed.Db.AddSiteAndUnit("Valley Clinic", "SN-VC");
        ClientAccess.SetSites(client.UserId!.Value, [seed.Site, other.SiteID!.Value]);
        var north = HealthSystems.Save(null, "Harbor Group", null, [seed.Site], null, "Region");
        var tested = seed.Session(unit, Today.AddDays(-15), acknowledged: true);
        seed.As(client);
        UnitDownMarks.MarkAsClient(unit.id!.Value, SiteReportWrites.Down, "Table does not move", DateTime.Now);
        VisitRatings.Rate(tested, 2, "Came late", DateTime.Now);
        seed.As(seed.Admin);
        UnitDownMarks.Answer(seed.Ct.id!.Value, SiteReportWrites.Returned, null, seed.Admin, DateTime.Now);
        Db.Execute("UPDATE Units SET ServiceStatus = 'Out of service' WHERE ID = $id", ("$id", seed.Ct.id!.Value));   // another edit won
        var page = new DashboardViewModel();
        Shoot("staff-dashboard", new DashboardView { DataContext = page }, ("all-groups", None),
            ("one-group", () => page.GroupChoice.Selected = page.GroupChoice.Options.Single(o => o.Label.Contains("Harbor Group"))),
            ("one-group-still-out", () => page.AnswerDownMarkCommand.Execute(page.DownMarkRows.Single())));
        var ratings = new DashboardViewModel();
        Shoot("staff-dashboard", new DashboardView { DataContext = ratings }, ("one-group-ratings", () =>
        {
            ratings.GroupChoice.Selected = ratings.GroupChoice.Options.Single(o => o.Label.Contains("Harbor Group"));
            ratings.ShowVisitRatingsCommand.Execute(null);
        }));
        Assert.True(north > 0);

        var invite = InviteClientViewModel.Create(new ShadUI.DialogManager());
        Shoot("staff-invite-client", new InviteClientView { DataContext = invite }, ("access", () => invite.Current = InviteClientViewModel.Step.Access));
        Shoot("staff-plan-test", new PlanUnitTestView { DataContext = new PlanUnitTestViewModel(new ShadUI.DialogManager(), seed.Mr, "Plan the Acceptance Test",
            "The unit is in the register. Test it before patients are imaged.", "New unit", "Acceptance test") }, ("acceptance", None));
    }

    private static void Limits(ClientSiteSeed seed)
    {
        var limited = seed.AddAccount("kim", AccessLevels.Client, ClientArea.Store(["CT"]));
        seed.As(seed.Admin);
        var editor = new UserEditorFields { DataContext = new UserEditorViewModel(new ShadUI.DialogManager(), UserManager.GetUser(limited.UserId!.Value)) };
        Shoot("staff-account-editor", new ScrollViewer { Content = editor }, ("limit", () => editor.GetVisualDescendants().OfType<ModalityLimitView>().Single().BringIntoView()));
        seed.As(limited);
        Shoot("client-limited", new ClientDashboardView { DataContext = new ClientDashboardViewModel() }, ("dashboard", None));
    }
}

