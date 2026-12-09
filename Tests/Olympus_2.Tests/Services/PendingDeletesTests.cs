using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Services;

/// <summary>Undo for deletes (<see cref="PendingDeletes"/>): a delete waits ten seconds, Undo takes it back, leaving runs it.</summary>
public class PendingDeletesTests
{
    private static (List<string> Log, Action Commit, Action Restore) Recorder(string name)
    {
        var log = new List<string>();
        return (log, () => log.Add("commit " + name), () => log.Add("restore " + name));
    }

    [Fact]
    public void A_delete_runs_once_the_undo_time_has_passed()
    {
        using var scope = new PendingDeletesScope();
        var (log, commit, restore) = Recorder("unit");
        scope.Deletes.Schedule("Units", 7, "unit XR-101", commit, restore);
        Assert.True(scope.Deletes.IsPending("Units", 7));

        scope.Advance(TimeSpan.FromSeconds(9.9));
        Assert.Empty(log);
        Assert.True(scope.Deletes.IsPending("Units", 7));

        scope.Advance(TimeSpan.FromSeconds(0.1));
        Assert.Equal(["commit unit"], log);
        Assert.False(scope.Deletes.IsPending("Units", 7));
        Assert.Equal(0, scope.Deletes.Count);

        scope.Advance(TimeSpan.FromSeconds(30));
        Assert.Single(log);   // runs once
    }

    [Fact]
    public void Undo_shows_the_record_again_and_the_delete_never_runs()
    {
        using var scope = new PendingDeletesScope();
        var (log, commit, restore) = Recorder("site");
        var entry = scope.Deletes.Schedule("Sites", 3, "site North", commit, restore);

        Assert.True(scope.Deletes.Undo(entry));
        Assert.Equal(["restore site"], log);
        Assert.False(scope.Deletes.IsPending("Sites", 3));

        scope.Advance(TimeSpan.FromSeconds(20));
        scope.Deletes.FlushAll();
        Assert.Equal(["restore site"], log);
        Assert.False(scope.Deletes.Undo(entry));   // a second Undo does nothing
    }

    [Fact]
    public void Undo_after_the_delete_ran_is_too_late()
    {
        using var scope = new PendingDeletesScope();
        var (log, commit, restore) = Recorder("task");
        var entry = scope.Deletes.Schedule("CalendarTasks", 5, "task \"Visit\"", commit, restore);
        scope.Advance(PendingDeletes.UndoWindow);

        Assert.False(scope.Deletes.Undo(entry));
        Assert.Equal(["commit task"], log);
    }

    [Fact]
    public void Two_quick_deletes_each_keep_their_own_time_and_undo()
    {
        using var scope = new PendingDeletesScope();
        var log = new List<string>();
        scope.Deletes.Schedule("ServiceCalls", 1, "first", () => log.Add("commit 1"), () => log.Add("restore 1"));
        scope.Advance(TimeSpan.FromSeconds(3));
        var second = scope.Deletes.Schedule("ServiceCalls", 2, "second", () => log.Add("commit 2"), () => log.Add("restore 2"));
        Assert.Equal(2, scope.Deletes.Count);

        scope.Advance(TimeSpan.FromSeconds(7));   // 10 s after the first, 7 s after the second
        Assert.Equal(["commit 1"], log);
        Assert.True(scope.Deletes.IsPending("ServiceCalls", 2));

        Assert.True(scope.Deletes.Undo(second));
        scope.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(["commit 1", "restore 2"], log);
    }

    [Fact]
    public void Flush_runs_every_waiting_delete_now_in_order()
    {
        using var scope = new PendingDeletesScope();
        var log = new List<string>();
        scope.Deletes.Schedule("DoseReports", 1, "a", () => log.Add("a"), () => { });
        scope.Deletes.Schedule("TestInstruments", 1, "b", () => log.Add("b"), () => { });

        scope.Deletes.FlushAll();

        Assert.Equal(["a", "b"], log);
        Assert.Equal(0, scope.Deletes.Count);
    }

    [Fact]
    public void A_reload_leaves_out_only_the_waiting_records_of_that_table()
    {
        using var scope = new PendingDeletesScope();
        scope.Deletes.Schedule("Units", 2, "unit", () => { }, () => { });
        int?[] ids = [1, 2, 3, null];

        Assert.Equal([1, 3, null], scope.Deletes.Visible(ids, "Units", i => i));
        Assert.Equal(ids, scope.Deletes.Visible(ids, "Sites", i => i));   // another table's id 2 stays
        Assert.False(scope.Deletes.IsPending("Units", null));
    }

    [Fact]
    public void A_delete_that_reloads_its_page_while_it_runs_is_no_longer_filtered()
    {
        // A failed delete shows the record again by reloading: by then it must not count as waiting.
        using var scope = new PendingDeletesScope();
        bool? pendingDuringCommit = null;
        scope.Deletes.Schedule("Units", 4, "unit", () => pendingDuringCommit = scope.Deletes.IsPending("Units", 4), () => { });

        scope.Deletes.FlushAll();

        Assert.False(pendingDuringCommit);
    }

    [AvaloniaFact]
    public void Leaving_the_page_runs_its_waiting_deletes()
    {
        using var db = TestDatabase.Create();
        SignInAsAdmin(db);
        try
        {
            using var scope = new PendingDeletesScope();
            var home = new HomeViewModel(new PageFactory(name => new PageViewModel { PageName = name }));
            var ran = false;
            scope.Deletes.Schedule("Units", 1, "unit", () => ran = true, () => { });

            home.GoToSettingsCommand.Execute(null);

            Assert.True(ran);
            Assert.Equal(0, scope.Deletes.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Signing_out_runs_the_waiting_deletes_as_the_account_that_made_them()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        try
        {
            using var scope = new PendingDeletesScope();
            HomeViewModel? home = null;
            PageFactory? factory = null;
            factory = new PageFactory(name => name switch
            {
                ApplicationPageNames.Login => new LoginViewModel(),
                ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
                _ => new PageViewModel { PageName = name }
            });
            var main = new MainViewModel(factory);
            main.LoginCommand.Execute(new[] { "Admin", "Admin" });
            Assert.True(main.IsSignedIn);

            string? ranAs = null;
            scope.Deletes.Schedule("Units", 1, "unit", () => ranAs = GlobalConfig.currentUser?.Username, () => { });
            main.LogoutCommand.Execute(null);

            Assert.Equal("Admin", ranAs);
            Assert.Equal(0, scope.Deletes.Count);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
