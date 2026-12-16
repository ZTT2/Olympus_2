using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Money;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Money;
using Olympus_2.ViewModels.Notifications;
using Olympus_2.Views.Money;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Money;

/// <summary>What the user sees of agreements and money (QoL D3): the page, the dialogs, the bell and the site's record.</summary>
public sealed class MoneyPagesTests : IDisposable
{
    private readonly MoneyFixture _f = new();
    private static DateTime Today => MoneyFixture.Today;
    public void Dispose() => _f.Dispose();

    /// <summary>Every text that a control shows.</summary>
    private static List<string> Texts(Control control)
    {
        var window = new Window { Width = 1400, Height = 900, Content = control };
        window.Show();
        for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs();
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text!).ToList();
        window.Content = null;
        window.Close();
        return texts;
    }

    [AvaloniaFact]
    public void A_physicist_sees_what_the_agreement_includes_and_no_price_quote_or_invoice()
    {
        _f.Agreement(_f.NorthId, price: 850.25m);
        Invoices.SaveDraft(_f.Draft(price: 431.50m));
        var admin = Texts(new AgreementsView { DataContext = new AgreementsViewModel() });
        Assert.Contains(admin, t => t.Contains("850.25"));
        Assert.Contains(admin, t => t.StartsWith("Invoices", StringComparison.Ordinal));

        GlobalConfig.currentUser = _f.Physicist;
        var page = new AgreementsViewModel();
        var physicist = Texts(new AgreementsView { DataContext = page });
        Assert.Contains(physicist, t => t.Contains("North Clinic"));
        Assert.Contains(physicist, t => t.Contains("1 × a year"));
        Assert.DoesNotContain(physicist, t => t.Contains("850.25") || t.Contains("431.50") || t.StartsWith("Invoices", StringComparison.Ordinal) || t.StartsWith("Quotes", StringComparison.Ordinal) || t.Contains("utstanding"));
        Assert.Empty(page.Invoices);
        Assert.Null(page.PrimaryText);
        Assert.False(page.CanAdd);
    }

    [AvaloniaFact]
    public void The_page_filters_by_a_site_group_with_the_groups_below_it()
    {
        _f.Agreement(_f.NorthId, title: "North testing");
        _f.Agreement(_f.SouthId, title: "South testing");
        _f.Agreement(null, _f.Group, title: "Whole group");
        var page = new AgreementsViewModel();
        Assert.Equal(3, page.Agreements.Count);
        page.GroupChoice.Key = HealthSystemTree.Read().Find(_f.Region)!.Key;
        Assert.Equal(["North testing"], page.Agreements.Select(a => a.Agreement.Title));
        page.GroupChoice.Key = HealthSystemTree.Read().Find(_f.Group)!.Key;
        Assert.Equal(3, page.Agreements.Count);
        page.Search = "south";
        Assert.Equal(["South testing"], page.Agreements.Select(a => a.Agreement.Title));
    }

    [AvaloniaFact]
    public void An_agreement_to_renew_is_in_the_bell_and_on_the_site_and_both_open_it()
    {
        var id = _f.Agreement(_f.NorthId, end: Today.AddDays(20));
        _f.Agreement(_f.SouthId, end: Today.AddDays(200));
        var notice = Assert.Single(NotificationBuilder.Build(NotificationSources.Read(_f.Admin.UserId!.Value, DateTime.Now), DateTime.Now), i => i.Kind == NotificationKind.AgreementRenewal);
        Assert.Equal(("North Clinic", "Renews soon", false), (notice.Title, notice.StateText, notice.IsFail));
        Assert.Contains("in 20 days", notice.Detail);
        Assert.Equal((ApplicationPageNames.ServiceAgreements, (int?)id), (notice.Destination!.Page, notice.Destination.AgreementId));

        var workspace = new SiteWorkspaceViewModel();
        DashboardDestination? opened = null;
        workspace.OpenElsewhere = d => opened = d;
        workspace.Show(_f.NorthId, null);
        var card = Assert.Single(workspace.OverviewRight, c => c.Title == "Agreement");
        Assert.Contains("in 20 days", Assert.Single(card.Items).Subtitle);
        card.Items[0].Go.Execute(null);
        Assert.Equal(id, opened!.AgreementId);

        ServiceAgreements.Renew(id, Today.AddYears(1));
        Assert.DoesNotContain(NotificationBuilder.Build(NotificationSources.Read(_f.Admin.UserId!.Value, DateTime.Now), DateTime.Now), i => i.Kind == NotificationKind.AgreementRenewal);
    }

    [AvaloniaFact]
    public async Task Expenses_are_entered_one_after_another_each_with_its_receipt()
    {
        var dialog = new VisitExpensesViewModel(new DialogManager(), _f.NorthId, "North Clinic", Today);
        dialog.Amount = "abc";
        dialog.SaveCommand.Execute(null);
        Assert.Equal("Type the amount as a number.", dialog.ValidationMessage);
        (dialog.Kind, dialog.Amount, dialog.Note) = (ExpenseKind.Parking, "12.50", "Garage");
        Assert.False(await dialog.UsePictureAsync("no picture"u8.ToArray(), "a.txt"));
        Assert.True(await dialog.UsePictureAsync(ExpenseAndCapitalPlanTests.PhonePicture(800, 600), "IMG_1.jpg"));
        Assert.True(dialog.HasReceipt);
        dialog.SaveCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);
        Assert.Equal((string.Empty, false), (dialog.Amount, dialog.HasReceipt));   // ready for the next one
        dialog.Amount = "9";
        dialog.SaveCommand.Execute(null);
        Assert.Equal(2, dialog.Items.Count);
        Assert.Contains("21.50", dialog.TotalText);

        dialog.Selected = dialog.Items.Single(i => i.Expense.HasReceipt);
        Assert.Equal((true, "IMG_1.jpg", "Save Expense"), (dialog.HasReceipt, dialog.ReceiptText, dialog.SaveText));
        dialog.RemoveReceiptCommand.Execute(null);
        dialog.SaveCommand.Execute(null);
        Assert.DoesNotContain(dialog.Items, i => i.Expense.HasReceipt);
        dialog.Selected = dialog.Items[0];
        dialog.DeleteCommand.Execute(null);
        Assert.Single(dialog.Items);
        dialog.Day = Today.AddDays(-1);
        Assert.True(dialog.HasNoItems);
    }

    [AvaloniaFact]
    public void The_expenses_are_lines_of_the_mileage_export_for_the_account_that_made_them()
    {
        VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Hotel, 120.50m, "USD", "Admin's night", null);
        GlobalConfig.currentUser = _f.Physicist;
        VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Parking, 7m, "USD", "Pat's garage", null);
        var mine = MileageCsv.Build([], null, MileageCsv.ReadExpenses(Today, Today));
        Assert.Contains("Pat's garage", mine);
        Assert.DoesNotContain("Admin's night", mine);
        GlobalConfig.currentUser = _f.Admin;
        var all = MileageCsv.Build([], null, MileageCsv.ReadExpenses(Today, Today));
        Assert.Contains("Pat's garage", all);
        Assert.Contains("120.50", all);
    }

    [AvaloniaFact]
    public void Work_outside_the_agreement_is_marked_with_a_reason_on_the_visit_or_a_test_and_shows_on_the_draft()
    {
        _f.Agreement(_f.NorthId, line: MoneyFixture.Line("m", AgreementScope.Modality, Modalities.MammoRoom));
        var test = _f.Test(_f.NorthUnit, Today);
        var dialog = new VisitAgreementViewModel(new DialogManager(), _f.NorthId, "North Clinic", Today);
        Assert.Equal(2, dialog.Items.Count);
        dialog.MarkCommand.Execute(dialog.Items[0]);
        Assert.Equal("Type the reason first.", dialog.ValidationMessage);
        dialog.Reason = "The client asked by phone";
        dialog.MarkCommand.Execute(dialog.Items[0]);
        dialog.MarkCommand.Execute(dialog.Items[1]);   // no reason typed: what Olympus found is the reason
        Assert.Contains("The client asked by phone", dialog.Items[0].MarkText);
        Assert.Contains("No line of the agreement covers this unit.", OutsideWork.OfTest(test)!.Reason);
        dialog.UnmarkCommand.Execute(dialog.Items[1]);
        Assert.Null(OutsideWork.OfTest(test));
        Assert.Contains(Texts(new VisitAgreementView { DataContext = dialog }), t => t.Contains("The client asked by phone"));
    }

    [AvaloniaFact]
    public async Task The_capital_plan_takes_a_typed_year_with_its_reason_and_saves_the_pdf()
    {
        byte[]? pdf = null;
        string? told = null;
        var dialog = new CapitalPlanViewModel(new DialogManager(), "Lakeside Health", () => CapitalPlan.Build("Lakeside Health", [_f.NorthId, _f.SouthId], Today), (_, m) => told = m)
        {
            SaveFile = async (name, produce) =>
            {
                pdf = await produce();
                return name;
            }
        };
        Assert.Equal(2, dialog.Units.Count);
        dialog.Selected = dialog.Units.Single(u => u.Unit.UnitId == _f.NorthUnit);
        Assert.Contains("not known", dialog.Selected.Support, StringComparison.OrdinalIgnoreCase);
        dialog.ReplaceByYear = (Today.Year + 4).ToString();
        dialog.SaveUnitCommand.Execute(null);
        Assert.NotNull(dialog.ValidationMessage);   // a year needs a reason
        dialog.Reason = "The client moves in that year";
        dialog.SaveUnitCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);
        Assert.Equal(_f.NorthUnit, dialog.Selected!.Unit.UnitId);
        Assert.Contains((Today.Year + 4).ToString(), dialog.Selected.ReplaceBy);
        await dialog.SavePdfCommand.ExecuteAsync(null);
        Assert.Equal("%PDF"u8.ToArray(), pdf![..4]);
        Assert.StartsWith("Saved ", told);
        Assert.Contains(Texts(new CapitalPlanView { DataContext = dialog }), t => t.Contains("The client moves in that year"));
    }
}
