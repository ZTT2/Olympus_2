using System.IO.Compression;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Sync.Contracts;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>What a client account sees and clicks to report something to its physicist (QoL D2): Q29, Q48, Q76 and the ZIP of Q78.</summary>
public class SiteReportViewsTests
{
    private static readonly DateTime Today = DateTime.Today;

    private static void Settle()
    {
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
    }

    private static T Dialog<T>(Control page) where T : Control
    {
        Settle();
        return page.GetVisualDescendants().OfType<T>().Single();
    }

    private static Button Primary(Control dialog, string text) =>
        dialog.GetVisualDescendants().OfType<DialogFooter>().Single().GetVisualDescendants().OfType<Button>()
            .First(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));

    private static bool Shows(Control page, string text) =>
        page.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && (t.Text ?? t.Inlines?.Text)?.Contains(text) == true)
        || page.GetVisualDescendants().OfType<StatusPill>().Any(p => p.IsEffectivelyVisible && p.Text?.Contains(text) == true);

    /// <summary>Opens the header's ⋯ menu as a person does: its items have no data before that.</summary>
    private static void OpenMenu(Control page)
    {
        var button = page.GetVisualDescendants().OfType<PageHeader>().First().GetVisualDescendants().OfType<Button>().First(b => b.Flyout is MenuFlyout);
        button.Flyout!.ShowAt(button);
        Settle();
    }

    private static void InDashboard(ClientSiteSeed seed, User user, Action<ClientDashboardViewModel, ClientDashboardView> check)
    {
        seed.As(user);
        var page = new ClientDashboardViewModel();
        var view = new ClientDashboardView { DataContext = page };
        var window = TestWindows.Show(view, 2100, 1300);
        try
        {
            Settle();
            check(page, view);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_client_reports_a_replaced_unit_from_the_dashboard_menu_and_sees_it_waiting()
    {
        using var seed = new ClientSiteSeed();
        InDashboard(seed, seed.AddAccount("jo", AccessLevels.Client), (page, view) =>
        {
            OpenMenu(view);
            var item = view.FindControl<MenuItem>("UnitChangeItem")!;
            Assert.True(page.CanRespond);
            item.Command!.Execute(null);
            var dialog = Dialog<UnitChangeReportView>(view);
            dialog.FindControl<RadioButton>("ReplacedChoice")!.IsChecked = true;
            Settle();
            Primary(dialog, "Send Report").Command!.Execute(null);
            Settle();
            Assert.True(Shows(dialog, "Choose the unit that was replaced."));   // nothing was sent
            Assert.Empty(ClientRequests.ForSites(new HashSet<int> { seed.Site }, GlobalConfig.currentUser));

            dialog.FindControl<ComboBox>("OldUnitBox")!.SelectedItem = ((UnitChangeReportViewModel)dialog.DataContext!).SiteUnits.Single(u => u.id == seed.Ct.id);
            Settle();
            Assert.Equal("CT", dialog.FindControl<ComboBox>("ModalityBox")!.SelectedItem);
            dialog.FindControl<TextBox>("MakeBox")!.Text = "Example";
            dialog.FindControl<TextBox>("ModelBox")!.Text = "Vision 2";
            Primary(dialog, "Send Report").Command!.Execute(null);
            Settle();

            var request = Assert.Single(ClientRequests.ForSites(new HashSet<int> { seed.Site }, GlobalConfig.currentUser));
            Assert.Equal((SiteReportWrites.UnitReplaced, seed.Ct.id), (request.Kind, request.UnitId));
            Assert.Equal("Waiting for your physicist", Assert.Single(page.Requests).StatusText);
            Assert.Equal(2, EquipmentManager.GetUnits().Count);   // the register waits for staff
        });
    }

    [AvaloniaFact]
    public void A_client_marks_a_unit_down_on_its_row_and_the_row_still_shows_the_due_test()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddMonths(-14));
        InDashboard(seed, seed.AddAccount("jo", AccessLevels.Client), (page, view) =>
        {
            ClientUnitRow Row() => page.UnitRows.Single(r => r.Unit.id == seed.Ct.id);
            var before = Row().StateText;
            Assert.Equal("Mark Down", Row().MarkText);
            page.MarkUnitCommand.Execute(Row());
            var dialog = Dialog<DecisionNoteView>(view);
            Primary(dialog, "Mark as Down").Command!.Execute(null);
            Settle();
            Assert.True(Shows(dialog, "Say what is wrong with the unit."));
            ((DecisionNoteViewModel)dialog.DataContext!).Note = "No X-rays";
            Primary(dialog, "Mark as Down").Command!.Execute(null);
            Settle();

            Assert.Equal(("Reported down", "Mark Back", before), (Row().DownText, Row().MarkText, Row().StateText));
            Assert.True(Shows(view, "Reported down"));
            Assert.True(EquipmentManager.GetUnit(seed.Ct.id!.Value)!.IsInService);
        });
    }

    [AvaloniaFact]
    public void A_contact_rates_the_visit_of_an_acknowledged_report_once_and_staff_get_no_working_buttons()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddDays(-20), acknowledged: true);
        seed.Session(seed.Mr, Today.AddDays(-10));   // sent, not acknowledged
        InDashboard(seed, seed.AddAccount("jo", AccessLevels.Client), (page, view) =>
        {
            var report = Assert.Single(page.Reports, r => r.CanRate);
            Assert.Equal(seed.Ct.id, report.Unit.id);
            page.RateVisitCommand.Execute(report);
            var dialog = Dialog<RateVisitView>(view);
            Primary(dialog, "Save Rating").Command!.Execute(null);
            Settle();
            Assert.True(Shows(dialog, "Choose 1 to 5 stars."));
            var stars = dialog.FindControl<ItemsControl>("StarList")!.GetVisualDescendants().OfType<Button>().ToList();
            Assert.Equal(5, stars.Count);
            stars[3].Command!.Execute(stars[3].CommandParameter);
            Settle();
            Assert.Equal(4, stars.Count(b => b.Classes.Contains("Active")));
            dialog.FindControl<TextBox>("CommentBox")!.Text = "On time and clear";
            Primary(dialog, "Save Rating").Command!.Execute(null);
            Settle();

            var rated = page.Reports.Single(r => r.SessionId == report.SessionId);
            Assert.Equal("Change Rating", rated.RateText);
            Assert.Contains("You rated the visit 4 of 5", rated.DeliveryAndRatingText);
        });

        InDashboard(seed, seed.Admin, (page, view) =>
        {
            Assert.False(page.CanRespond);
            OpenMenu(view);
            Assert.False(view.FindControl<MenuItem>("UnitChangeItem")!.IsEnabled);
            Assert.False(view.FindControl<MenuItem>("MarkUnitItem")!.IsEnabled);
            page.MarkUnitCommand.Execute(page.UnitRows[0]);
            page.RateVisitCommand.Execute(page.Reports.First());
            Settle();
            Assert.Empty(view.GetVisualDescendants().OfType<DecisionNoteView>());
            Assert.Empty(view.GetVisualDescendants().OfType<RateVisitView>());
        });
    }

    [AvaloniaFact]
    public void The_report_viewer_offers_the_same_reports_to_a_client_and_only_the_download_to_staff()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddDays(-20), acknowledged: true);
        var client = seed.AddAccount("jo", AccessLevels.Client);
        foreach (var user in new[] { client, seed.Admin })
        {
            seed.As(user);
            var page = new ClientReportViewerViewModel();
            var view = new ClientReportViewerView { DataContext = page };
            var window = TestWindows.Show(view, 2200, 1300);
            try
            {
                page.Reveal(seed.Site, seed.Ct.id);
                Settle();
                var isClient = user == client;
                OpenMenu(view);
                Assert.Equal(isClient, view.FindControl<MenuItem>("UnitChangeItem")!.IsVisible);
                Assert.Equal(isClient, view.FindControl<MenuItem>("MarkUnitItem")!.IsVisible);
                Assert.True(view.FindControl<MenuItem>("DownloadReportsItem")!.IsEnabled);
                Assert.Equal(isClient, Shows(view, "Rate it from 1 to 5"));
                if (!isClient) continue;
                page.MarkUnitCommand.Execute(null);
                var dialog = Dialog<DecisionNoteView>(view);
                ((DecisionNoteViewModel)dialog.DataContext!).Note = "Tube arcs";
                Primary(dialog, "Mark as Down").Command!.Execute(null);
                Settle();
                Assert.True(Shows(view, "The next test stays due until then"));
                Assert.Equal(SiteReportDialogs.MarkBackText, page.MarkUnitText);
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public async Task The_zip_holds_the_signed_reports_of_the_year_that_the_client_may_see()
    {
        using var seed = new ClientSiteSeed();
        var year = Today.Year - 1;
        var first = seed.Session(seed.Ct, new DateTime(year, 2, 1));
        var second = seed.Session(seed.Ct, new DateTime(year, 8, 1));
        seed.Session(seed.Ct, new DateTime(year, 9, 1), signed: false);
        seed.Session(seed.Ct, new DateTime(year - 1, 3, 1));
        seed.Session(seed.Mr, new DateTime(year, 5, 1));
        var client = seed.AddAccount("jo", AccessLevels.Client, ClientArea.Store(["CT"]));   // CT only
        seed.As(client);
        var reports = SignedReportArchive.Read(client);
        Assert.Equal(3, reports.Count);
        Assert.All(reports, r => Assert.Equal(seed.Ct.id, r.Unit.id));

        var dialog = new ShadUI.DialogManager();
        (string Name, byte[] Zip)? saved = null;
        var made = new List<int?>();
        var download = new SignedReportsDownloadViewModel(dialog, reports, seed.Site)
        {
            Save = (_, name, zip, _) =>
            {
                saved = (name, zip);
                return Task.FromResult<string?>(name);
            },
            Make = (r, _) =>
            {
                made.Add(r.Session.Id);
                return r.Session.Id == second ? throw new InvalidOperationException("broken") : Task.FromResult(Encoding.ASCII.GetBytes("%PDF-test"));
            }
        };
        Assert.Equal($"{year}", download.Year!.Name);
        Assert.Equal("2 signed reports in one ZIP file, with a list.", download.CountText);
        Assert.DoesNotContain(download.UnitChoices, u => u.Name.Contains("Signa"));
        await download.DownloadCommand.ExecuteAsync(null);
        Assert.Equal([first, second], made.OfType<int>().Order());
        Assert.Contains("Signed reports", saved!.Value.Name);
        Assert.Contains("could not be made", download.ResultText);
        using var zip = new ZipArchive(new MemoryStream(saved.Value.Zip));
        Assert.Equal(2, zip.Entries.Count);   // one report and the list
        using var index = new StreamReader(zip.GetEntry("index.html")!.Open());
        var html = await index.ReadToEndAsync();
        Assert.Contains("Could not be made", html);
        Assert.Contains("1 of 2 reports", html);
    }

    [AvaloniaFact]
    public async Task The_zip_is_made_with_the_client_copy_of_a_real_report()
    {
        using var seed = new ClientSiteSeed();
        seed.Session(seed.Ct, Today.AddDays(-30));
        var (zip, files) = await SignedReportArchive.BuildAsync(SignedReportArchive.Read(seed.Admin, seed.Site), null, CancellationToken.None);
        var file = Assert.Single(files);
        Assert.Null(file.Problem);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(file.Bytes!, 0, 4));
        Assert.NotEmpty(zip);
    }
}
