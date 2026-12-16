using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Money;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Money;
using Olympus_2.Tests.Money;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Money;
using Olympus_2.ViewModels.Planning;
using Olympus_2.Views;
using Olympus_2.Views.Money;
using Olympus_2.Views.Planning;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Ui;

/// <summary>Pictures of agreements and money (QoL D3) and of every PDF page, for the visual review: OLYMPUS_UI_SHOTS is the output folder.</summary>
public sealed class MoneyScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static void Shoot(Control control, object data, string folder, string name, string theme, double width = 1100, double height = 860)
    {
        control.DataContext = data;
        var window = new Window { Width = width, Height = height, Content = control };
        window.Show();
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"Money-{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Content = null;
        window.Close();
    }

    private static void ShootPdf(byte[] pdf, string folder, string name)
    {
        for (var i = 0; i < PdfDrawingImporter.PageCount(pdf); i++)
        {
            var page = PdfDrawingImporter.RenderPage(pdf, i);
            using var bitmap = DicomViewerViewModel.ToBitmap(page.Width, page.Height, page.Bgra);
            bitmap.Save(Path.Combine(folder, $"Money-pdf-{name}-{i + 1}.png"), new PngBitmapEncoderOptions());
        }
    }

    [AvaloniaFact]
    public async Task Screenshots_of_agreements_and_money()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var only = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_ONLY");
        if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains("Money")) Assert.Skip("Not in OLYMPUS_UI_SHOTS_ONLY.");
        Directory.CreateDirectory(folder);

        using var f = new MoneyFixture();
        var today = MoneyFixture.Today;
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            var opened = MoneySettings.Load();
            (opened with { TaxLabel = "Sales tax", TaxRate = 8.25m, PaymentText = "Pay by bank transfer within 30 days.\nQuestions: accounts@practice.test" }).Save(opened);
            AgreementLine[] lines =
            [
                MoneyFixture.Line("a", AgreementScope.Modality, Modalities.CT, text: "CT annual performance evaluation"),
                MoneyFixture.Line("b", AgreementScope.Any, times: 1, text: "Radiography and fluoroscopy annual survey"),
                MoneyFixture.Line("c", AgreementScope.Any, times: null, per: PricePer.Visit, text: "Travel, per visit"),
                MoneyFixture.Line("d", AgreementScope.Any, times: null, per: PricePer.Year, text: "Radiation safety officer support")
            ];
            int Agree(string title, int? site, int? group, DateTime from, DateTime end, bool renews) => ServiceAgreements.Save(
                new ServiceAgreement(0, title, site, group, from, end, renews, 60, "LH-2026-014", "The site wants two weeks of notice before a visit.", lines, string.Empty), "USD",
                new Dictionary<string, AgreementPrice> { ["a"] = new(1250m, false), ["b"] = new(480m, false), ["c"] = new(150m, false), ["d"] = new(2400m, true) });
            var north = Agree("Annual physics services", f.NorthId, null, today.AddMonths(-11), today.AddDays(24), true);
            Agree("Health system agreement", null, f.Group, today.AddMonths(-5), today.AddMonths(19), true);
            Agree("Trial year", f.SouthId, null, today.AddMonths(-13), today.AddDays(-12), false);

            f.Test(f.NorthUnit, today.AddDays(-40));
            f.Test(f.NorthUnit, today.AddDays(-400), TestStatus.Fail);
            f.Test(f.SouthUnit, today.AddDays(-9));
            var second = f.Test(f.NorthUnit, today, TestStatus.Fail);
            Db.Execute("UPDATE Units SET InstallDate = $d WHERE ID = $id", ("$d", today.AddYears(-9).AddMonths(-3).ToIsoDay()), ("$id", f.NorthUnit));
            OutsideWork.MarkTest(second, "Repeat after the tube change, asked for by phone");

            var client = f.Client(site: f.NorthId);
            var visits = BillableVisits.For(client, [], today);
            var paid = Invoices.SaveDraft(BillableVisits.Draft(client, [visits[0]], today.AddDays(-39)));
            Invoices.Issue(paid);
            Invoices.MarkSent(paid, today.AddDays(-38));
            Invoices.MarkPaid(paid, today.AddDays(-10), "Transfer 4471");
            var late = Invoices.SaveDraft(f.Draft(1980m) with { InvoiceDate = today.AddDays(-50), DueDate = today.AddDays(-20) });
            Invoices.Issue(late);
            Invoices.MarkSent(late, today.AddDays(-50));
            var open = Invoices.SaveDraft(f.Draft(640m));
            Invoices.Issue(open);
            var draft = Invoices.SaveDraft(BillableVisits.Draft(f.Client(site: f.SouthId), BillableVisits.For(f.Client(site: f.SouthId), [], today), today));
            var quote = Quotes.SaveDraft(Quotes.FromAgreement(ServiceAgreements.Get(north)!, today)!);
            Quotes.Issue(quote);
            Quotes.SaveDraft(Quotes.FromAgreement(ServiceAgreements.Get(north)!, today)!);

            var receipt = Olympus_2.Services.Imaging.ReceiptPhoto.From(ReceiptPicture(), "IMG_2041.jpg");
            VisitExpenses.Save(0, f.NorthId, today, ExpenseKind.Hotel, 164.20m, "USD", "One night, Harbour Inn", receipt);
            VisitExpenses.Save(0, f.NorthId, today, ExpenseKind.Parking, 12.50m, "USD", "Hospital garage", null);
            VisitExpenses.Save(0, f.NorthId, today, ExpenseKind.Meal, 23.90m, "USD", null, null);
            ReplacementPlans.Save(new ReplacementPlan(f.SouthUnit, new DateTime(today.Year + 2, 6, 30), "Letter of the maker, 3 March", today.Year + 3, "The new wing opens in that year"));

            var credit = Invoices.SaveDraft(Invoices.Get(open)!.NewCreditNote() with { Reason = "One test was not done" });
            Invoices.Issue(credit);
            var gone = Invoices.SaveDraft(f.Draft(75.5m));
            Invoices.Issue(gone);
            Invoices.Void(gone, "Made for the wrong client");
            var longOne = Invoices.SaveDraft(f.Draft(33.35m) with
            {
                TaxRate = 8.25m, TaxLabel = "Sales tax", BillTo = "1 Example Road\nAnchorage, Alaska 99501", PaymentText = "Pay by bank transfer within 30 days.", Notes = "Purchase order 5512.",
                Lines = Enumerable.Range(1, 45).Select(n => new MoneyLine($"Survey of unit {n}, example room {n}, with a longer text that needs its space", n % 3 + 1, 33.35m, n % 7 == 0)).ToList()
            });

            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Light", "Dark" })
            {
                ThemeService.Apply(theme);
                var page = new AgreementsViewModel();
                page.ShowAgreement(north);
                Shoot(new AgreementsView(), page, folder, "page-agreements", theme, 1400, 860);
                page.SelectedTab = 1;
                Shoot(new AgreementsView(), page, folder, "page-quotes", theme, 1400, 860);
                page.SelectedTab = 2;
                page.SelectedInvoice = page.Invoices.Single(i => i.Id == late);
                Shoot(new AgreementsView(), page, folder, "page-invoices", theme, 1400, 860);
                page.SelectedInvoice = page.Invoices.Single(i => i.Id == draft);
                Shoot(new AgreementsView(), page, folder, "page-invoices-draft", theme, 1400, 860);
                GlobalConfig.currentUser = f.Physicist;
                Shoot(new AgreementsView(), new AgreementsViewModel(), folder, "page-physicist", theme, 1400, 860);
                GlobalConfig.currentUser = f.Admin;

                var dialogs = new DialogManager();
                Shoot(new ServiceAgreementEditorView(), new ServiceAgreementEditorViewModel(dialogs, ServiceAgreements.Get(north)), folder, "agreement-editor", theme, 1400, 860);
                Shoot(new MoneySettingsView(), new MoneySettingsViewModel(dialogs), folder, "settings", theme);
                Shoot(new NewMoneyDocumentView(), new NewMoneyDocumentViewModel(dialogs, false, today, []) { }, folder, "new-invoice", theme);
                Shoot(new MoneyDocumentEditorView(), new MoneyDocumentEditorViewModel(dialogs, Invoices.Get(draft)!), folder, "invoice-editor", theme);
                Shoot(new MoneyDocumentEditorView(), new MoneyDocumentEditorViewModel(dialogs, Quotes.All().First(q => q.State == MoneyDocuments.Draft)), folder, "quote-editor", theme);
                Shoot(new MoneyDocumentEditorView(), new MoneyDocumentEditorViewModel(dialogs, Invoices.Get(open)!.NewCreditNote()), folder, "credit-editor", theme);
                Shoot(new MoneyMarkView(), new MoneyMarkViewModel(dialogs, "Mark as Paid", "INV-0003, North Clinic, 640.00 USD.", "Mark as Paid", (_, _) => { }) { DateLabel = "Paid on", Date = today, TextLabel = "Reference (optional)" }, folder, "mark", theme);
                var expenses = new VisitExpensesViewModel(dialogs, f.NorthId, "North Clinic", today);
                expenses.Selected = expenses.Items.Single(i => i.Expense.HasReceipt);
                Shoot(new VisitExpensesView(), expenses, folder, "expenses", theme);
                Shoot(new VisitAgreementView(), new VisitAgreementViewModel(dialogs, f.NorthId, "North Clinic", today), folder, "visit-agreement", theme);
                Shoot(new CapitalPlanView(), new CapitalPlanViewModel(dialogs, "Lakeside Health", () => CapitalPlan.Build("Lakeside Health", [f.NorthId, f.SouthId], today), (_, _) => { }), folder, "capital-plan", theme, 1280, 860);
                Shoot(new VisitMileageView(), new VisitMileageViewModel(dialogs, f.NorthId, "North Clinic", today), folder, "mileage", theme);
                var schedule = new ExportSchedule { Source = ExportSource.Mileage, ListName = "Mileage", Format = ExportFormat.Csv, Recipients = ["office@practice.test"], IncludeExpenses = true };
                Shoot(new ScheduleExportView(), new ScheduleExportViewModel(dialogs, schedule, true, practiceAddresses: () => ["office@practice.test"]), folder, "schedule-mileage", theme);
                var workspace = new SiteWorkspaceViewModel();
                workspace.Show(f.NorthId, null);
                Shoot(new SiteWorkspaceView(), workspace, folder, "site-overview", theme, 1500, 900);
                var visit = new SiteSurveyViewModel(new DialogManager(), f.North, chooseUnits: true);
                visit.FinishCommand.Execute(null);
                Shoot(new SiteSurveyView(), visit, folder, "visit-finish", theme, 1400, 1000);
                var groups = new HealthSystemsViewModel();
                Shoot(new HealthSystemsView(), groups, folder, "site-groups", theme, 1400, 860);
            }

            PracticeBrandManager.Save("Example Physics Group", ["12 Sample Street, Anchorage", "office@practice.test"]);
            var letterhead = PracticeBrandManager.LoadLetterhead();
            ShootPdf(MoneyDocumentPdf.Generate(Quotes.Get(quote)!, letterhead), folder, "quote");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(late)!, letterhead), folder, "invoice");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(draft)!, letterhead), folder, "invoice-draft");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(paid)!, letterhead), folder, "invoice-paid");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(credit)!, letterhead), folder, "credit");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(gone)!, letterhead), folder, "void");
            ShootPdf(MoneyDocumentPdf.Generate(Invoices.Get(longOne)!, letterhead), folder, "long");
            ShootPdf(CapitalPlanPdf.Generate(CapitalPlan.Build("Lakeside Health", [f.NorthId, f.SouthId], today), letterhead), folder, "capital-plan");
            await Task.CompletedTask;
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
        }
    }

    /// <summary>A drawn picture of a receipt with invented text.</summary>
    private static byte[] ReceiptPicture()
    {
        using var bitmap = new SkiaSharp.SKBitmap(900, 1300);
        using var canvas = new SkiaSharp.SKCanvas(bitmap);
        canvas.Clear(SkiaSharp.SKColors.White);
        using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black };
        using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 60);
        var y = 160;
        foreach (var line in new[] { "HARBOUR INN", "Room 12, 1 night", "149.27", "Tax 14.93", "TOTAL 164.20", "Example only" })
        {
            canvas.DrawText(line, 110, y, font, paint);
            y += 150;
        }

        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }
}
