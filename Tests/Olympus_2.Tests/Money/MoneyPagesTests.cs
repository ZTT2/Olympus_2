using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Money;
using Olympus_2.Services.Notifications;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Money;
using Olympus_2.ViewModels.Notifications;
using Olympus_2.ViewModels.Planning;
using Olympus_2.Views;
using Olympus_2.Views.Money;
using Olympus_2.Views.Planning;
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

    [AvaloniaFact]
    public void Visit_expenses_open_over_the_mileage_dialog_and_closing_them_leaves_it_open()
    {
        var dialogs = new DialogManager();
        var window = new Window { Width = 1300, Height = 1000, Content = new DialogHost { Manager = dialogs } };
        window.Show();
        try
        {
            void Run() { for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }
            T? Shown<T>() where T : Control => window.GetVisualDescendants().OfType<T>().FirstOrDefault(v => v.IsEffectivelyVisible);
            VisitMileageViewModel.Show(dialogs, new VisitMileageViewModel(dialogs, _f.NorthId, "North Clinic", Today), () => { });
            Run();
            var mileage = Shown<VisitMileageView>();
            Assert.NotNull(mileage);
            ((VisitMileageViewModel)mileage.DataContext!).ShowExpensesCommand.Execute(null);
            Run();
            var expenses = Shown<VisitExpensesView>();
            Assert.NotNull(expenses);
            ((VisitExpensesViewModel)expenses.DataContext!).CloseCommand.Execute(null);
            Run();
            Assert.Null(Shown<VisitExpensesView>());
            Assert.NotNull(Shown<VisitMileageView>());
        }
        finally { window.Close(); }
    }

    private static string Mileage(ExportSchedule schedule) => System.Text.Encoding.UTF8.GetString(ExportSchedules.MakeFile(schedule, DateTime.Now).Data);

    private void TwoExpensesLastMonth()
    {
        var lastMonth = new DateTime(Today.Year, Today.Month, 1).AddMonths(-1);
        VisitExpenses.Save(0, _f.NorthId, lastMonth.AddDays(3), ExpenseKind.Hotel, 120.50m, "USD", "North night", null);
        VisitExpenses.Save(0, _f.SouthId, lastMonth.AddDays(4), ExpenseKind.Meal, 18m, "USD", "South lunch", null);
    }

    [AvaloniaFact]
    public void A_mileage_schedule_from_before_the_expenses_never_sends_them_until_a_person_chooses_it()
    {
        TwoExpensesLastMonth();
        var folder = Directory.CreateTempSubdirectory("olympus-mileage").FullName;
        try
        {
            // The file as the version before this one wrote it.
            File.WriteAllText(Path.Combine(folder, ExportScheduleStore.FileName), $$$"""
                {"{{{_f.Admin.UserId}}}":{"Schedules":[{"Id":"old","Source":{{{(int)ExportSource.Mileage}}},"Frequency":0,"TimeOfDay":"08:00","Format":1,"ListName":"Mileage","Recipients":["pat@example.test"],"NamesFilters":true,"ColumnFilters":[],"Active":true}]}}
                """);
            var store = new ExportScheduleStore(() => Path.Combine(folder, ExportScheduleStore.FileName));
            ExportSchedule Stored() => Assert.Single(store.Load(_f.Admin.UserId!.Value).Schedules);
            ScheduleExportViewModel Dialog() => new(new DialogManager(), Stored(), false, store: store, userId: () => _f.Admin.UserId, practiceAddresses: () => ["pat@example.test"]);
            Assert.Equal(ExportSource.Mileage, Stored().Source);
            Assert.DoesNotContain("North night", Mileage(Stored()));
            Assert.DoesNotContain("120.5", Mileage(Stored()));

            var untouched = Dialog();
            Assert.Contains("without the visit expenses", untouched.WhatIsSent);
            untouched.SaveCommand.Execute(null);   // saved again without choosing: still mileage only
            Assert.DoesNotContain("North night", Mileage(Stored()));

            var dialog = Dialog();
            Assert.Contains(Texts(new ScheduleExportView { DataContext = dialog }), t => t.Contains("expenses"));
            dialog.IncludeExpenses = true;
            Assert.Contains("with the visit expenses that you may see: hotel, meals and other costs, with names and notes", dialog.WhatIsSent);
            dialog.SaveCommand.Execute(null);
            Assert.Contains("North night", Mileage(Stored()));
        }
        finally { Directory.Delete(folder, true); }
    }

    [AvaloniaFact]
    public void A_scheduled_mileage_list_has_the_chosen_expenses_and_a_site_filter_holds_for_them()
    {
        TwoExpensesLastMonth();
        string File(params string[] filters) => Mileage(new ExportSchedule
        {
            Source = ExportSource.Mileage, Format = ExportFormat.Csv, ListName = "Mileage", NamesFilters = true, ColumnFilters = [.. filters], Recipients = ["pat@example.test"], IncludeExpenses = true
        });
        var all = File();
        Assert.Contains("North night", all);
        Assert.Contains("120.5", all);
        Assert.Contains("South lunch", all);
        var north = File("Site: North Clinic");
        Assert.Contains("North night", north);
        Assert.DoesNotContain("South lunch", north);
    }

    [AvaloniaFact]
    public void The_history_of_an_expense_shows_to_its_own_account_and_the_administrators_only()
    {
        UserManager.SaveAccount(new User { Username = "o'neil", FirstName = "Oona", LastName = "Example", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false);
        GlobalConfig.currentUser = _f.Physicist;
        VisitExpenses.Save(0, _f.NorthId, Today, ExpenseKind.Hotel, 99m, "USD", null, null);
        Assert.Contains(AuditTrail.Recent(), e => e.Entity == VisitExpenses.Entity);
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "o'neil");
        Assert.DoesNotContain(AuditTrail.Recent(), e => e.Entity == VisitExpenses.Entity);
        GlobalConfig.currentUser = _f.Admin;
        VisitExpenses.Save(VisitExpenses.OfVisit(_f.NorthId, Today).Single().Id, _f.NorthId, Today, ExpenseKind.Hotel, 89m, "USD", null, null);   // a correction is in the history of its person too
        GlobalConfig.currentUser = _f.Physicist;
        Assert.Equal(["Admin", "pat"], AuditTrail.Recent().Where(e => e.Entity == VisitExpenses.Entity).Select(e => e.UserName).Order(StringComparer.Ordinal));
        GlobalConfig.currentUser = _f.Admin;
        Assert.Contains(AuditTrail.Recent(), e => e.Entity == VisitExpenses.Entity);
    }

    [AvaloniaFact]
    public void The_text_field_of_a_mark_is_named_after_its_label()
    {
        var view = new Olympus_2.Views.Money.MoneyMarkView { DataContext = new MoneyMarkViewModel(new DialogManager(), "Mark Paid", "", "Save", (_, _) => { }) { TextLabel = "Payment reference" } };
        Assert.Equal("Payment reference", Avalonia.Automation.AutomationProperties.GetName(view.FindControl<Avalonia.Controls.TextBox>("TextField")!));
    }

    [AvaloniaFact]
    public void Back_to_draft_of_a_refused_invoice_first_says_that_it_gets_a_new_number()
    {
        var invoice = Invoices.Issue(Invoices.SaveDraft(_f.Draft()));
        Assert.NotNull(invoice.Number);
        SyncStore.EnsureSchema();
        using (var connection = Db.Open())
            Db.Execute(connection, $"""
                                    INSERT INTO SyncOutbox (TableName, RowUid, ChangedAt, LocalVersion, State, BlockReason)
                                    SELECT 'Invoices', Uid, '2026-12-15T00:00:00.000Z', 1, 'Blocked', 'duplicate' FROM Invoices WHERE ID = {invoice.Id}
                                    ON CONFLICT (TableName, RowUid) DO UPDATE SET State = 'Blocked', BlockReason = 'duplicate'
                                    """);
        var page = new AgreementsViewModel();
        page.SelectedInvoice = page.Invoices.Single(i => i.Document.Id == invoice.Id);
        Assert.True(page.InvoiceWaits);
        var window = new Window { Width = 1300, Height = 1000, Content = new DialogHost { Manager = page.Dialog } };
        window.Show();
        try
        {
            void Run() { for (var i = 0; i < 5; i++) Dispatcher.UIThread.RunJobs(); }
            page.ReopenInvoiceCommand.Execute(null);
            Run();
            var texts = string.Join(" ", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.Contains("gets a new number", texts);
            Assert.Contains($"keeps the old one, {invoice.NumberText}", texts);
            Assert.Equal(invoice.Number, Invoices.Get(invoice.Id)!.Number);   // nothing changes before the answer
            var answer = window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == "Back to Draft");
            answer.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            answer.Command?.Execute(answer.CommandParameter);
            Run();
            Assert.True(Invoices.Get(invoice.Id) is { IsDraft: true, Number: null });
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void An_account_that_cannot_change_agreements_gets_no_add_button()
    {
        _f.Agreement(_f.NorthId);
        Assert.NotNull(new AgreementsViewModel().PrimaryCommand);
        GlobalConfig.currentUser = _f.Physicist;
        Assert.Null(new AgreementsViewModel().PrimaryCommand);
    }
}
