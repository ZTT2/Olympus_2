using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Simulation;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The shell asks a page with unsaved work (<see cref="IPageLeaveGuard"/>) before every way of leaving it: another page,
/// Sign out and Exit Olympus. A new sign-in never meets the last user's page.
/// </summary>
public class LeaveGuardTests
{
    /// <summary>A page that says it has unsaved work and keeps what it was asked to do afterwards.</summary>
    private sealed class GuardedPage : PageViewModel, IPageLeaveGuard
    {
        public bool HasUnsavedWork { get; set; } = true;
        public Action? Afterwards { get; private set; }
        public int Asked { get; private set; }

        public bool TryLeave(Action leave)
        {
            if (!HasUnsavedWork) return true;
            Asked++;
            Afterwards = leave;
            return false;
        }

        /// <summary>The user chose Save or Discard: the work is settled and what was asked for happens.</summary>
        public void Settle()
        {
            HasUnsavedWork = false;
            Afterwards?.Invoke();
        }
    }

    /// <summary>Signed in on the guarded page; <paramref name="real"/> gives the real page for a name (null: a plain page).</summary>
    private static (MainViewModel Main, HomeViewModel Home, GuardedPage Page) SignedInOnAGuardedPage(
        Func<ApplicationPageNames, PageViewModel?>? real = null)
    {
        var guarded = new GuardedPage { PageName = ApplicationPageNames.Shielding };
        HomeViewModel? home = null;
        PageFactory? factory = null;
        factory = new PageFactory(name => name switch
        {
            ApplicationPageNames.Login => new LoginViewModel(),
            ApplicationPageNames.Home => home ??= new HomeViewModel(factory!),
            ApplicationPageNames.Shielding => guarded,
            _ => real?.Invoke(name) ?? new PageViewModel { PageName = name }
        });
        var main = new MainViewModel(factory);
        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        var shell = Assert.IsType<HomeViewModel>(main.CurrentPage);
        shell.GoToShieldingCommand.Execute(null);
        Assert.Same(guarded, shell.CurrentView);
        return (main, shell, guarded);
    }

    [Fact]
    public void Another_page_waits_for_the_answer_and_opens_after_it()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, home, page) = SignedInOnAGuardedPage();

        home.GoToSettingsCommand.Execute(null);
        Assert.Same(page, home.CurrentView);
        Assert.Equal(1, page.Asked);

        page.Settle();
        Assert.NotSame(page, home.CurrentView);
        Assert.Equal(ApplicationPageNames.Settings, home.CurrentPageName);
        GlobalConfig.currentUser = null;
    }

    [Fact]
    public void Sign_out_asks_about_unsaved_work_first_and_signs_out_after_the_answer()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (main, home, page) = SignedInOnAGuardedPage();

        main.LogoutCommand.Execute(null);
        Assert.NotNull(main.CurrentUser);                       // still signed in: the page is asking
        Assert.Same(home, main.CurrentPage);
        Assert.Equal(1, page.Asked);

        page.Settle();
        Assert.Null(main.CurrentUser);
        Assert.IsType<LoginViewModel>(main.CurrentPage);
    }

    [Fact]
    public void Exit_Olympus_asks_about_unsaved_work_before_it_asks_about_closing()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (main, _, page) = SignedInOnAGuardedPage();
        var closed = 0;
        main.CloseApplication = () => closed++;

        main.ExitCommand.Execute(null);
        Assert.Equal(1, page.Asked);
        Assert.Equal(0, closed);
        Assert.NotNull(page.Afterwards);                        // Exit runs again once the work is settled
        GlobalConfig.currentUser = null;
    }

    [Fact]
    public void A_new_sign_in_opens_its_start_page_even_if_the_last_page_still_had_unsaved_work()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (main, home, page) = SignedInOnAGuardedPage();

        // The session ends without the page being asked (as if signed out some other way).
        UserAuthentication.Logout();
        main.RefreshCurrentUser();
        main.GoToLoginCommand.Execute(null);

        main.LoginCommand.Execute(new[] { "Admin", "Admin" });
        Assert.Same(home, main.CurrentPage);
        Assert.NotSame(page, home.CurrentView);                 // not the last user's page, and no question from it
        Assert.Equal(0, page.Asked);
        Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);
        GlobalConfig.currentUser = null;
    }
    // A18-01: a page change the guard defers gets the same wiring as one that happens at once.

    [AvaloniaFact]
    public void A_Dashboard_opened_after_the_answer_can_still_open_Boards()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, home, page) = SignedInOnAGuardedPage(name => name == ApplicationPageNames.Dashboard ? new DashboardViewModel() : null);

        home.GoToDashboardCommand.Execute(null);
        Assert.Same(page, home.CurrentView);
        page.Settle();

        var dashboard = Assert.IsType<DashboardViewModel>(home.CurrentView);
        Assert.True(dashboard.CanOpenBoards);
        dashboard.OpenBoardsPageCommand.Execute(null);
        Assert.Equal(ApplicationPageNames.Boards, home.CurrentPageName);
        home.Jobs.Dispose();
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void A_week_asked_for_from_another_page_opens_on_Boards_after_the_answer()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, home, page) = SignedInOnAGuardedPage(name => name == ApplicationPageNames.Boards ? new BoardsViewModel() : null);

        Olympus_2.Services.BoardsNavigator.OpenWeek(new DateTime(2027, 3, 10));   // a Wednesday
        Assert.Same(page, home.CurrentView);
        page.Settle();

        var boards = Assert.IsType<BoardsViewModel>(home.CurrentView);
        Assert.Equal(ApplicationPageNames.Boards, home.CurrentPageName);
        Assert.Equal(new DateTime(2027, 3, 8), boards.WeekStart);
        Assert.True(boards.IsWeekStripOpen);
        home.Jobs.Dispose();
        GlobalConfig.currentUser = null;
    }

    [AvaloniaFact]
    public void A_study_chosen_from_another_page_opens_after_the_answer()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (_, home, page) = SignedInOnAGuardedPage(name => name == ApplicationPageNames.Simulation ? new SimulationViewModel() : null);
        var study = JobFixtures.NewStudy("Chosen from the flyout");

        home.OpenSimulationStudy(study.Uid);          // the jobs flyout's Open or the completion toast's Open
        Assert.Same(page, home.CurrentView);
        page.Settle();

        var simulation = Assert.IsType<SimulationViewModel>(home.CurrentView);
        Assert.Equal(study.Id, simulation.OpenStudy?.StudyId);
        home.Jobs.Dispose();
        GlobalConfig.currentUser = null;
    }
}
