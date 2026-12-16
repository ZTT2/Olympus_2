using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Tests.Ui;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using SkiaSharp;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>UI check (AGENTS §5) of the expiring links and the certificate signature (QoL E2) in both themes, with invented data. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files.</summary>
public class ExpiringLinkScreenshotTests
{
    private static string _folder = "";
    private static string _theme = "";

    private static void Shoot(string name, Control view, Action act, double width = 1500, double height = 950)
    {
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        try
        {
            ExpiringLinkAppTests.Settle();
            act();
            ExpiringLinkAppTests.Settle();
            ExpiringLinkAppTests.Settle();
            using var frame = window.CaptureRenderedFrame();
            frame!.Save(Path.Combine(_folder, $"{name}-{_theme}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Screenshots_of_expiring_links()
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
                using var seed = ExpiringLinkAppTests.Seed();
                ExpiringLinkCalls.Turn(true);
                FollowUps(seed);
                Report(seed);
                List();
                Certificate();
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }

    private static void FollowUps(ClientSiteSeed seed)
    {
        var issue = ExpiringLinkAppTests.FollowUp(seed);
        ExpiringLinkAppTests.Answer(issue.Id, work: "Wrong unit", parts: null, company: "Other Service");
        EngineerAnswers.Dismiss(EngineerAnswers.For(issue.Id).Single().Id, "This was about another scanner", DateTime.Now);
        ExpiringLinkAppTests.Answer(issue.Id, work: "Replaced the detector board and ran the calibration again. The CT number of water is now 1 HU.", file: ServiceDeskEmailTests.Photo(SKColors.SlateGray));
        (FollowUpsViewModel Page, FollowUpsView View) Open()
        {
            var page = new FollowUpsViewModel();
            page.Links.Calls = () => new ExpiringLinkAppTests.FakeLinks();
            return (page, new FollowUpsView { DataContext = page });
        }

        void Select(FollowUpsViewModel page, FollowUpsView view)
        {
            page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
            ExpiringLinkAppTests.Settle();
            view.GetVisualDescendants().OfType<FollowUpEngineerView>().Single().BringIntoView();
        }

        var (sheet, sheetView) = Open();
        Shoot("follow-up-answers", sheetView, () => Select(sheet, sheetView));
        var (accept, acceptView) = Open();
        Shoot("follow-up-accept", acceptView, () =>
        {
            Select(accept, acceptView);
            accept.AcceptEngineerAnswerCommand.Execute(accept.EngineerAnswerRows.Single(r => r.CanDecide));
        });
        var (ask, askView) = Open();
        Shoot("ask-engineer", askView, () =>
        {
            Select(ask, askView);
            ask.AskEngineerCommand.Execute(null);
        });
    }

    private static void Report(ClientSiteSeed seed)
    {
        var subject = new ExpiringLinkSubject(ExpiringLinks.Report, "u", "Example Optima 660 · Annual test · 2026-12-01", [], "Report", [1], "report.pdf");
        var before = new ExpiringLinkViewModel(new ShadUI.DialogManager(), subject, new ExpiringLinkAppTests.FakeLinks());
        Shoot("share-report", new ExpiringLinkView { DataContext = before }, () => before.MakeCommand.Execute(null), 900, 700);
        var made = new ExpiringLinkViewModel(new ShadUI.DialogManager(), subject, new ExpiringLinkAppTests.FakeLinks()) { HasSeenFile = true, IsChecked = true };
        Shoot("share-report-made", new ExpiringLinkView { DataContext = made }, () => made.MakeCommand.Execute(null), 900, 700);
    }

    private static void List()
    {
        var now = DateTimeOffset.Now;
        var calls = new ExpiringLinkAppTests.FakeLinks();
        calls.Links.Add(new LinkInfo("a", ExpiringLinks.Report, "r", "Annual test · Example Optima 660 · Harbor Clinic", "Admin", now.AddDays(-1), now.AddDays(13), 2, 1, now, null));
        calls.Links.Add(new LinkInfo("b", ExpiringLinks.EngineerFix, "r", "CT number accuracy · Example Optima 660", "Pat Example", now.AddDays(-2), now.AddDays(12), 0, 0, null, null));
        foreach (var (end, i) in new[] { LinkEnd.Expired, LinkEnd.Answered, LinkEnd.Revoked, LinkEnd.Restored }.Select((e, i) => (e, i)))
            calls.Links.Add(new LinkInfo("c" + i, ExpiringLinks.EngineerFix, "r", "kVp accuracy · Example Ray 1", "Admin", now.AddDays(-20 - i), now.AddDays(-6 - i), 1, 0, now.AddDays(-15), end));
        var list = new ExpiringLinkListViewModel((_, _, _) => { }, () => GlobalConfig.currentUser, (_, _, _, yes) => yes(), () => calls);
        Shoot("link-list", new ExpiringLinkListView { DataContext = list }, list.Load, 900, 800);
    }

    private static void Certificate()
    {
        var store = new SigningCertificates("test", new InMemorySecrets(), "Admin");
        Shoot("certificate-none", new SigningCertificateView { DataContext = new SigningCertificateViewModel(store) }, () => { }, 700, 420);
        store.Save(CertificateSignatureTests.Pfx(to: DateTimeOffset.Now.AddDays(20)), "pfx-pass-1", DateTime.Now);
        var settings = new SigningCertificateViewModel(store);
        Shoot("certificate-kept", new SigningCertificateView { DataContext = settings }, () => { }, 700, 420);
        Shoot("certificate-file", new SigningCertificateView { DataContext = settings }, () => settings.Use("dana.pfx", [1]), 700, 520);
    }
}
