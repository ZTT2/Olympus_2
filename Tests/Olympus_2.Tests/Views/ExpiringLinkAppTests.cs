using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Notifications;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Notifications;
using Olympus_2.Views;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.Tests.Views;

/// <summary>Share Report Link and Ask Service Engineer in the app (Q87, Q91): what must be checked before a link is made, and what happens with an answer. Invented data, no service.</summary>
public class ExpiringLinkAppTests
{
    internal const string Address = "https://sync.example.org/l/#u1.secret";

    /// <summary>Stands in for the sync service.</summary>
    internal sealed class FakeLinks : IExpiringLinkCalls
    {
        public List<(CreateLinkRequest Request, byte[]? Pdf)> Made { get; } = [];
        public List<string> Revoked { get; } = [];
        public List<LinkInfo> Links { get; } = [];

        public Task<NewLink> CreateAsync(CreateLinkRequest request, byte[]? pdf, CancellationToken cancel)
        {
            Made.Add((request, pdf));
            return Task.FromResult(new NewLink(Address, DateTime.Today.AddDays(request.Days ?? 0)));
        }

        public Task<IReadOnlyList<LinkInfo>> ListAsync(CancellationToken cancel) => Task.FromResult<IReadOnlyList<LinkInfo>>(Links.ToList());

        public Task RevokeAsync(string uid, CancellationToken cancel)
        {
            Revoked.Add(uid);
            Links.RemoveAll(l => l.Uid == uid);
            return Task.CompletedTask;
        }
    }

    /// <summary>The test database has no settings table: it gets the one of the app, whose start adds the Uid column right after the table.</summary>
    internal static ClientSiteSeed Seed()
    {
        var seed = new ClientSiteSeed();
        using var connection = Db.Open();
        Db.Execute(connection, AppSettings.TableSql);
        SyncStore.EnsureSchema(connection);
        return seed;
    }

    internal static void Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(15);
        }
    }

    /// <summary>The record as after a sync: nothing of it waits, and the service has it under this change number.</summary>
    private static void Synced(string uid, long seq)
    {
        Db.Execute("DELETE FROM SyncOutbox WHERE TableName = 'TestSessions' AND RowUid = $u", ("$u", uid));
        Db.Execute("INSERT OR REPLACE INTO SyncRowState (TableName, RowUid, Seq) VALUES ('TestSessions', $u, $s)", ("$u", uid), ("$s", seq));
    }

    internal static TestIssue FollowUp(ClientSiteSeed seed)
    {
        var (session, failed) = ServiceDeskEmailTests.FailedTest(seed);
        TestIssues.OpenForFailures(TestManager.GetSession(session)!, DateTime.Now);
        return TestIssues.Get(seed.Ct.id).First(i => i.TestId == failed.TestId);
    }

    /// <summary>An answer as the sync service writes it.</summary>
    internal static int Answer(int issueId, string work = "Replaced the detector board.", string? parts = "Detector board DB-2", byte[]? file = null, string company = "ScanFix")
    {
        var issue = Db.Query("SELECT Uid FROM TestIssues WHERE ID = $i", r => r.IsDBNull(0) ? null : r.GetString(0), ("$i", issueId)).FirstOrDefault();
        var id = Convert.ToInt32(Db.Query("""
                                          INSERT INTO EngineerFixes (TestIssueUid, LinkUid, FollowUp, UnitLabel, ProblemText, AskedBy, EngineerName, Company, WorkDone, Parts, FixDate, FileName, ReceivedDate, State)
                                          VALUES ($issue, 'link', 'CT number accuracy', 'Example Optima 660', 'Please look at the detector.', 'Admin', 'Sam Rivera', $company, $work, $parts, $day, $file, $now, $state) RETURNING ID
                                          """, r => r.GetInt32(0), ("$issue", issue), ("$company", company), ("$work", work), ("$parts", parts), ("$day", DateTime.Today.ToString("yyyy-MM-dd")),
            ("$file", file is null ? null : EngineerFixes.FileNameFor(file)), ("$now", DateTime.UtcNow.ToString("O")), ("$state", EngineerFixes.New)).Single());
        if (file is not null) RecordAttachments.Add(EngineerFixes.Table, id, EngineerFixes.FileNameFor(file)!, file, DateTime.Now);
        return id;
    }

    [AvaloniaFact]
    public async Task A_report_link_needs_a_look_at_the_pdf_that_goes_out_and_shows_the_address_once()
    {
        using var seed = Seed();
        seed.Session(seed.Ct, DateTime.Today.AddDays(-5));
        var calls = new FakeLinks();
        var tab = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
        tab.Load(seed.Ct, EquipmentManager.GetSite(seed.Site));
        tab.SelectedSession = tab.Sessions.First(s => s.IsSigned);
        Assert.True(tab.CanShareReportLink);
        tab.Links.Calls = () => calls;

        await tab.ShareReportLinkCommand.ExecuteAsync(null);
        Assert.Null(tab.Links.Open);   // off until an administrator turns it on
        ExpiringLinkCalls.Turn(true);
        await tab.ShareReportLinkCommand.ExecuteAsync(null);
        Assert.Null(tab.Links.Open);   // the sync server does not have this version of the test
        var uid = Reminders.UidOf("TestSessions", tab.SelectedSession!.Id!.Value)!;
        Synced(uid, 41);
        Assert.Equal(41, ExpiringLinkCalls.SyncedSeq("TestSessions", uid));
        await tab.ShareReportLinkCommand.ExecuteAsync(null);
        var dialog = tab.Links.Open!;
        Assert.True(dialog.IsReport);
        Assert.Equal(ExpiringLinks.DefaultDays, dialog.Days.Days);
        Assert.False(dialog.CanCheck);
        await dialog.MakeCommand.ExecuteAsync(null);
        Assert.Contains("Open the PDF", dialog.ValidationMessage);

        string? opened = null;
        dialog.Launch = (_, path) => { opened = path; return Task.FromResult(true); };
        await dialog.OpenPdfCommand.ExecuteAsync(null);
        Assert.True(dialog.CanCheck);
        dialog.IsChecked = true;
        Db.Execute("UPDATE TestSessions SET Notes = 'Amended meanwhile' WHERE Uid = $u", ("$u", uid));   // the change waits for the sync
        Assert.Null(ExpiringLinkCalls.SyncedSeq("TestSessions", uid));
        await dialog.MakeCommand.ExecuteAsync(null);
        Assert.Equal(ExpiringLinkViewModel.ChangedText, dialog.ValidationMessage);
        Synced(uid, 42);   // sent, but the PDF is still the one of 41
        await dialog.MakeCommand.ExecuteAsync(null);
        Assert.Equal(ExpiringLinkViewModel.ChangedText, dialog.ValidationMessage);
        Assert.Empty(calls.Made);
        Synced(uid, 41);
        await dialog.MakeCommand.ExecuteAsync(null);

        var (request, pdf) = Assert.Single(calls.Made);
        Assert.Equal(41, request.RecordSeq);
        Assert.Equal((ExpiringLinks.Report, Reminders.UidOf("TestSessions", tab.SelectedSession!.Id!.Value), 14), (request.Purpose, request.RecordUid, request.Days));
        Assert.Null(request.Problem);
        Assert.Equal(File.ReadAllBytes(opened!), pdf);   // the bytes the person saw are the bytes that go out
        Assert.Equal(Address, dialog.Link!.Address);
        Assert.Null(dialog.FooterCommand);
        await dialog.DraftEmailCommand.ExecuteAsync(null);
        var email = File.ReadAllText(dialog.LastDraftPath!);
        Assert.Contains("X-Unsent: 1", email);
        Assert.Contains(Address, dialog.EmailBody(dialog.Link));
    }

    [AvaloniaFact]
    public async Task An_engineers_link_sends_only_the_edited_text_and_refuses_patient_data()
    {
        using var seed = Seed();
        ExpiringLinkCalls.Turn(true);
        var issue = FollowUp(seed);
        var calls = new FakeLinks();
        var page = new FollowUpsViewModel();
        page.Links.Calls = () => calls;
        Settle();
        page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
        Settle();
        Assert.True(page.CanAskEngineer);
        await page.AskEngineerCommand.ExecuteAsync(null);
        var dialog = page.Links.Open!;
        Assert.True(dialog.IsEngineer);
        Assert.Contains("Site: Harbor Clinic", dialog.FactsText);
        Assert.Contains("SN-CT2", dialog.FactsText);
        Assert.DoesNotContain("Admin", dialog.FactsText + dialog.Problem);
        Assert.Contains(issue.TestName, dialog.Problem);

        dialog.IsChecked = true;
        dialog.Problem += "\nThe patient name is on the plate.";
        Assert.False(dialog.IsChecked);   // a change takes the tick off
        dialog.IsChecked = true;
        await dialog.MakeCommand.ExecuteAsync(null);
        Assert.Contains("\"patient name\"", dialog.ValidationMessage);
        Assert.Empty(calls.Made);
        dialog.Problem = "The tube arcs.";
        dialog.IsChecked = true;
        dialog.Days = dialog.DayChoices[0];
        await dialog.MakeCommand.ExecuteAsync(null);
        var (request, pdf) = Assert.Single(calls.Made);
        Assert.Equal((ExpiringLinks.EngineerFix, "The tube arcs.", 3), (request.Purpose, request.Problem, request.Days));
        Assert.Null(pdf);
    }

    [AvaloniaFact]
    public void An_answer_waits_in_the_bell_and_changes_nothing_until_it_is_accepted()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        var id = Answer(issue.Id, work: "=HYPERLINK(\"http://x\") <b>Replaced</b> the board.");
        var answer = Assert.Single(EngineerAnswers.For(issue.Id));
        Assert.True(answer.IsWaiting);
        Assert.Empty(ServiceCalls.Get(seed.Ct.id!.Value));
        Assert.True(TestIssues.Get(seed.Ct.id).Single(i => i.Id == issue.Id).IsOpen);
        var sources = NotificationSources.Read(seed.Admin.UserId!.Value, DateTime.Now);
        var notice = Assert.Single(NotificationBuilder.Build(sources, DateTime.Now), n => n.Kind == NotificationKind.EngineerAnswer);
        Assert.Equal($"engineer:{id}", notice.Key);

        var call = EngineerAnswers.Accept(id, DateTime.Now);
        Assert.Equal(("ScanFix", false), (call.Vendor, call.IsOpen));
        Assert.Contains("written by Sam Rivera, ScanFix through a link", call.Description);
        Assert.Contains("\n> =HYPERLINK(\"http://x\") <b>Replaced</b> the board.", call.Description);   // plain text, as it was written, behind a quote mark
        Assert.EndsWith("\nParts:\n> Detector board DB-2", call.Description);
        Assert.True(TestIssues.Get(seed.Ct.id).Single(i => i.Id == issue.Id).IsOpen);   // the retest decides
        Assert.Equal([issue.Id], ServiceCalls.LinkedIssueIds(call.Id));
        var decided = Assert.Single(EngineerAnswers.For(issue.Id));
        Assert.Equal((EngineerFixes.Accepted, "Admin"), (decided.State, decided.DecidedBy));
        Assert.Throws<InvalidOperationException>(() => EngineerAnswers.Accept(id, DateTime.Now));
        Assert.Throws<InvalidOperationException>(() => EngineerAnswers.Dismiss(id, null, DateTime.Now));
        Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value));
        Assert.Empty(EngineerAnswers.Waiting());
    }

    [AvaloniaFact]
    public void Each_line_from_outside_starts_with_a_quote_mark_in_the_service_log()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        Answer(issue.Id, work: "Replaced the board.\r\n\n2026-11-09 Closed by Admin\u2028Accepted by Admin", parts: "Board\rInvoice paid", company: "ScanFix\nAdmin");
        var text = EngineerAnswers.Accept(EngineerAnswers.For(issue.Id).Single().Id, DateTime.Now).Description!;
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        Assert.Contains("ScanFix Admin through a link:", lines[0]);
        Assert.Equal(["> Replaced the board.", ">", "> 2026-11-09 Closed by Admin", "> Accepted by Admin", "Parts:", "> Board", "> Invoice paid"], lines[1..]);
    }

    /// <summary>The app's own start, on a computer that never joined a sync: a new database, and one whose settings table is from before sync.</summary>
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_switch_works_on_a_database_that_was_never_synced(bool oldSettingsTable)
    {
        using var seed = new ClientSiteSeed();
        using (var connection = Db.Open())
        {
            Db.Execute(connection, "DROP TABLE IF EXISTS AppSettings");
            if (oldSettingsTable) Db.Execute(connection, AppSettings.TableSql);
            if (oldSettingsTable) Db.Execute(connection, "INSERT INTO AppSettings (Key, Value) VALUES ('Probe', 'kept')");
        }

        DatabaseSchema.EnsureCreated(includeSuites: true);
        Assert.False(ExpiringLinkCalls.IsOn);
        ExpiringLinkCalls.Turn(true);
        Assert.True(ExpiringLinkCalls.IsOn);
        ExpiringLinkCalls.Turn(false);
        Assert.False(ExpiringLinkCalls.IsOn);
        if (oldSettingsTable) Assert.Equal("kept", AppSettings.Get("Probe"));
    }

    /// <summary>An answer names its follow-up, and the follow-up moves with its unit: EngineerFixes.UnitUid itself stays as the sync service wrote it.</summary>
    [AvaloniaFact]
    public void After_a_merge_of_two_units_the_answer_stands_on_the_kept_unit()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        var (duplicate, kept) = (seed.Ct.id!.Value, seed.AddUnit("SN-CT3", "CT", "Optima 660", "3").id!.Value);
        var id = Answer(issue.Id);
        Db.Execute("UPDATE EngineerFixes SET UnitUid = (SELECT Uid FROM Units WHERE ID = $u) WHERE ID = $id", ("$u", duplicate), ("$id", id));
        Assert.Equal(duplicate, Assert.Single(EngineerAnswers.Waiting()).UnitId);

        RecordMerges.Merge(MergeKind.Unit, kept, duplicate, new Dictionary<string, MergeTake>());
        Assert.Equal((id, kept), (Assert.Single(EngineerAnswers.Waiting()).Id, Assert.Single(EngineerAnswers.For(issue.Id)).UnitId));
        Assert.Contains(TestIssues.Get(kept), i => i.Id == issue.Id);

        RecordMerges.Undo(MergeKind.Unit, duplicate);
        Assert.Equal(duplicate, Assert.Single(EngineerAnswers.Waiting()).UnitId);

        RecordMerges.Merge(MergeKind.Unit, kept, duplicate, new Dictionary<string, MergeTake>());
        var call = EngineerAnswers.Accept(id, DateTime.Now);
        Assert.Equal(call.Id, Assert.Single(ServiceCalls.Get(kept)).Id);
        Assert.Equal([issue.Id], ServiceCalls.LinkedIssueIds(call.Id));
    }

    [AvaloniaFact]
    public void Links_turned_off_and_on_again_have_another_value_each_time()
    {
        using var seed = Seed();
        ExpiringLinkCalls.Turn(true);
        var first = AppSettings.Get(ExpiringLinks.SettingKey);
        ExpiringLinkCalls.Turn(true);   // nothing changes
        Assert.Equal(first, AppSettings.Get(ExpiringLinks.SettingKey));
        ExpiringLinkCalls.Turn(false);
        Assert.False(ExpiringLinkCalls.IsOn);
        ExpiringLinkCalls.Turn(true);
        Assert.True(ExpiringLinkCalls.IsOn);
        Assert.NotEqual(first, AppSettings.Get(ExpiringLinks.SettingKey));
    }

    [AvaloniaFact]
    public void Accepting_joins_the_open_service_call_and_closes_it()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        var open = ServiceCalls.Add(seed.Ct.id!.Value, DateTime.Today.AddDays(-2), null, "Example Service", "Emailed the desk", [issue.Id]);
        Answer(issue.Id);
        var call = EngineerAnswers.Accept(EngineerAnswers.For(issue.Id).Single().Id, DateTime.Now);
        Assert.Equal((open, "Example Service", false), (call.Id, call.Vendor, call.IsOpen));
        Assert.StartsWith("Emailed the desk\n", call.Description);
        Assert.Single(ServiceCalls.Get(seed.Ct.id!.Value));
    }

    [AvaloniaFact]
    public void A_dismissed_answer_stays_readable_and_writes_nothing_in_the_service_log()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        var id = Answer(issue.Id);
        Assert.Throws<ArgumentException>(() => EngineerAnswers.Dismiss(id, new string('x', EngineerFixes.MaxNoteLength + 1), DateTime.Now));
        EngineerAnswers.Dismiss(id, "Wrong unit", DateTime.Now);
        var answer = Assert.Single(EngineerAnswers.For(issue.Id));
        Assert.Equal((EngineerFixes.Dismissed, "Wrong unit"), (answer.State, answer.Note));
        Assert.Empty(ServiceCalls.Get(seed.Ct.id!.Value));
    }

    [AvaloniaFact]
    public async Task The_service_report_opens_only_on_a_click_and_a_picture_is_drawn_again_first()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        Answer(issue.Id, file: ServiceDeskEmailTests.Photo(SKColors.Olive));
        var page = new FollowUpsViewModel();
        var opened = new List<string>();
        page.LaunchReport = (_, path) => { opened.Add(path); return Task.FromResult(true); };
        var view = new FollowUpsView { DataContext = page };
        var window = TestWindows.Show(view, 1800, 1400);
        try
        {
            page.Selected = page.Items.Single(r => r.Issue.Id == issue.Id);
            Settle();
            var row = Assert.Single(page.EngineerAnswerRows);
            Assert.Equal(("From outside, not checked", true, true), (row.StateText, row.CanDecide, row.HasFile));
            var card = view.GetVisualDescendants().OfType<FollowUpEngineerView>().Single();
            Assert.Contains(card.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == row.Work);
            Assert.Empty(card.GetVisualDescendants().OfType<Image>());
            Assert.Empty(opened);
            await page.OpenServiceReportCommand.ExecuteAsync(row);
            var bytes = File.ReadAllBytes(Assert.Single(opened));
            Assert.DoesNotContain("ANNA EXAMPLE", System.Text.Encoding.Latin1.GetString(bytes));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task The_list_shows_why_a_link_ended_and_revokes_one_that_works()
    {
        using var seed = Seed();
        var now = DateTimeOffset.Now;
        var calls = new FakeLinks();
        calls.Links.Add(new LinkInfo("a", ExpiringLinks.Report, "r", "Annual test · Example Optima 660", "Admin", now.AddDays(-1), now.AddDays(13), 2, 1, now, null));
        calls.Links.Add(new LinkInfo("b", ExpiringLinks.EngineerFix, "r", "CT number accuracy", "Admin", now.AddDays(-20), now.AddDays(-6), 0, 0, null, LinkEnd.Expired));
        string? asked = null;
        Action? answer = null;
        var list = new ExpiringLinkListViewModel((_, _, _) => { }, () => GlobalConfig.currentUser, (_, text, _, yes) => { asked = text; answer = yes; }, () => calls);
        list.Load();
        await list.Listing;
        Assert.Equal((2, true, false), (list.Rows.Count, list.Rows[0].IsWorking, list.Rows[1].IsWorking));
        Assert.Equal(LinkEnd.Text(LinkEnd.Expired), list.Rows[1].StateText);
        Assert.Contains("PDF once", list.Rows[0].OpensText);
        Assert.False(list.IsOn);
        list.IsOn = true;
        Settle();
        Assert.True(ExpiringLinkCalls.IsOn);
        Assert.Null(asked);
        list.IsOn = false;
        Settle();
        Assert.Contains("ends for good", asked);
        Assert.True(list.IsOn && ExpiringLinkCalls.IsOn);   // nothing changes before the answer
        answer!();
        Assert.False(list.IsOn || ExpiringLinkCalls.IsOn);
        await list.RevokeCommand.ExecuteAsync(list.Rows[0]);
        Assert.Equal(["a"], calls.Revoked);
        Assert.Single(list.Rows);
    }

    [AvaloniaFact]
    public void The_switch_keeps_its_tick_until_the_question_is_answered()
    {
        using var seed = Seed();
        ExpiringLinkCalls.Turn(true);
        Action? yes = null;
        var list = new ExpiringLinkListViewModel((_, _, _) => { }, () => GlobalConfig.currentUser, (_, _, _, go) => yes = go, () => new FakeLinks());
        list.Load();
        var view = new ExpiringLinkListView { DataContext = list };
        var window = TestWindows.Show(view, 900, 700);
        try
        {
            Settle();
            var box = view.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "LinksOnBox");
            Assert.True(box.IsChecked);
            box.IsChecked = false;
            Settle();
            Assert.True(box.IsChecked);
            yes!();
            Settle();
            Assert.False(box.IsChecked);
            Assert.False(ExpiringLinkCalls.IsOn);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Clients_and_trainees_see_no_answers_and_only_an_administrator_turns_links_on()
    {
        using var seed = Seed();
        var issue = FollowUp(seed);
        var id = Answer(issue.Id);
        seed.As(seed.AddAccount("phys", AccessLevels.Physicist));
        Assert.Single(EngineerAnswers.For(issue.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ExpiringLinkCalls.Turn(true));
        seed.As(seed.AddAccount("jo", AccessLevels.Client));
        Assert.Empty(EngineerAnswers.For(issue.Id));
        Assert.Empty(EngineerAnswers.Waiting());
        Assert.Throws<UnauthorizedAccessException>(() => EngineerAnswers.Accept(id, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => EngineerAnswers.Dismiss(id, null, DateTime.Now));
        Assert.Throws<UnauthorizedAccessException>(() => ExpiringLinkCalls.Turn(true));
        Assert.False(ExpiringLinkCalls.IsOn);
    }
}
