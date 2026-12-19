using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels.Tour;

namespace Olympus_2.ViewModels;

/// <summary>
/// One command of the command bar (glossary: App command): its words, the other words that find it (<see cref="Aliases"/>), the
/// shortcut it shares (<see cref="Shortcut"/>) and what it does. <see cref="Id"/> never changes: the recently used list keeps it.
/// </summary>
public sealed record AppCommand(string Id, string Title, string Category, Action Execute)
{
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public KeyboardShortcut? Shortcut { get; init; }
}

/// <summary>What only the shell's view can do, given to the command bar by <c>HomeView</c> (the search box, flyouts, the main window's Exit).</summary>
public sealed record ShellViewActions(Action GoToSearch, Action SwitchSite, Action ShowNotifications, Action WallDisplay, Action Exit)
{
    /// <summary>The practices that Switch Practice offers now (Q86); none while this computer has one practice.</summary>
    public Func<IReadOnlyList<ShellPractice>> OtherPractices { get; init; } = static () => [];
}

/// <summary>Another practice on this computer, and the step that asks and then changes to it.</summary>
public sealed record ShellPractice(string Id, string Name, Action Switch);

/// <summary>
/// The command bar's commands: every page of <see cref="SearchActions.Pages"/>, the sections of Settings and the shell's own actions.
/// Each runs the command the sidebar, the header or the account menu runs, so it checks access and asks about unsaved work the same
/// way. Only what the account can do now is listed.
/// </summary>
public static class AppCommands
{
    public const string PageCategory = "Page";
    public const string SettingsCategory = "Settings";
    public const string ActionCategory = "Action";
    public const string HelpCategory = "Help";
    public const string AccountCategory = "Account";

    /// <summary>Words that find every command that opens something ("go to settings", "show dosimetry").</summary>
    private const string OpenWords = "go to show";

    /// <summary>Other words people use for a page.</summary>
    private static readonly Dictionary<ApplicationPageNames, string> PageWords = new()
    {
        [ApplicationPageNames.Dashboard] = "home overview start",
        [ApplicationPageNames.Boards] = "tasks kanban planning schedule",
        [ApplicationPageNames.EquipmentManager] = "units sites inventory machines",
        [ApplicationPageNames.SiteWorkspace] = "hub visit testing",
        [ApplicationPageNames.QualityControl] = "quality control checks",
        [ApplicationPageNames.FollowUps] = "followups issues retests deficiencies",
        [ApplicationPageNames.HealthSystems] = "health systems",
        [ApplicationPageNames.ServiceAgreements] = "contracts quotes invoices money billing",
        [ApplicationPageNames.TestEquipment] = "instruments meters calibration",
        [ApplicationPageNames.Shielding] = "ncrp 147 barriers walls design",
        [ApplicationPageNames.Dosimetry] = "dose reports",
        [ApplicationPageNames.DicomViewer] = "images pacs mpr",
        [ApplicationPageNames.Resource] = "documents library reference models",
        [ApplicationPageNames.TestSuites] = "protocols test designer",
        [ApplicationPageNames.ReportTemplates] = "report designer layouts",
        [ApplicationPageNames.Simulation] = "simulation ct scanner phantoms",
        [ApplicationPageNames.SimPhysics] = "simulation",
        [ApplicationPageNames.SimMed] = "simulation medical patient resus scenario",
        [ApplicationPageNames.Cbt] = "courses training learning videos",
        [ApplicationPageNames.ClientDashboard] = "home overview start",
        [ApplicationPageNames.ClientReportViewer] = "reports",
        [ApplicationPageNames.DailyQc] = "quality control checks",
        [ApplicationPageNames.Messages] = "chat conversations inbox mail",
        [ApplicationPageNames.Compliance] = "credentials aprons badges training inspections",
        [ApplicationPageNames.Logbook] = "hours trainee",
        [ApplicationPageNames.Settings] = "preferences prefs options configuration",
        [ApplicationPageNames.Admin] = "accounts users backups data",
    };

    private static bool Staff(User user) => user is { CanUsePhysicistApplications: true, UserId: not null };

    /// <summary>The sections of Settings, with the rule that shows each (the same as the section list of <see cref="SettingsViewModel"/>).</summary>
    private static readonly (string Key, string Title, string Words, Func<User, bool> IsShown)[] SettingsSections =
    [
        (SettingsViewModel.ProfileSection, "Profile and signature", "name email phone certificate pfx pdf", static _ => true),
        (SettingsViewModel.PasswordSection, "Password", "change password sign in windows hello pin face fingerprint unlock", static _ => true),
        (SettingsViewModel.StartSection, "Start page", "startup record tabs taskbar quick capture key", Staff),
        (SettingsViewModel.NotificationsSection, "Notifications", "bell notices alerts", Staff),
        (SettingsViewModel.ShortcutsSection, "Keyboard shortcuts", "rebind keys hotkeys keybindings", static u => u.UserId is not null),
        (SettingsViewModel.SyncSection, "Multi-user Sync", "server connect", static u => !u.IsAdministrator),
        (SettingsViewModel.CalendarSection, "Calendar", "outlook google feed", static u => u.CanUsePhysicistApplications),
        (SettingsViewModel.AppearanceSection, "Appearance", "theme mode dark light colours colors style density", static _ => true),
        (SettingsViewModel.DisplaySection, "Text size and window", "scale zoom font full screen display", static _ => true),
        (SettingsViewModel.AccessibilitySection, "Accessibility", "motion focus targets", static _ => true),
        (SettingsViewModel.RegionSection, "Region", "date time format clock", static _ => true),
        (SettingsViewModel.DicomListenerSection, "DICOM Listener", "receive pacs port", static u => u.CanUsePhysicistApplications),
        (SettingsViewModel.HistorySection, "Change history", "recent changes", static u => u.UserId is not null),
        (SettingsViewModel.ExportsSection, "Exports", "files folder pdf csv", static _ => true),
        (SettingsViewModel.WritingSection, "Writing aids", "spell check dictionary snippets", static _ => true),
        (SettingsViewModel.AboutSection, "About Olympus", "version data folder", static _ => true),
    ];

    /// <summary>The commands <paramref name="user"/> can run now, pages first; none when nobody is signed in.</summary>
    /// <param name="home">The shell that runs them.</param>
    /// <param name="user">The signed-in account.</param>
    /// <param name="view">What the shell's view adds; null leaves those commands out.</param>
    public static List<AppCommand> For(HomeViewModel home, User? user, ShellViewActions? view)
    {
        ArgumentNullException.ThrowIfNull(home);
        var list = new List<AppCommand>();
        if (user is null) return list;
        AddPages(list, home, user);
        AddActions(list, home, user, view);
        AddSettings(list, home, user);
        AddHelpAndAccount(list, home, user, view);
        return list;
    }

    private static void Add(List<AppCommand> list, string id, string title, string category, Action execute, string words = "",
        KeyboardShortcut? shortcut = null, bool when = true)
    {
        if (when) list.Add(new AppCommand(id, title, category, execute) { Aliases = [words], Shortcut = shortcut });
    }

    private static void AddPages(List<AppCommand> list, HomeViewModel home, User user)
    {
        foreach (var page in SearchActions.Pages)
        {
            // A supervised trainee tests units in the Equipment Manager (D306); its sidebar lists the page too.
            var canOpen = page.CanOpen(user) || (page.Page == ApplicationPageNames.EquipmentManager && user.IsSupervisedTrainee);
            var shortcut = page.Page switch
            {
                ApplicationPageNames.Settings => KeyMap.OpenSettings,
                ApplicationPageNames.SiteWorkspace => KeyMap.OpenSiteWorkspace,
                _ => null
            };
            Add(list, "page." + page.Page, "Open " + page.Label, PageCategory, () => home.GoToPage(page.Page),
                $"{OpenWords} page {PageWords.GetValueOrDefault(page.Page)}", shortcut, canOpen);
        }
    }

    private static void AddActions(List<AppCommand> list, HomeViewModel home, User user, ShellViewActions? view)
    {
        var canEdit = ClientAccess.CanEdit(user);
        void Do(string id, string title, Action run, string words = "", KeyboardShortcut? key = null, bool when = true) =>
            Add(list, id, title, ActionCategory, run, words, key, when);

        Do("add-site", "Add Site", () => home.RunSearchAction(new SearchAction(SearchActionKind.AddSite)), "new create", when: canEdit);
        Do("new-task", "New task", () => home.RunSearchAction(new SearchAction(SearchActionKind.NewTask)), "add create boards", when: canEdit);
        Do("ask-data", "Ask your data…", () => AskDataViewModel.Open(home.Dialog), "question query sql count how many list records table",
            when: Models.Ask.AskData.MayAsk(user.AccessLevel));   // B5.29
        Do("quick-capture", "Quick capture", () => home.QuickCapture.OpenCommand.Execute(null), "new add task note message", KeyMap.QuickCapture,
            home.QuickCapture.CanCapture);
        Do("new-follow-up", "New follow-up", () => home.Take(new AppRequest(AppRequestKind.NewFollowUp)), "add create raise",
            when: canEdit && user.CanUsePhysicistApplications);
        Do("search", "Go to the search box", () => view?.GoToSearch(), "find global documents", KeyMap.Search, view is not null && !user.IsTrainee);
        Do("switch-site", "Switch site", () => view?.SwitchSite(), "recent pinned change", KeyMap.SwitchSite,
            view is not null && user.CanUsePhysicistApplications);
        Do("notifications", "Show notifications", () => view?.ShowNotifications(), "bell notices open alerts",
            when: view is not null && home.NotificationCentre.IsAvailable);
        Do("back", "Back", () => home.GoBackCommand.Execute(null), "go previous page", KeyMap.GoBack, home.GoBackCommand.CanExecute(null));
        Do("forward", "Forward", () => home.GoForwardCommand.Execute(null), "go next page", KeyMap.GoForward, home.GoForwardCommand.CanExecute(null));
        Do("pop-out", "Pop out this page", () => home.PopOutCommand.Execute(null), "new window monitor", KeyMap.PopOut, home.CanPopOut);
        // Record tabs (Q32), as the header's pin and the strip have them.
        Do("tab-keep", "Keep as Tab", () => home.RecordTabs.KeepCommand.Execute(null), "pin record site unit test", KeyMap.KeepAsTab,
            home.RecordTabs.KeepCommand.CanExecute(null));
        Do("tab-next", "Next record tab", () => home.RecordTabs.Step(1), "switch", KeyMap.NextTab, home.RecordTabs.HasTabs);
        Do("tab-previous", "Previous record tab", () => home.RecordTabs.Step(-1), "switch", KeyMap.PreviousTab, home.RecordTabs.HasTabs);
        Do("tab-close", "Close the record tab on screen", () => home.RecordTabs.CloseActive(), "unpin", KeyMap.CloseWindow, home.RecordTabs.Active is not null);
        Do("copy-link", "Copy link", () => home.CopyLinkCommand.Execute(null), "share record url", when: home.CanCopyLink);
        Do("timer-start", "Start the timer on this site", () => home.Timer.StartCommand.Execute(null), "time work clock", when: home.Timer.CanStart);
        Do("timer-stop", "Stop the timer and save the time", () => home.Timer.StopCommand.Execute(null), "work clock", when: home.Timer.IsRunning);
        Do("sync-now", "Sync Now", () => home.SyncStatus.SyncNowCommand.Execute(null), "server push pull",
            when: home.SyncStatus.IsVisible && home.SyncStatus.SyncNowCommand.CanExecute(null));

        var mode = ThemeService.NormalizeMode(UiScaleService.Settings.Theme);
        foreach (var other in ThemeService.Modes.Where(m => m != mode))
            Do("mode." + other, other == ThemeService.System ? "Mode: follow the system" : $"Mode: {other}", () => home.ChooseMode(other),
                "switch toggle change theme appearance");
        Do("wall-display", "Wall Display", () => view?.WallDisplay(), "full screen lock", when: view is not null);
    }

    private static void AddSettings(List<AppCommand> list, HomeViewModel home, User user)
    {
        foreach (var section in SettingsSections)
            Add(list, "settings." + section.Key, $"Open Settings › {section.Title}", SettingsCategory, () => home.OpenSettingsSection(section.Key),
                $"{OpenWords} preferences options {section.Words}", when: section.IsShown(user));
    }

    private static void AddHelpAndAccount(List<AppCommand> list, HomeViewModel home, User user, ShellViewActions? view)
    {
        Add(list, "user-guide", "Open the User Guide", HelpCategory, () => home.OpenUserGuideCommand.Execute(null), $"{OpenWords} help manual",
            KeyMap.UserGuide);
        Add(list, "shortcuts", "Show the Keyboard Shortcuts", HelpCategory, () => home.OpenKeyboardShortcutsCommand.Execute(null),
            "open help keys hotkeys", KeyMap.ShowShortcuts);
        Add(list, "report-problem", "Report a Problem…", HelpCategory, () => home.ReportProblemCommand.Execute(null), "help bug error support administrator");
        Add(list, "whats-new", "Open What's New", HelpCategory, () => home.OpenWhatsNewCommand.Execute(null), $"{OpenWords} help changes version",
            when: home.CanOpenWhatsNew);
        Add(list, "tour", "Take the Tour", HelpCategory, home.StartTour, "start again help first run introduction", when: TourViewModel.IsAvailableFor(user));
        Add(list, "check-updates", "Check for Updates", HelpCategory, home.CheckForUpdates, "new version update");
        Add(list, "restart-update", "Restart to update Olympus", HelpCategory, AppUpdates.RestartNow, "install new version now",
            when: AppUpdates.Current.State == AppUpdateState.Ready);
        foreach (var practice in view?.OtherPractices() ?? [])
            Add(list, "practice." + practice.Id, $"Switch Practice to {practice.Name}", AccountCategory, practice.Switch, "change other database");
        Add(list, "sign-out", "Sign out", AccountCategory, () => home.SignOut?.Invoke(), "log logout signout", KeyMap.SignOut);
        Add(list, "exit", "Exit Olympus…", AccountCategory, () => view?.Exit(), "quit close", KeyMap.Exit, view is not null);
    }
}
