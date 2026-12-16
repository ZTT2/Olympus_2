using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Sync.Contracts;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Messages;
using Olympus_2.ViewModels.Notifications;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>What staff see and click to answer a site's reports (QoL D2): unit changes (Q29), down marks (Q76) and visit ratings (Q48).</summary>
public class SiteReportAnswerTests
{
    private static readonly DateTime Today = DateTime.Today;

    private static void Settle()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Control page) where T : Control
    {
        Settle();
        return page.GetVisualDescendants().OfType<T>().Single();
    }

    private static Button Button(Control page, string text) => page.GetVisualDescendants().OfType<Button>()
        .First(b => b.IsEffectivelyVisible && (Equals(b.Content, text) || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));

    private static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyEnabled);
        button.Command!.Execute(button.CommandParameter);
        Settle();
    }

    private static bool Shows(Control page, string text) =>
        page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && (t.Text ?? t.Inlines?.Text)?.Contains(text) == true);

    private static void In(Control view, Action check)
    {
        var window = TestWindows.Show(view, 2200, 1400);
        try
        {
            Settle();
            check();
        }
        finally
        {
            window.Close();
        }
    }

    private static int Report(ClientSiteSeed seed, User client, string kind, int? unitId, ReportedUnit? unit)
    {
        seed.As(client);
        var id = ClientRequests.ReportUnitChange(seed.Site, kind, unitId, unit, Today.AddDays(-2), "Installed on Friday", DateTime.Now);
        seed.As(seed.Admin);
        return id;
    }

    private static void Mark(ClientSiteSeed seed, User client, string kind, string note)
    {
        seed.As(client);
        UnitDownMarks.MarkAsClient(seed.Ct.id!.Value, kind, note, DateTime.Now);
        seed.As(seed.Admin);
    }

    [AvaloniaFact]
    public void Accept_on_the_dashboard_adds_the_unit_in_one_click_and_suggests_its_acceptance_test()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        var request = Report(seed, client, SiteReportWrites.UnitReplaced, seed.Ct.id, new ReportedUnit("CT", "Example", "Vision 2", null, "1"));
        var page = new DashboardViewModel();
        var view = new DashboardView { DataContext = page };
        In(view, () =>
        {
            Assert.True(Shows(view, "Unit replaced: Example Vision 2 (CT)"));
            Click(Button(view, "Accept"));
            Assert.Equal(SiteReportWrites.Accepted, ClientRequests.Get(request)!.Status);
            var unit = EquipmentManager.GetUnits().Single(u => u.Model == "Vision 2");
            Assert.True(EquipmentManager.GetUnit(seed.Ct.id!.Value)!.IsRetired);

            var plan = Find<PlanUnitTestView>(view);
            Assert.True(Shows(plan, "Plan the Acceptance Test"));
            Assert.True(Shows(plan, "enter it in Edit Unit"));
            ((PlanUnitTestViewModel)plan.DataContext!).Picker.Day = Today.AddDays(5);
            Settle();   // the date box shows the day before the next click, as for a person
            Click(Button(plan, "Plan Test"));
            if (Shows(view, "Press the button again")) Click(Button(plan, "Plan Test"));   // the day is a weekend
            var task = CalendarTaskRepository.GetTasksAssignedTo(seed.Admin.UserId!.Value, DateTime.Now).Single(t => t.UnitId == unit.id);
            Assert.Equal(Today.AddDays(5), task.StartAt);
            Assert.Contains("Acceptance test", task.Description);
            Assert.False(page.HasClientRequests);
        });
    }

    [AvaloniaFact]
    public void A_down_mark_shows_with_who_and_when_and_the_answer_pauses_the_due_date_then_suggests_a_retest()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddMonths(-14));
        var client = seed.AddAccount("jo", AccessLevels.Client);
        Mark(seed, client, SiteReportWrites.Down, "No X-rays");
        var page = new DashboardViewModel();
        var view = new DashboardView { DataContext = page };
        In(view, () =>
        {
            Assert.True(Shows(view, "Example Optima 660: reported down"));
            Assert.True(Shows(view, "jo Example"));
            Assert.Contains(page.NextActions, a => a.Title.Contains("reported down"));
            Assert.Contains(page.Overview!.SitesNeedingAttention, s => s.Overdue == 2);   // still overdue, beside the unit that was never tested
            Click(Button(view, "Answer…"));
            var answer = Find<AnswerDownMarkView>(view);
            Assert.False(answer.FindControl<CheckBox>("RetestBox")!.IsEffectivelyVisible);
            Click(Button(answer, "Save Answer"));
            Assert.False(EquipmentManager.GetUnit(seed.Ct.id!.Value)!.IsInService);
            Assert.False(page.HasClientRequests);
        });

        Mark(seed, client, SiteReportWrites.Back, "New tube");
        var again = new DashboardViewModel();
        var second = new DashboardView { DataContext = again };
        In(second, () =>
        {
            Assert.True(Shows(second, "reported back in use"));
            Click(Button(second, "Answer…"));
            var answer = Find<AnswerDownMarkView>(second);
            Assert.True(answer.FindControl<CheckBox>("RetestBox")!.IsChecked);
            Click(Button(answer, "Save Answer"));
            if (second.GetVisualDescendants().OfType<AnswerDownMarkView>().Any()) Click(Button(answer, "Save Answer"));   // a weekend warning
            Assert.True(EquipmentManager.GetUnit(seed.Ct.id!.Value)!.IsInService);
            Assert.Single(CalendarTaskRepository.GetTasksAssignedTo(seed.Admin.UserId!.Value, DateTime.Now), t => t.UnitId == seed.Ct.id);
        });
    }

    [AvaloniaFact]
    public void Not_down_removes_the_mark_and_the_site_reads_the_answer()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        Mark(seed, client, SiteReportWrites.Down, "Noise in the images");
        var answer = new AnswerDownMarkViewModel(new ShadUI.DialogManager(), seed.Ct, UnitDownMarks.Current()[seed.Ct.id!.Value]) { Note = "It was the phantom" };
        answer.PickCommand.Execute(answer.Choices.Single(c => c.Answer == SiteReportWrites.NotDown));
        answer.SaveCommand.Execute(null);
        Assert.Null(answer.ValidationMessage);
        Assert.True(EquipmentManager.GetUnit(seed.Ct.id!.Value)!.IsInService);
        Assert.Empty(UnitDownMarks.Current());

        seed.As(client);
        var page = new ClientReportViewerViewModel();
        var view = new ClientReportViewerView { DataContext = page };
        In(view, () =>
        {
            page.Reveal(seed.Site, seed.Ct.id);
            Settle();
            Assert.True(Shows(view, "It was the phantom"));
            Assert.Equal(SiteReportDialogs.MarkDownText, page.MarkUnitText);
        });
    }

    [AvaloniaFact]
    public void The_site_workspace_shows_the_reports_as_banners_and_the_ratings_as_a_card()
    {
        using var seed = new ClientSiteSeed();
        var session = seed.Session(seed.Ct, Today.AddDays(-20), acknowledged: true);
        var client = seed.AddAccount("jo", AccessLevels.Client);
        seed.As(client);
        VisitRatings.Rate(session, 4, "On time and clear", DateTime.Now);
        Mark(seed, client, SiteReportWrites.Down, "No X-rays");
        Report(seed, client, SiteReportWrites.UnitRemoved, seed.Mr.id, null);
        var page = new SiteWorkspaceViewModel();
        var view = new SiteWorkspaceView { DataContext = page };
        In(view, () =>
        {
            page.Show(SiteWorkspaceRequest.Site(seed.Site));
            Settle();
            Assert.True(Shows(view, "Reported down by the site (jo Example)"));
            Assert.True(Shows(view, "Its due date runs on until you answer."));
            Assert.True(Shows(view, "Unit removed"));
            Assert.True(Shows(view, "On time and clear"));
            Click(Button(view, "Accept"));
            Assert.True(EquipmentManager.GetUnit(seed.Mr.id!.Value)!.IsRetired);
            Assert.DoesNotContain(page.SiteReportRows, r => r.Text.StartsWith("Unit removed"));

            page.Show(SiteWorkspaceRequest.Unit(seed.Site, seed.Ct.id!.Value));
            Settle();
            Assert.Contains(page.HeaderBadges, b => b.Text == "Reported down by the site");
            Assert.True(Shows(view, "Answer…"));
        });
    }

    [AvaloniaFact]
    public void Messages_accepts_a_unit_change_instead_of_scheduling_it_and_the_bell_tells_both_sides()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        Mark(seed, client, SiteReportWrites.Down, "No X-rays");
        var request = Report(seed, client, SiteReportWrites.UnitAdded, null, new ReportedUnit("CT", "Example", "Vision 2", "SN-NEW", "4"));
        var bell = NotificationBuilder.Build(NotificationSources.Read(seed.Admin.UserId!.Value, DateTime.Now), DateTime.Now);
        var down = Assert.Single(bell, i => i.Kind == NotificationKind.UnitDown);
        Assert.Contains("jo Example", down.Detail);
        Assert.Contains(bell, i => i.Kind == NotificationKind.ClientRequest && i.Title.StartsWith("Unit added"));

        var page = new MessagesViewModel();
        page.OpenKey(Olympus_2.Models.Messages.ConversationList.RequestKey(request));
        Settle();
        Assert.Contains("reported by jo Example", page.RequestText);
        Assert.Equal((true, false), (page.CanAccept, page.CanSchedule));
        page.AcceptUnitChangeCommand.Execute(null);
        Settle();
        Assert.Equal("Accepted", ClientRequests.Get(request)!.Status);
        Assert.StartsWith("Accepted by", page.RequestDecision);

        seed.As(client);
        var mine = NotificationBuilder.Build(NotificationSources.ReadForClient(client), DateTime.Now);
        Assert.Contains(mine, i => i.Kind == NotificationKind.ClientRequest && i.StateText == "Accepted");
        Assert.DoesNotContain(mine, i => i.Kind == NotificationKind.UnitDown);
    }

    [AvaloniaFact]
    public void The_sums_show_every_physicist_to_an_administrator_and_only_the_own_one_to_a_physicist()
    {
        using var seed = new ClientSiteSeed();
        var client = seed.AddAccount("jo", AccessLevels.Client);
        var dana = seed.AddAccount("dana", AccessLevels.Physicist);
        var lee = seed.AddAccount("lee", AccessLevels.Physicist);
        var first = seed.Session(seed.Ct, Today.AddDays(-20), acknowledged: true, physicist: "dana Example");
        var second = seed.Session(seed.Ct, Today.AddDays(-10), acknowledged: true, physicist: "lee Example");
        seed.As(client);
        VisitRatings.Rate(first, 5, "Great", DateTime.Now);
        VisitRatings.Rate(second, 2, "Late", DateTime.Now);
        VisitRatingsViewModel For(User user)
        {
            seed.As(user);
            return new VisitRatingsViewModel(new ShadUI.DialogManager(), user, seed.Site, "Harbor Clinic");
        }

        Assert.Equal(2, For(seed.Admin).Sums.Count);
        Assert.Equal("dana Example", Assert.Single(For(dana).Sums).Physicist);
        Assert.Equal("lee Example", Assert.Single(For(lee).Sums).Physicist);
        var none = For(client);
        Assert.Empty(none.Sums);
        Assert.Empty(none.Ratings);
    }
}
