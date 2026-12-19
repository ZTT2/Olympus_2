using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class MainViewModel : PageViewModel
{
    // Assigned by GoToLogin() in the constructor.
    [ObservableProperty] private PageViewModel _currentPage = null!;

    /// <summary>The signed-in account; null on the login screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsersName), nameof(AccessLevelName), nameof(AccountTooltip), nameof(IsAdministrator), nameof(CanUsePhysicistApplications), nameof(CanUseEducationApplications), nameof(IsTrainee), nameof(IsSupervisedTrainee), nameof(IsClientAccount), nameof(IsSignedIn), nameof(IsDailyQcTechnologist))]
    private User? _currentUser;


    [ObservableProperty] private DialogManager _dialog;

    private readonly PageFactory _pageFactory;

    [ObservableProperty] private ToastManager _toastManager;

    /// <summary>The app-wide wait timers (Q56); their chips show over every page.</summary>
    public Services.WaitTimers WaitTimers => Services.WaitTimers.Current;

    /// <summary>The cross on a timer's chip.</summary>
    [RelayCommand]
    private void RemoveWaitTimer(Services.WaitTimer? timer)
    {
        if (timer is not null) WaitTimers.Remove(timer);
    }

    

    public MainViewModel(PageFactory pageFactory) : this(pageFactory, TimeProvider.System, () => SimMedViewModel.AnyScenarioRunning) { }

    /// <summary>The shell with its own clock for the idle lock (tests move it by hand) and what holds its timer.</summary>
    internal MainViewModel(PageFactory pageFactory, TimeProvider idleClock, Func<bool> idleHeld)
    {
        _pageFactory = pageFactory;
        _dialog = new DialogManager();
        _dialog.Register<Views.ReleaseNotesView, ReleaseNotesViewModel>();
        _dialog.Register<Views.RecoveryKeyView, RecoveryKeyViewModel>();
        _dialog.Register<Views.PdfPasswordView, PdfPasswordViewModel>();
        _toastManager = new ToastManager();
        UserAuthentication.CurrentUserUpdated += (_, _) => RefreshCurrentUser();
        // A restored database may have different accounts: everyone signs in again.
        Services.BackupService.DatabaseRestored += (_, _) => Logout();
        // A locked database (D148) shows the unlock page; once the recovery key has opened it, the sign-in page.
        Services.DatabaseEncryption.Unlocked += (_, _) => GoToLogin();
        // A page that has been left can't show its own toast, so it raises a notice and the main window shows it.
        // It may be raised from a worker thread (the GPU lost mid-job): the toast is made on the UI thread.
        Services.UserNotices.Raised += (title, message) =>
        {
            void Show() => ToastManager.CreateToast(title).WithContent(message).DismissOnClick().Show();
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Show();
            else Avalonia.Threading.Dispatcher.UIThread.Post(Show);
        };
        // Background work (a simulation job) tells the user it finished; the notice may come from a worker thread.
        Services.UserNotices.InfoRaised += (title, message, open) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowInfo(title, message, open));
        Services.UserNotices.FileSavedRaised += path => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowFileSaved(path));
        // Undo toasts (a delete waiting for its Undo time, any other reversible action: Services/UndoOffers) live here, so
        // leaving the page doesn't take them away.
        Services.UndoOffers.Toast = ShowUndo;
        // In-app updates (D340): "Update ready" with Restart Now; Restart Now from Settings comes here too.
        Services.AppUpdates.ReadyToast = version => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowUpdateReady(version));
        Services.AppUpdates.RestartHandler = RestartToUpdate;
        IdleLock = new IdleLockViewModel(new Services.IdleLock(idleClock, () => CurrentUser is not null, idleHeld),
            () => CurrentUser, () => LogoutCommand.Execute(null)) { DescribeKept = DescribeKeptWhileLocked, EndAccount = SignOutIfAccountEnded };
        // A changed idle lock setting (Administration › Data) applies at once.
        Services.IdleLock.SettingSaved += (_, _) => ReadIdleLockSetting();
        // A pulled Users row may suspend, end or delete the signed-in account (ADM.03, ADM.10): it is signed out.
        Services.Sync.AppSync.Scheduler.RunFinished += result =>
        {
            // A run that was stopped or failed can have pulled rows that its result does not count.
            if (result.Pulled > 0 || !result.Succeeded) Avalonia.Threading.Dispatcher.UIThread.Post(SignOutIfAccountEnded);
            Services.ServiceDeskEmail.SettleAfterSync();   // Q90: an email that was queued is logged as sent once it is
        };
        FollowPractices();
        FollowDesktopShortcuts();
        GoToLogin();
    }

    /// <summary>
    /// After a sync run that pulled changes: when the signed-in account's own row now keeps it from signing in (suspended,
    /// past its access end date, or deleted), it is signed out at once, as it could not sign in again.
    /// </summary>
    internal void SignOutIfAccountEnded()
    {
        // While this computer joins a sync service its new database does not hold the account yet; the join signs everyone out at its end.
        if (CurrentUser?.UserId is not { } id || Services.Sync.SyncJoining.IsJoining) return;
        User? fresh = null;
        var isJoinPending = false;
        if (Attempt(() =>
            {
                using (var connection = Db.Open()) isJoinPending = SyncStore.IsJoinPending(connection);
                fresh = UserManager.GetUser(id);
            }, "Could not reload the signed-in account.") is not null || isJoinPending) return;
        if (fresh is not null && fresh.CanSignIn(DateTime.Today)) return;
        Services.LogService.Warn($"Signed out {CurrentUser.Username}: the account was suspended, ended or deleted on another computer");
        SignOut();
        ToastManager.CreateToast("Signed out")
            .WithContent("Your account was suspended or its access ended. Ask an administrator.")
            .DismissOnClick()
            .Show();
    }

    /// <summary>The idle lock screen (D227): locks the app after the set time without input; nothing is signed out.</summary>
    public IdleLockViewModel IdleLock { get; }

    partial void OnCurrentUserChanged(User? value)
    {
        if (value is not null) ReadIdleLockSetting();
        IdleLock.UserChanged();
        // B3.10: a client account's pages (Daily QC) in its language; staff and the sign-in screen stay English.
        Olympus.Look.ClientText.Use(value is not null && ClientAccess.IsClient(value) ? UserManager.LanguageOf(value.UserId) : null);
    }

    /// <summary>Reads this computer's idle lock setting; one that can't be read keeps the lock on at the default.</summary>
    private void ReadIdleLockSetting()
    {
        try
        {
            IdleLock.Lock.Minutes = Services.IdleLock.ReadSetting();
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Error("Could not read the idle lock setting; using the default", e);
            IdleLock.Lock.Minutes = Services.IdleLock.DefaultMinutes;
        }
    }

    /// <summary>The label of an information toast's button (<see cref="Services.UserNotices.Info"/>).</summary>
    public const string OpenNoticeLabel = "Open";

    /// <summary>Shows an information notice as a toast; with <paramref name="open"/>, the toast has an Open button that runs it.</summary>
    internal void ShowInfo(string title, string message, Action? open)
    {
        var toast = ToastManager.CreateToast(title).WithContent(message).DismissOnClick();
        if (open is not null) toast = toast.WithAction(OpenNoticeLabel, open);
        toast.ShowInfo();
    }


    /// <summary>Q17: an export was filed by Settings › Exports: "Saved …" with Open and Show in folder.</summary>
    internal void ShowFileSaved(string path)
    {
        var toast = ToastManager.CreateToast("Export saved").WithContent(Path.GetFileName(path)).DismissOnClick()
            .WithAction("Open", () => _ = OpenSavedAsync(path))
            .WithAction("Show in folder", () => _ = LauncherService.ShowInFolderAsync(null, path));
        // Q89: a PDF can be locked with a password; the locked copy is saved beside it.
        if (string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase) && !Path.GetFileNameWithoutExtension(path).Contains("(locked", StringComparison.OrdinalIgnoreCase))
            toast = toast.WithAction("Lock with a password…", () => Dialog.CreateDialog(new PdfPasswordViewModel(Dialog, path)).Dismissible().Show());
        toast.ShowInfo();
    }

    // A type the app does not open (a ZIP) is shown in its folder instead.
    private static async Task OpenSavedAsync(string path)
    {
        if (await LauncherService.OpenFileAsync(null, path) != OpenFileResult.Opened) await LauncherService.ShowInFolderAsync(null, path);
    }

    public string UsersName => CurrentUser is null
        ? string.Empty
        : string.IsNullOrWhiteSpace(CurrentUser.Title)
            ? CurrentUser.DisplayName
            : string.Concat(CurrentUser.DisplayName, ", ", CurrentUser.Title);

    /// <summary>The signed-in account's access level (Administrator, Physicist, Client): second line of the account button.</summary>
    public string AccessLevelName => CurrentUser?.AccessLevelName ?? string.Empty;

    /// <summary>Account button tooltip: "Account", plus the job role when the account has one.</summary>
    public string AccountTooltip => string.IsNullOrWhiteSpace(CurrentUser?.Role) ? "Account" : $"Account: {CurrentUser.Role}";

    public bool IsSignedIn => CurrentUser is not null;

    /// <summary>Access level 0: shows the Admin page button.</summary>
    public bool IsAdministrator => CurrentUser?.IsAdministrator == true;

    /// <summary>Administrators and physicists: shows the Physicist Applications group in the sidebar.</summary>
    public bool CanUsePhysicistApplications => CurrentUser?.CanUsePhysicistApplications == true;

    /// <summary>Administrators, physicists and trainees: shows the Education and training section (D163).</summary>
    public bool CanUseEducationApplications => CurrentUser?.CanUseEducationApplications == true;

    /// <summary>A trainee account: hides the client applications and the site search (D163).</summary>
    public bool IsTrainee => CurrentUser?.IsTrainee == true;

    /// <summary>A trainee with a supervisor: shows the Equipment Manager in its sidebar, where it tests units (D306).</summary>
    public bool IsSupervisedTrainee => CurrentUser?.IsSupervisedTrainee == true;

    /// <summary>A client account marked "Can enter Daily QC" (D305): shows Daily QC under the client applications.</summary>
    /// <summary>True when signed in as a client account (not staff or trainee).</summary>
    public bool IsClientAccount => CurrentUser is not null && !CanUsePhysicistApplications && !IsTrainee;

    public bool IsDailyQcTechnologist => CurrentUser?.IsDailyQcTechnologist == true;

    /// <summary>Re-reads the signed-in account (after editing your own profile in Settings).</summary>
    public void RefreshCurrentUser()
    {
        if (CurrentUser?.UserId is not { } id) return;
        // A failed read keeps the account as it was (logged).
        Attempt(() =>
        {
            if (UserManager.GetUser(id) is { } fresh)
            {
                GlobalConfig.currentUser = fresh;
                CurrentUser = fresh;
            }
        }, "Could not reload the signed-in account.");
    }

    [RelayCommand]
    private void GoToLogin()
    {
        CurrentPage = _pageFactory.GetPageViewModel(Services.DatabaseEncryption.IsLocked ? ApplicationPageNames.UnlockDatabase : ApplicationPageNames.Login);
    }


    [RelayCommand]
    private void GoToHome()
    {
        var home = _pageFactory.GetPageViewModel(ApplicationPageNames.Home);
        // Every sign-in starts on its start page (the home page is kept between sign-ins).
        if (home is HomeViewModel h)
        {
            h.ResetSearch();
            h.ForgetKeptPages();                               // the last account's kept pages (page lifetime)
            h.SignOut ??= () => LogoutCommand.Execute(null);   // the search box's Sign out action
            h.NotificationCentre.ReadAgainAtNextPage();        // the bell reads at the start page (SHL-03)
            h.ShowStartPageAfterFirstFrame();                  // the shell draws first, with a skeleton (SHL-02)
            h.SyncStatus.Refresh();
        }
        CurrentPage = home;
    }

    /// <summary>
    /// After sign-in, one dialog at most: the recovery key for the first administrator after a new device key was made
    /// (D148; "Later" shows it again at the next sign-in), else the release notes.
    /// </summary>
    private void ShowAfterSignIn()
    {
        if (CurrentUser?.IsAdministrator == true && Services.DatabaseEncryption.RecoveryKeyNeedsSaving)
        {
            Dialog.CreateDialog(RecoveryKeyViewModel.ForNewKey(Dialog)).Show();
            return;
        }
        ShowReleaseNotes();
    }

    /// <summary>
    /// After sign-in: opens the release notes panel ("What changed in your tests") when the user's effective release is
    /// not the one they last saw. Nothing here can block sign-in; closing the dialog any way stores the release as seen.
    /// </summary>
    private void ShowReleaseNotes()
    {
        if (ReleaseNotesViewModel.CreateFor(Dialog, CurrentUser) is not { } notes) return;
        Dialog.CreateDialog(notes)
            .Dismissible()
            .WithSuccessCallback(_ => notes.MarkSeen())
            .WithCancelCallback(notes.MarkSeen)
            .Show();
    }

    /// <summary>
    /// Signs out: clears the current user and returns to the login screen. While a simulation is queued or running it asks
    /// "Cancel the running simulation?" first: Yes cancels it and signs out, No stays signed in.
    /// </summary>
    [RelayCommand]
    private void Logout()
    {
        // Signing out leaves the open page: a page with unsaved work asks first, and signs out once the user has saved or discarded.
        if (!MayLeaveOpenPage(Logout)) return;
        if (SimulationJobs.PromptBeforeLeaving(AppLeaveKind.SignOut) == AppLeavePrompt.CancelSimulation)
        {
            AskToCancelSimulation(SimulationJobs.CancelBeforeSignOutMessage, SignOut);
            return;
        }

        SignOut();
    }

    /// <summary>Closes the dialogs of every page the window shows (set by the main window).</summary>
    internal Action CloseOpenDialogs { get; set; } = () => { };

    private void SignOut()
    {
        // Deletes waiting for their Undo time run now, as the account that made them.
        Services.PendingDeletes.Current.FlushAll();
        // The header timer saves its time as the account that ran it (SHL.13).
        (CurrentPage as HomeViewModel)?.BeforeSignOut();
        // Dialogs belong to the account that opened them. One can be open here: the lock screen's sign-out, an account that ended, a restore.
        CloseOpenDialogs();
        Dialog.Dispose();   // closes all, keeps the registrations
        // A Preview Image run never asks; it belongs to the account that signs out.
        SimulationJobs.CancelAll();
        // A sync run belongs to the account that signs out: it stops before the next account signs in (D167).
        Services.Sync.AppSync.CancelRun();
        // Viewer windows belong to the account that opened them: close them (saving their measurements) while it is
        // still signed in, so none stays open, or writable, for the next account.
        DicomViewerWindow.CloseAll();
        // Page windows too: each keeps its filters for the account and disposes its page.
        PageWindow.CloseAll();
        SiteMapWindow.CloseAll();
        TempReportFile.Purge(TempReportFile.StillRead);   // reports and email drafts of the account that signs out
        _waitingRequest = null;   // nothing the last account asked for runs for the next one (Q85)
        UserAuthentication.Logout();
        CurrentUser = null;
        GoToLogin();
    }

    /// <summary>
    /// Exit Olympus… in the account menu: always asks first. Only Exit Olympus closes the app; Cancel, Esc or a
    /// click outside the dialog leaves it open. While a simulation is queued or running the one question is
    /// "Cancel the running simulation?" instead (Yes cancels it and closes Olympus).
    /// </summary>
    [RelayCommand]
    private void Exit()
    {
        // Unsaved work first (Save, Discard or Cancel on the page), then the question about closing Olympus.
        if (!MayLeaveOpenPage(Exit)) return;
        if (SimulationJobs.PromptBeforeLeaving(AppLeaveKind.Exit) == AppLeavePrompt.CancelSimulation)
        {
            AskToCancelSimulation(SimulationJobs.CancelBeforeExitMessage, CloseOlympus);
            return;
        }

        Dialog.CreateDialog("Exit Olympus?", "Olympus closes on this computer. Everything you have saved stays in the database.")
            .WithPrimaryButton("Exit Olympus", CloseOlympus)
            .WithCancelButton("Cancel")
            .Dismissible()
            .Show();
    }

    /// <summary>The button of the "Update ready" toast and Settings › About Olympus.</summary>
    public const string RestartNowLabel = "Restart Now";

    /// <summary>How long the "Update ready" toast stays (the update also installs on the next exit, so missing it costs nothing).</summary>
    public const double UpdateReadySeconds = 20;

    /// <summary>"Update ready" toast (D340): the app update is downloaded; Restart Now installs it at once.</summary>
    internal void ShowUpdateReady(string version) =>
        ToastManager.CreateToast("Update ready")
            .WithContent($"Olympus {version} is downloaded. Restart Olympus to use it, or it installs when you exit.")
            .WithAction(RestartNowLabel, RestartToUpdate)
            .WithDelay(UpdateReadySeconds)
            .DismissOnClick()
            .ShowInfo();

    /// <summary>
    /// Restart Now (D340): asks about unsaved work and a running simulation like Exit Olympus, but not "Exit Olympus?"
    /// (the user just asked for it), then closes Olympus; the exit path installs the app update and starts Olympus again.
    /// </summary>
    internal void RestartToUpdate()
    {
        if (!MayLeaveOpenPage(RestartToUpdate)) return;
        if (SimulationJobs.PromptBeforeLeaving(AppLeaveKind.Exit) == AppLeavePrompt.CancelSimulation)
        {
            AskToCancelSimulation(SimulationJobs.CancelBeforeExitMessage, RestartAndClose);
            return;
        }

        RestartAndClose();
    }

    private void RestartAndClose()
    {
        RestartRequested?.Invoke();
        CloseOlympus();
    }

    /// <summary>Marks the restart before Olympus closes; tests replace it so the app's one updater is not touched.</summary>
    internal Action? RestartRequested { get; set; } = () => Services.AppUpdates.Current.RestartAfterExit = true;

    /// <summary>"Cancel the running simulation?": Yes cancels every job, waits for them to stop and runs <paramref name="proceed"/>; No, Esc or a click outside does nothing.</summary>
    private void AskToCancelSimulation(string message, Action proceed) =>
        Dialog.CreateDialog(SimulationJobs.CancelQuestionTitle, message)
            .WithPrimaryButton(SimulationJobs.CancelYes, () => _ = StopSimulationThen(proceed), DialogButtonStyle.Destructive)
            .WithCancelButton(SimulationJobs.CancelNo)
            .Dismissible()
            .Show();

    /// <summary>True while sign-out or Exit waits for the simulation jobs to stop ("Stopping the simulation…" is shown).</summary>
    [ObservableProperty] private bool _isStoppingSimulation;

    /// <summary>The text under the "Stopping the simulation…" notice.</summary>
    public const string StoppingDetail = "Olympus goes on as soon as it has stopped.";

    /// <summary>
    /// Cancels every job and waits for them to stop off the UI thread (<see cref="Loader.Heavy{T}"/>, at most
    /// <see cref="SimulationJobs.CancelWait"/>) while a "Stopping the simulation…" notice shows, then runs
    /// <paramref name="proceed"/> on this thread. A second request while one waits does nothing.
    /// </summary>
    internal async Task StopSimulationThen(Action proceed)
    {
        if (IsStoppingSimulation) return;
        IsStoppingSimulation = true;
        ToastManager.CreateToast(SimulationJobs.StoppingMessage).WithContent(StoppingDetail)
            .WithDelay(SimulationJobs.CancelWait.TotalSeconds).ShowInfo();
        try
        {
            await Loader.Heavy(SimulationJobs.CancelAllAndWait);
        }
        finally
        {
            IsStoppingSimulation = false;
        }

        proceed();
    }

    /// <summary>
    /// Asks the page open in the shell whether it can be left (<see cref="IPageLeaveGuard"/>). False means the page is asking
    /// about unsaved changes and will run <paramref name="retry"/> itself if the user saves or discards.
    /// </summary>
    private bool MayLeaveOpenPage(Action retry) => CurrentPage is not HomeViewModel home || home.MayLeaveCurrentPage(retry);

    /// <summary>Exit Olympus confirmed: the page on screen keeps its filters for the account (list views), then Olympus closes.</summary>
    private void CloseOlympus()
    {
        (CurrentPage as HomeViewModel)?.RememberListView();
        (CurrentPage as HomeViewModel)?.BeforeSignOut();   // the header timer saves its time (SHL.13)
        EndDesktopShortcuts();   // no names stay on the taskbar (Q85)
        CloseApplication();
    }

    /// <summary>What confirming Exit Olympus does. Tests replace it so they can see it run without closing the test host.</summary>
    internal Action CloseApplication { get; set; } = ExitApplication;

    /// <summary>
    /// Shuts down through the Avalonia lifetime so windows close cleanly on every OS
    /// (Environment.Exit skips that, which on macOS can leave the dock icon in a bad state).
    /// </summary>
    private static void ExitApplication()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (!desktop.TryShutdown())
                Environment.Exit(0);
        }
        else
        {
            Environment.Exit(0);
        }
    }

    /// <summary>
    /// Sign In (button or Enter). For an account that must change its password, the login screen moves to
    /// a "choose a new password" step and the same command then saves it and opens the app.
    /// </summary>
    [RelayCommand]
    private async Task Login(object? Parameters)
    {
        if (CurrentPage is LoginViewModel { IsPasswordChangeRequired: true } changing)
        {
            if (changing.TryCompletePasswordChange() is { } changed)
            {
                CurrentUser = changed;
                GoToHome();
                ShowAfterSignIn();
                ToastManager.CreateToast("Password changed")
                    .WithContent("Your new password is saved.")
                    .WithDelay(2)
                    .OnBottomRight()
                    .ShowSuccess();
            }

            return;
        }

        var parameters = Parameters as string[] ?? new[] { "", "" };
        var username = parameters.Length > 0 ? parameters[0] : null;
        var password = parameters.Length > 1 ? parameters[1] : null;

        if (string.IsNullOrEmpty(username))
        {
            LoginFailed("Username cannot be blank", 1.5);
            return;
        }

        if (string.IsNullOrEmpty(password))
        {
            LoginFailed("Password cannot be blank", 1.5);
            return;
        }

        // The password check (600,000 hash rounds) runs on the pool in the app, so the window stays responsive.
        // Nothing is written off the UI thread: the sign-in itself is completed below, after the await.
        var loginPage = CurrentPage as LoginViewModel;
        if (loginPage is not null) loginPage.IsCheckingPassword = true;
        SignInResult result;
        User? account;
        string? onlineProblem = null;
        string? joinProblem = null;
        try
        {
            (result, account) = await CheckAsync();
            // A new computer signing in with a sync server (not with this computer's own administrator) joins it: the database
            // becomes the service's records, the sign-in page a fresh one, and the person's server password works here.
            if (result == SignInResult.Failed && loginPage is { SignsInWithServer: true } joining)
            {
                joining.BusyText = LoginViewModel.JoiningServerText;
                joinProblem = await Services.Sync.SyncServerSignIn.JoinAsync(joining.ServerAddressText, username, password,
                    System.Threading.CancellationToken.None);
                if (joinProblem is null) (result, account) = await CheckAsync();
            }
            // A joined installation: an account pulled from the sync service has no usable password here until its first sign-in,
            // and one changed on another computer still has the old one. The service checks it and it is stored here (3b, 2A).
            else if (result == SignInResult.Failed)
            {
                // SHL-07: the button says so, and Cancel shows when the service is slow to answer.
                var stop = loginPage?.BeginSyncCheck() ?? System.Threading.CancellationToken.None;
                var online = await Services.Sync.SyncSignIn.TryAsync(username, password, stop);
                if (online.PasswordStored) (result, account) = await CheckAsync();
                onlineProblem = stop.IsCancellationRequested && !online.PasswordStored ? LoginViewModel.SyncCheckStoppedText : online.Problem;
            }
        }
        finally
        {
            if (loginPage is not null) loginPage.IsCheckingPassword = false;
        }

        Task<(SignInResult, User?)> CheckAsync() => Loader.Heavy(() =>
        {
            var r = UserAuthentication.CheckPassword(username, password, out var a);
            return (r, a);
        });

        if (result == SignInResult.Succeeded && !UserAuthentication.CompleteSignIn(account!))
            result = SignInResult.Unavailable;
        SignInHistory.TryRecord(username, result, DateTime.UtcNow);   // ADM.09: this computer's sign-in history

        switch (result)
        {
            case SignInResult.Disabled:
                LoginFailed(AccountDisabledMessage, 4);
                break;
            case SignInResult.Succeeded:
                Services.LastSignIn.Save(username);   // filled in at the next sign-in here (SHL-07)
                CurrentUser = GlobalConfig.currentUser;
                GoToHome();
                ShowAfterSignIn();
                break;
            case SignInResult.PasswordChangeRequired when CurrentPage is LoginViewModel login:
                login.BeginPasswordChange(account!);
                break;
            case SignInResult.Unavailable:
                LoginFailed(SignInUnavailableMessage, 3);
                break;
            default:
                // The sync service's reason when it was asked (unreachable, a new password needed there), else the usual one.
                // The sync server's reason when this computer tried to join it.
                var problem = joinProblem ?? onlineProblem;
                LoginFailed(problem ?? "Incorrect username or password", problem is null ? 2 : 4);
                break;
        }
    }

    /// <summary>ADM.03, ADM.10: shown when the password was right but the account is suspended or its access has ended.</summary>
    public const string AccountDisabledMessage = "This account can't sign in: it is suspended or its access has ended. Ask an administrator.";

    /// <summary>Shown when the credentials could not be checked or the sign-in not recorded (a busy or locked database): nothing is wrong with the password.</summary>
    public const string SignInUnavailableMessage = "Could not sign in right now. Wait a moment and try again.";

    /// <summary>The label of the Undo toast's button (<see cref="Services.UndoOffers"/>).</summary>
    public const string UndoLabel = "Undo";

    /// <summary>"Deleted &lt;name&gt;" (or what else was done) with an Undo button for the Undo time; a late Undo says so.</summary>
    internal void ShowUndo(Services.IUndoableAction action) =>
        ToastManager.CreateToast(action.Message)
            .DismissOnClick()
            .WithAction(UndoLabel, () =>
            {
                if (!Services.UndoJournal.Shared.Undo(action) && !action.Undo())   // the journal forgets it (block #4)
                    ToastManager.CreateToast("Too late to undo").WithContent(action.TooLateMessage).DismissOnClick().Show();
            })
            .WithDelay(Services.UndoOffers.UndoWindow.TotalSeconds)
            .Show();

    private void LoginFailed(string message, double seconds)
    {
        // On the sign-in screen the reason sits under the password and stays until the user types (SHL-07).
        if (ShowSignInError(message)) return;
        ToastManager.CreateToast("Login failed")
            .WithContent(message)
            .WithDelay(seconds)
            .OnBottomRight()
            .Show();
    }
}
