using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Administration redesign (ADM-01..10): tabs read when opened, account states and filter chips, the account editor in a
/// side sheet, the audit trail in pages, the protection summary, what a restore loses, and the interval table with Undo.
/// </summary>
public class AdminRedesignTests
{
    private static void Write(string entity, string id, string action, DateTime at, string? field = null)
    {
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        AuditTrail.Record(transaction, entity, id, action, field, field is null ? null : "old", field is null ? null : "new", at);
        transaction.Commit();
    }

    [AvaloniaFact]
    public void Only_the_accounts_are_read_when_the_page_opens_and_a_tab_is_read_when_first_opened()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            Assert.Single(page.Users);
            Assert.False(page.PracticeContent.IsLoaded);
            Assert.False(page.BackupsContent.IsLoaded);
            Assert.False(page.MaintenanceContent.IsLoaded);
            Assert.Empty(page.Intervals);
            Assert.Empty(page.Counts);

            page.SelectedTab = AdminViewModel.PracticeTab;
            Assert.True(page.PracticeContent.IsLoaded);
            Assert.NotEmpty(page.Intervals);
            Assert.False(page.MaintenanceContent.IsLoaded);
            Assert.Null(page.HeaderPrimaryCommand);

            page.SelectedTab = AdminViewModel.BackupsTab;
            Assert.Same(page.BackupNowCommand, page.HeaderPrimaryCommand);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    // The chips filter off the UI thread (FilterBar.FilterAsync): pump the dispatcher until the list settles on the one expected account.
    private static IEnumerable<string?> Filtered(AdminViewModel page, string expected)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!page.VisibleUsers.Select(u => u.Username).SequenceEqual(new[] { expected }) && DateTime.UtcNow < until)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(5);
        }
        return page.VisibleUsers.Select(u => u.Username).ToList();
    }

    [AvaloniaFact]
    public void Accounts_show_their_state_and_the_chips_keep_who_needs_attention_or_one_access_level()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            AddAccount("jdoe", AccessLevels.Physicist);
            var client = AddAccount("acme", AccessLevels.Client);
            var page = new AdminViewModel();

            Assert.Contains(page.StatesOf(client, DateTime.Now), s => s.Text == "No sites assigned" && s.NeedsAttention);
            Assert.Equal(StatusBadgeCell.Info, AdminViewModel.AccessTone(AccessLevels.Administrator));
            Assert.Equal(StatusBadgeCell.Ok, AdminViewModel.AccessTone(AccessLevels.Physicist));
            Assert.Equal(1, page.Filters.Chip(AdminViewModel.AttentionKey)!.Count);
            Assert.Equal(3, page.AccountCount);

            page.Filters.Chip(AdminViewModel.AttentionKey)!.IsActive = true;
            Assert.Equal(new[] { "acme" }, Filtered(page, "acme"));

            page.Filters.Chip(AdminViewModel.AttentionKey)!.IsActive = false;
            page.Filters.Chip(AdminViewModel.AccessKey)!.Value = "Physicists";
            page.Filters.Chip(AdminViewModel.AccessKey)!.IsActive = true;
            Assert.Equal(new[] { "jdoe" }, Filtered(page, "jdoe"));

            var dormant = new User { Username = "old", AccessLevel = AccessLevels.Physicist, LastLogin = DateTime.UtcNow.AddDays(-120) };
            Assert.Contains(page.StatesOf(dormant, DateTime.Now), s => s.Text == "Not signed in for 90+ days");
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void Edit_opens_the_account_in_the_side_sheet_and_a_change_marks_it_unsaved()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var jdoe = AddAccount("jdoe", AccessLevels.Physicist);
            var page = new AdminViewModel();
            var row = page.Users.Single(u => u.UserId == jdoe.UserId);

            page.EditUserCommand.Execute(row);
            Assert.True(page.Sheet.IsOpen);
            var editor = page.Sheet.Editor!;
            Assert.Equal(jdoe.UserId, editor.Existing?.UserId);
            Assert.False(editor.IsDirty);

            editor.FirstName = "Jo";
            Assert.True(editor.IsDirty);
            editor.SaveCommand.Execute(null);
            Assert.False(page.Sheet.IsOpen);
            Assert.Equal("Jo", UserManager.GetUser(jdoe.UserId!.Value)!.FirstName);

            page.AddUserCommand.Execute(null);
            Assert.True(page.Sheet.Editor!.IsNew);
            page.Sheet.Editor.CancelCommand.Execute(null);
            Assert.False(page.Sheet.IsOpen);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_client_editor_searches_its_sites_and_counts_the_chosen_ones()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            db.AddSiteAndUnit();
            var client = AddAccount("acme", AccessLevels.Client);
            var editor = new UserEditorViewModel(new ShadUI.DialogManager(), client);
            Assert.Equal(editor.SiteChoices.Count, editor.VisibleSiteChoices.Count);
            Assert.StartsWith("0 of ", editor.SitesCountText);

            editor.SiteChoices[0].IsSelected = true;
            Assert.StartsWith("1 of ", editor.SitesCountText);
            Assert.True(editor.IsDirty);

            editor.SiteSearch = "no such site anywhere";
            Assert.Empty(editor.VisibleSiteChoices);
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void The_audit_trail_reads_in_pages_and_filters_the_whole_trail()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var start = DateTime.UtcNow.AddMinutes(-10);
            for (var i = 0; i < AdminAuditTrailViewModel.PageSize + 5; i++)
                Write("Unit", "7", AuditTrail.Changed, start.AddSeconds(i), "Room");
            Write("Site", "3", AuditTrail.Created, start.AddSeconds(500), "Name needle");

            var newest = AuditTrail.Page(null, 10);
            Assert.Equal(10, newest.Count);
            Assert.Equal("Site", newest[0].Entity);
            var older = AuditTrail.Page(newest[^1].Id, 10);
            Assert.True(older[0].Id < newest[^1].Id);
            Assert.Single(AuditTrail.Page(null, 50, terms: new[] { "needle" }));
            Assert.All(AuditTrail.Page(null, 50, entity: "Unit"), e => Assert.Equal("Unit", e.Entity));

            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.SecurityTab;
            var trail = page.AuditTrail;
            Assert.False(trail.ShowsSkeleton);
            Assert.Equal(AdminAuditTrailViewModel.PageSize, trail.Entries.Count);
            Assert.True(trail.HasMore);
            trail.LoadOlderCommand.Execute(null);
            Assert.True(trail.Entries.Count > AdminAuditTrailViewModel.PageSize);

            trail.Filters.Chip(AdminAuditTrailViewModel.RecordKey)!.Value = "Site";
            trail.Filters.Chip(AdminAuditTrailViewModel.RecordKey)!.IsActive = true;
            Assert.All(trail.Entries, e => Assert.Equal("Site", e.Entity));
            Assert.False(trail.HasMore);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void The_date_chip_cuts_off_at_its_period()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(now.AddDays(-7), AdminAuditTrailViewModel.Since(AdminAuditTrailViewModel.LastWeek, now));
        Assert.Null(AdminAuditTrailViewModel.Since(null, now));
    }

    [Fact]
    public void A_restore_names_what_changed_since_the_backup_in_words()
    {
        Assert.Equal("Since this backup: 2 tests, 1 account and 1 unit were changed. These changes will be lost.",   // most first, then by name
            AdminViewModel.LostChanges(new[] { ("TestSession", "4"), ("TestResult", "5/2"), ("TestResult", "4/1"), ("Unit", "1"), ("User", "2") }));
        Assert.Equal("Since this backup: 1 site document was changed. These changes will be lost.",
            AdminViewModel.LostChanges(new[] { ("SiteDocument", "9") }));
        Assert.StartsWith("Nothing", AdminViewModel.LostChanges(Array.Empty<(string, string)>()));
        Assert.Equal(("image series", "image series"), AdminViewModel.RecordWords("ImageSeries"));
    }

    [AvaloniaFact]
    public void The_restore_question_counts_the_changes_made_since_the_backup()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            Write("Unit", "1", AuditTrail.Changed, DateTime.UtcNow, "Room");
            Write("Unit", "2", AuditTrail.Changed, DateTime.UtcNow.AddDays(-30), "Room");
            var page = new AdminViewModel();
            // The count is read off the UI thread and the question is asked back on it: pump the dispatcher, never block it.
            var asked = page.AskToRestore("x.db", "the manual backup from yesterday", DateTime.Now.AddDays(-1), "3 sites", null);
            var until = DateTime.UtcNow.AddSeconds(30);
            while (!asked.IsCompleted && DateTime.UtcNow < until) Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(asked.IsCompletedSuccessfully);
            Assert.Contains("the manual backup from yesterday", page.RestoreQuestion);
            Assert.Contains("1 unit was changed", page.RestoreQuestion);
            Assert.Contains("signed out", page.RestoreQuestion);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void Ages_read_in_minutes_hours_then_days()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0);
        Assert.Equal("12 min ago", AdminViewModel.Ago(now.AddMinutes(-12), now));
        Assert.Equal("5 h ago", AdminViewModel.Ago(now.AddHours(-5), now));
        Assert.Equal("12 days ago", AdminViewModel.Ago(now.AddDays(-12), now));
    }

    [AvaloniaFact]
    public void The_protection_summary_has_four_tiles_with_one_action_each()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.BackupsTab;
            Assert.Equal(new[] { "Database backup", "Asset backup", "Recovery key", "Sync" }, page.ProtectionTiles.Select(t => t.Title));
            Assert.All(page.ProtectionTiles, t => Assert.NotNull(t.Command));
            Assert.Equal("Not connected", page.ProtectionTiles[3].Value);
            page.ProtectionTiles[3].Command!.Execute(null);
            Assert.Equal(AdminViewModel.SyncTab, page.SelectedTab);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [AvaloniaFact]
    public void A_picked_or_typed_interval_saves_at_once()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            page.SelectedTab = AdminViewModel.PracticeTab;
            var row = page.Intervals.First();
            var other = row.Options.First(o => !o.IsCustom && o.Months is { } m && m != TestSchedule.GetIntervals()[row.Modality]);
            row.Choice = other;
            Assert.Equal(other.Months, TestSchedule.GetIntervals()[row.Modality]);

            row = page.Intervals.First();   // the table is read again after the save
            row.Choice = row.Options.First(o => o.IsCustom);
            row.CustomMonths = "17";
            Assert.Equal(17, TestSchedule.GetIntervals()[row.Modality]);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
