using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Shell;

/// <summary>Report a Problem (Q23): what goes out is what the person saw and left in, and only administrators read it.</summary>
public sealed class ProblemReportTests
{
    private static byte[] Png()
    {
        var box = new Border { Width = 40, Height = 30, Background = Brushes.Red };
        var window = new Avalonia.Controls.Window { Width = 40, Height = 30, Content = box };
        window.Show();
        var png = WindowPicture.Take(box);
        window.Close();
        return png ?? throw new InvalidOperationException("no picture");
    }

    private static ReportProblemViewModel Dialog(User user, byte[]? picture, string log = "") =>
        new(new DialogManager(), user, ApplicationPageNames.DicomViewer, picture) { ReadLog = () => log };

    [AvaloniaFact]
    public async Task Only_the_parts_that_were_left_in_go_out_and_the_picture_is_off_at_first()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var me = GlobalConfig.currentUser!;

        var first = Dialog(me, Png(), "line one\nline two");
        await first.LoadAsync();
        Assert.False(first.IncludePicture);
        Assert.Equal("line one\nline two", first.LogLines);
        Assert.DoesNotContain("picture", first.GoesOutText);
        await first.SendCommand.ExecuteAsync(null);
        Assert.Equal("Say what went wrong.", first.Message);
        Assert.Empty(ProblemReports.All());

        first.Body = "The list stays empty";
        first.LogLines = "line two";
        await first.SendCommand.ExecuteAsync(null);
        Assert.True(first.IsClosed);
        var report = Assert.Single(ProblemReports.All());
        Assert.Equal(("The list stays empty", "line two", false), (report.Body, report.LogLines, report.HasPicture));
        Assert.Contains("page DicomViewer", report.Details);
        Assert.DoesNotContain(Environment.MachineName, report.Details);

        var bare = Dialog(me, Png(), "line one");
        await bare.LoadAsync();
        (bare.Body, bare.IncludeLog, bare.IncludeDetails) = ("Again", false, false);
        bare.IncludePicture = true;
        Assert.NotNull(bare.Preview);
        var view = new Olympus_2.Views.ReportProblemView { DataContext = bare };
        var window = TestSupport.TestWindows.Show(view, 900, 900);
        Assert.False(view.FindControl<ScrollViewer>("FullPictureArea")!.IsEffectivelyVisible);
        bare.TogglePictureSizeCommand.Execute(null);
        window.UpdateLayout();
        var full = view.FindControl<Image>("FullPicture")!;
        Assert.True(full.IsEffectivelyVisible);
        Assert.False(view.FindControl<Image>("FittedPicture")!.IsEffectivelyVisible);
        Assert.Equal(bare.Preview.Size, full.Bounds.Size);
        window.Close();
        Assert.Equal("Goes out: your text, the picture, and your name.", bare.GoesOutText);
        await bare.SendCommand.ExecuteAsync(null);
        var second = ProblemReports.All().Single(r => r.Body == "Again");
        Assert.Equal((null, null, true, ""), (second.Details, second.LogLines, second.HasPicture, second.Page));   // no page name either
        Assert.True(ProblemReports.Picture(second.Id)!.Length > 8);

        // The audit trail says that a report was sent, never what is in it.
        var audit = Db.Query("SELECT COALESCE(OldValue, '') || COALESCE(NewValue, '') FROM AuditLog WHERE Entity = 'ProblemReport'", r => r.GetString(0));
        Assert.Equal(["(sent)", "(sent)"], audit);
    }

    /// <summary>A second staff account of the open database.</summary>
    internal static User AddPhysicist(string username)
    {
        UserManager.SaveAccount(new User { Username = username, FirstName = username, LastName = "X", AccessLevel = AccessLevels.Physicist }, "local-password-1", [], null, false);
        return UserManager.GetUsers().Single(u => u.Username == username);
    }

    /// <summary>The shell with the dialog hosts of the home page, the main window and one page in a window; Open says which show a dialog.</summary>
    private static (MainViewModel Main, HomeViewModel Home, DialogManager Page, Avalonia.Controls.Window Window, Func<bool[]> Open) ShellWithDialogs()
    {
        var main = SwitchPracticeTests.Shell();
        main.CurrentUser = GlobalConfig.currentUser;
        main.GoToHomeCommand.Execute(null);
        var home = Assert.IsType<HomeViewModel>(main.CurrentPage);
        var page = new DialogManager();
        var hosts = new[] { home.Dialog, main.Dialog, page }.Select(m => new DialogHost { Manager = m }).ToList();
        var panel = new Avalonia.Controls.Panel();
        panel.Children.AddRange(hosts);
        var window = new Avalonia.Controls.Window { Width = 1200, Height = 900, Content = panel };
        window.Show();
        main.CloseOpenDialogs = () => Olympus_2.Views.MainWindow.CloseDialogs(window);
        return (main, home, page, window, () =>
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            return hosts.Select(Olympus_2.Views.MainWindow.HasOpenDialog).ToArray();
        });
    }

    [AvaloniaFact]
    public async Task The_idle_lock_is_no_sign_out_and_keeps_the_dialogs_with_their_half_text()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var (main, home, page, window, Open) = ShellWithDialogs();
        try
        {
            await home.ReportProblem();
            home.OpenProblemReport!.Body = "Half a sen";
            page.CreateDialog("An editor of a page", "").WithCancelButton("Cancel").Show();
            home.QuickCapture.OpenCommand.Execute(null);
            home.QuickCapture.Text = "Half a line";
            var before = home.OpenProblemReport;

            main.IdleLock.Lock.LockNow();
            Assert.True(main.IdleLock.IsLocked);
            Assert.Equal([true, false, true], Open());
            main.IdleLock.Lock.Unlock();
            Assert.Equal([true, false, true], Open());
            Assert.Same(before, home.OpenProblemReport);
            Assert.False(before.IsClosed);
            Assert.Equal("Half a sen", before.Body);
            Assert.Equal((true, "Half a line"), (home.QuickCapture.IsOpen, home.QuickCapture.Text));
        }
        finally
        {
            main.CloseOpenDialogs = () => { };   // a shell of a test still hears the restores of the next tests
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task A_sign_out_closes_every_dialog_and_nothing_goes_out_in_the_name_of_the_account_that_left()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var second = AddPhysicist("second");
        var (main, home, page, window, Open) = ShellWithDialogs();
        try
        {
            await home.ReportProblem();
            home.ShowKeyboardShortcuts();   // a second one over it
            main.Dialog.CreateDialog("Exit Olympus?", "").WithCancelButton("Cancel").Show();
            page.CreateDialog("An editor of a page", "").WithCancelButton("Cancel").Show();
            Assert.Equal([true, true, true], Open());
            var left = home.OpenProblemReport!;
            left.Body = "Words of the first account";

            main.LogoutCommand.Execute(null);
            Assert.Null(GlobalConfig.currentUser);
            Assert.Equal([false, false, false], Open());
            Assert.True(left.IsClosed);

            GlobalConfig.currentUser = main.CurrentUser = second;
            main.GoToHomeCommand.Execute(null);
            await left.SendCommand.ExecuteAsync(null);
            Assert.Throws<UnauthorizedAccessException>(() =>
                ProblemReports.Send(new User { UserId = 1, Username = "Admin", AccessLevel = AccessLevels.Administrator }, "Dashboard", "x", null, null, null));
            Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM ProblemReports", r => r.GetInt32(0))[0]);

            await home.ReportProblem();     // the next account opens its own, empty one
            Assert.NotSame(left, home.OpenProblemReport);
            Assert.Equal("", home.OpenProblemReport!.Body);
            Assert.True(Open()[0]);
        }
        finally
        {
            main.CloseOpenDialogs = () => { };
            window.Close();
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task Text_that_looks_like_patient_data_is_asked_about_once()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var report = Dialog(GlobalConfig.currentUser!, null);
        await report.LoadAsync();
        Assert.True(report.HasNoLog);
        Assert.False(report.HasPicture);
        report.Body = "The dose of MRN 1234567 is wrong";
        await report.SendCommand.ExecuteAsync(null);
        Assert.Contains("patient data", report.Message);
        Assert.Empty(ProblemReports.All());
        report.Body = "The dose of MRN 7654321 is wrong";   // another text asks again
        await report.SendCommand.ExecuteAsync(null);
        Assert.Empty(ProblemReports.All());
        await report.SendCommand.ExecuteAsync(null);
        Assert.Single(ProblemReports.All());
    }

    [AvaloniaFact]
    public async Task A_client_account_has_the_email_draft_only_and_the_draft_names_nobody()
    {
        using var db = TestDatabase.Create();
        var client = new User { UserId = 77, Username = "casey", AccessLevel = AccessLevels.Client };
        var report = Dialog(client, Png(), "one line");
        await report.LoadAsync();
        Assert.False(report.CanSendToAdministrators);
        Assert.Same(report.OpenEmailCommand, report.PrimaryCommand);
        Assert.Throws<UnauthorizedAccessException>(() => ProblemReports.Send(client, "Dashboard", "x", null, null, null));
        report.Body = "The page is blank";
        Assert.Empty(report.Draft().Attachments);
        report.IncludePicture = true;
        report.IncludeLog = false;
        var opened = "";
        report.LaunchMail = (_, path) =>
        {
            opened = path;
            return Task.FromResult(true);
        };
        var draft = report.Draft();
        Assert.Empty(draft.To);
        Assert.Equal("Window.png", Assert.Single(draft.Attachments).FileName);
        Assert.DoesNotContain("one line", draft.Body);
        Assert.DoesNotContain("casey", draft.Body);
        await report.OpenEmailCommand.ExecuteAsync(null);
        Assert.Equal(report.LastDraftPath, opened);
        Assert.True(report.IsClosed);
        Assert.Equal(0, Db.Query("SELECT COUNT(*) FROM ProblemReports", r => r.GetInt32(0))[0]);   // a draft leaves nothing in Olympus
        File.Delete(opened);
    }

    [AvaloniaFact]
    public void Only_an_administrator_reads_marks_and_deletes_reports()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        SignInAsAdmin(db);
        var admin = GlobalConfig.currentUser!;
        var id = ProblemReports.Send(admin, "Dashboard", "First line\nmore", "Olympus", "log", Png());

        GlobalConfig.currentUser = new User { UserId = 78, Username = "phys", AccessLevel = AccessLevels.Physicist };
        Assert.Throws<UnauthorizedAccessException>(() => ProblemReports.All());
        Assert.Throws<UnauthorizedAccessException>(() => ProblemReports.Picture(id));
        Assert.Throws<UnauthorizedAccessException>(() => ProblemReports.SetDone(id, true));
        Assert.Throws<UnauthorizedAccessException>(() => ProblemReports.Delete(id));

        GlobalConfig.currentUser = admin;
        Action? yes = null;
        var panel = new ProblemReportsViewModel((_, _, _, run) => yes = run);
        panel.Load();
        Assert.Equal("1 open", panel.CountText);
        panel.Selected = panel.Rows[0];
        Assert.Equal("First line", panel.Selected.Title);
        Assert.NotNull(panel.Picture);
        panel.ToggleDoneCommand.Execute(null);
        Assert.True(panel.Selected!.IsDone);
        Assert.Equal("None open", panel.CountText);
        panel.DeleteCommand.Execute(null);
        Assert.Single(ProblemReports.All());   // not before the yes
        yes!();
        Assert.True(panel.HasNoRows);
        Assert.Null(panel.Picture);
    }

    [Fact]
    public void The_limits_refuse_what_is_no_report()
    {
        Assert.NotNull(ProblemReportRules.Problem(" ", null, null, null));
        Assert.NotNull(ProblemReportRules.Problem(new string('x', ProblemReportRules.MaxBodyLength + 1), null, null, null));
        Assert.NotNull(ProblemReportRules.Problem("x", null, new string('x', ProblemReportRules.MaxLogLength + 1), null));
        Assert.NotNull(ProblemReportRules.Problem("x", null, null, "<html>"u8.ToArray()));
        Assert.Null(ProblemReportRules.Problem("x", null, null, null));
    }

    [AvaloniaFact]
    public async Task The_reader_sees_the_log_lines_scrubbed_with_the_names_sites_and_serials_of_the_practice()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Mercy Hospital", "SN-Q23");
        Db.Execute("INSERT INTO SiteContacts (SiteID, Name) VALUES ($s, 'Philippa Grange')", ("$s", site.SiteID));
        Db.Execute("INSERT INTO HealthSystems (Name) VALUES ('Lakeshore Health')");
        var folder = Path.Combine(Path.GetTempPath(), "olympus-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var now = new DateTime(2026, 12, 15, 10, 0, 0);
            File.WriteAllText(Path.Combine(folder, "olympus-2026-12-15.log"),
                "2026-12-15 09:00:00.000 [INFO] nothing\r\n2026-12-15 09:01:00.000 [ERROR] Mail to Philippa Grange failed\r\nSystem.IO.IOException: no\r\n" +
                "2026-12-15 09:02:00.000 [ERROR] Mercy Hospital (Lakeshore Health) SN-Q23: philippa@mercy.example.org could not open C:\\Users\\pgrange\\a b.db\r\n" +
                "token=abc.DEF-123\r\nData Source=C:\\Users\\pgrange\\x.db;Password=Sunny#Day9\r\n");
            var text = ProblemReports.ReadLog(now, folder);
            Assert.Contains("2026-12-15 09:01:00.000 [ERROR] Mail to [name] [name] failed", text);
            Assert.Contains("System.IO.IOException", text);
            foreach (var gone in new[] { "Mercy", "Lakeshore", "SN-Q23", "philippa", "grange", "abc.DEF", "Sunny", "x.db", "a b.db" })
                Assert.DoesNotContain(gone, text, StringComparison.OrdinalIgnoreCase);

            // The person reads exactly this text before anything goes, and exactly it goes.
            SignInAsAdmin(db);
            var report = new ReportProblemViewModel(new DialogManager(), GlobalConfig.currentUser!, ApplicationPageNames.Dashboard, null) { ReadLog = () => ProblemReports.ReadLog(now, folder) };
            await report.LoadAsync();
            Assert.Equal(text, report.LogLines);
            Assert.Empty(ProblemReports.All());
            report.Body = "It failed";
            await report.SendCommand.ExecuteAsync(null);
            Assert.Equal(text, Assert.Single(ProblemReports.All()).LogLines);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
