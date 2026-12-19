using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2;

public partial class App : Application
{
    public override void Initialize()
    {
        // Accessible names from tooltips, ShadUI labels and placeholders; before any XAML loads, and in headless tests too.
        Services.AccessibleNames.Register();
        AvaloniaXamlLoader.Load(this);
        // The Style's material tokens (Styles/Controls.axaml paints with them): before any view loads, in headless tests too.
        Services.UiStyleService.Install(this);
        // Colour coding (item 9): the section, page and modality hues, and the sidebar items' page scopes.
        Services.ColourCodingService.Install(this);
        Controls.ColourCoding.Install();
    }

    /// <summary>
    /// The app's services and its page factory. Pages that are <see cref="IDisposable"/> (Administration, Test Suites, Report
    /// Templates, Settings, DICOM Viewer, Simulation) are created with <c>new</c>, not resolved: the container keeps every
    /// disposable transient it creates until the container itself is disposed (process exit), so a page resolved from it would
    /// outlive its visit. The shell disposes them when it leaves them (<see cref="HomeViewModel"/>).
    /// </summary>
    internal static ServiceProvider BuildServices()
    {
        var collection = new ServiceCollection();
        collection.AddSingleton<MainViewModel>();
        collection.AddSingleton<HomeViewModel>();
        collection.AddTransient<LoginViewModel>();
        collection.AddTransient<UnlockDatabaseViewModel>();
        collection.AddTransient<MissingDatabaseViewModel>();
        collection.AddTransient<InterruptedJoinViewModel>();
        collection.AddTransient<EquipmentManagerViewModel>();
        collection.AddTransient<DashboardViewModel>();
        collection.AddSingleton<DialogManager>();
        collection.AddSingleton<ResourceViewModel>();
        collection.AddTransient<ShieldingViewModel>();
        collection.AddTransient<ClientReportViewerViewModel>();
        collection.AddTransient<ClientDashboardViewModel>();
        collection.AddTransient<TestEquipmentViewModel>();
        collection.AddTransient<QualityControlViewModel>();
        collection.AddTransient<DailyQcViewModel>();
        collection.AddTransient<ViewModels.Messages.MessagesViewModel>();
        collection.AddTransient<ViewModels.Compliance.ComplianceViewModel>();
        collection.AddTransient<ViewModels.Compliance.LogbookViewModel>();
        collection.AddTransient<DosimetryViewModel>();
        collection.AddTransient<FollowUpsViewModel>();
        collection.AddTransient<HealthSystemsViewModel>();
        collection.AddTransient<ViewModels.Money.AgreementsViewModel>();
        collection.AddTransient<SiteWorkspaceViewModel>();
        collection.AddTransient<Olympus_2.ViewModels.Boards.BoardsViewModel>();

        collection.AddSingleton<Func<ApplicationPageNames, PageViewModel>>(x => names => names switch
        {
            ApplicationPageNames.Login => x.GetRequiredService<LoginViewModel>(),
            ApplicationPageNames.UnlockDatabase => Services.DatabaseEncryption.IsMissing
                ? x.GetRequiredService<MissingDatabaseViewModel>()
                : Services.DatabaseEncryption.InterruptedJoin is not null ? x.GetRequiredService<InterruptedJoinViewModel>()
                : x.GetRequiredService<UnlockDatabaseViewModel>(),
            ApplicationPageNames.Home => x.GetRequiredService<HomeViewModel>(),
            ApplicationPageNames.Dashboard => x.GetRequiredService<DashboardViewModel>(),
            ApplicationPageNames.EquipmentManager => x.GetRequiredService<EquipmentManagerViewModel>(),
            ApplicationPageNames.Resource => x.GetRequiredService<ResourceViewModel>(),
            ApplicationPageNames.Shielding => x.GetRequiredService<ShieldingViewModel>(),
            ApplicationPageNames.Admin => new AdminViewModel(),
            ApplicationPageNames.TestSuites => new TestSuitesViewModel(),
            ApplicationPageNames.Settings => new SettingsViewModel(),
            ApplicationPageNames.ClientReportViewer => x.GetRequiredService<ClientReportViewerViewModel>(),
            ApplicationPageNames.TestEquipment => x.GetRequiredService<TestEquipmentViewModel>(),
            ApplicationPageNames.QualityControl => x.GetRequiredService<QualityControlViewModel>(),
            ApplicationPageNames.DailyQc => x.GetRequiredService<DailyQcViewModel>(),
            ApplicationPageNames.Messages => x.GetRequiredService<ViewModels.Messages.MessagesViewModel>(),
            ApplicationPageNames.Compliance => x.GetRequiredService<ViewModels.Compliance.ComplianceViewModel>(),
            ApplicationPageNames.Logbook => x.GetRequiredService<ViewModels.Compliance.LogbookViewModel>(),
            ApplicationPageNames.Dosimetry => x.GetRequiredService<DosimetryViewModel>(),
            ApplicationPageNames.FollowUps => x.GetRequiredService<FollowUpsViewModel>(),
            ApplicationPageNames.HealthSystems => x.GetRequiredService<HealthSystemsViewModel>(),
            ApplicationPageNames.ServiceAgreements => x.GetRequiredService<ViewModels.Money.AgreementsViewModel>(),
            ApplicationPageNames.DicomViewer => new DicomViewerViewModel().WithSharedListener(),
            ApplicationPageNames.ReportTemplates => new ReportTemplatesViewModel(),
            ApplicationPageNames.Boards => x.GetRequiredService<Olympus_2.ViewModels.Boards.BoardsViewModel>(),
            ApplicationPageNames.Simulation => new Olympus_2.ViewModels.Simulation.SimulationViewModel(),
            ApplicationPageNames.SimMed => new SimMedViewModel(),
            ApplicationPageNames.Cbt => new CbtViewModel(),
            ApplicationPageNames.SimPhysics => new SimPhysicsViewModel(),
            ApplicationPageNames.SiteWorkspace => x.GetRequiredService<SiteWorkspaceViewModel>(),
            ApplicationPageNames.ClientDashboard => x.GetRequiredService<ClientDashboardViewModel>(),
            _ => throw new InvalidOperationException()
        });
        collection.AddSingleton<PageFactory>();
        return collection.BuildServiceProvider();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Q86: Olympus is not sure which practice was open. It asks before anything reads or writes a practice's folder, stores the
        // answer and starts again.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime asking && Services.Practices.Question is not null)
        {
            asking.MainWindow = new PracticeQuestionWindow { DataContext = new PracticeQuestionViewModel(() => asking.Shutdown()) };
            asking.Exit += (_, _) =>
            {
                Services.AppInstance.Current?.BeginClosing();
                Services.AppStart.StartAgain(updateStartsIt: false);
            };
            base.OnFrameworkInitializationCompleted();
            return;
        }

        // The launch update (Zack, 2026-12-13): a newer version on the update feed installs before anything else starts, and
        // Olympus starts again as that version with no clicks. The check waits at most 3 s; nothing on a dev build.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Services.LogService.Start();
            Services.CrashHandler.Install();
            if (Services.AppUpdates.CheckAtLaunch() is { } offer)
            {
                var window = new AppUpdateWindow(Services.AppUpdates.Backend, offer, () =>
                {
                    // Not installed (skipped, failed or too slow): Olympus starts as it is.
                    StartOlympus();
                    desktop.MainWindow?.Show();
                }) { BeforeApply = Services.AppUpdates.KeepSnapshot, BeforeDownload = Services.AppUpdates.KeepPackage };
                desktop.MainWindow = window;
                window.Opened += (_, _) => _ = window.RunAsync();
                base.OnFrameworkInitializationCompleted();
                return;
            }
        }

        StartOlympus();
        base.OnFrameworkInitializationCompleted();
    }

    private void StartOlympus()
    {
        var serviceProvider = BuildServices();
        // Q18: drag-out copies left by an earlier run (best effort, off the UI thread).
        System.Threading.Tasks.Task.Run(() => Services.DragOutFiles.Purge(TimeSpan.FromDays(1)));
        // B3.29: pasted images and redacted or renamed attachment copies left by an earlier run.
        System.Threading.Tasks.Task.Run(() => Services.PastedImage.Purge(TimeSpan.FromDays(1)));
        // Q87: reports and email drafts left by an earlier run, before anything can write a new one.
        Services.TempReportFile.Purge();

        // The desktop app logs to the data folder's Logs folder and catches unhandled errors (the headless
        // test runner has no desktop lifetime, so tests keep their own console and see errors directly).
        var desktopLifetime = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        Loader.RunHeavyInline = desktopLifetime is null; // the app checks sign-in passwords on the pool; headless tests inline
        if (desktopLifetime is not null)
        {
            Services.LogService.Start();
            Services.CrashHandler.Install();
            // Drafts in the test designer autosave on the UI thread's dispatcher (tests leave this null: no autosave).
            SuiteDraftViewModel.TimerFactory = () => new Controls.DispatcherDraftTimer();
            // The test designer validates the suite 300 ms after the last edit, not on every keystroke (D129).
            SuiteDraftViewModel.ValidationTimerFactory = () => new Controls.DispatcherDraftTimer();
            // ...and works out the sample result chips of the outline at the same pause (redesign C1).
            SuiteDraftViewModel.SampleResultsEnabled = true;
            TemplateDraftViewModel.TimerFactory = () => new Controls.DispatcherDraftTimer();
            // The testing dialog autosaves what is entered to a file every few seconds (test autosave; tests leave this null).
            TestSessionEditorViewModel.AutosaveTimerFactory = () => new Controls.DispatcherDraftTimer();
            TestSessionEditorViewModel.ReportPreviewTimerFactory = () => new Controls.DispatcherDraftTimer();
            // A filter bar's search applies 200 ms after the last keystroke (FND-04; tests leave this null: at once).
            FilterBarState.TimerFactory = () => new Controls.DispatcherDraftTimer();
            // The Site Workspace's tree filter waits 200 ms after typing and a tree selection 150 ms before reading (SWS-07/08).
            SiteWorkspaceViewModel.TimerFactory = () => new Controls.DispatcherDraftTimer();
        }

        Services.LogService.Info($"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        Services.LogService.Info($"Data folder: {GlobalConfig.appFolder}");
        Services.LogService.Info($"Database: {GlobalConfig.currentDBPath}");

        // The device key comes first (D148): it opens the database, and a plain database is encrypted here once. The test
        // run sets its key before the app starts. Without a key that opens the database the app shows the unlock page
        // and the schema step waits for the recovery key.
        var locked = false;
        using (Services.LogService.Time("Start-up: encryption"))
        {
            // The data folder must exist before SQLite can create the database file
            // (it does not exist yet on a fresh macOS/Linux install).
            try
            {
                GlobalConfig.EnsureFolders();
            }
            catch (Exception e)
            {
                Services.LogService.Error("Could not make the data folders", e);
            }

            // A roll back of an app update (B3.13) finishes here, before the database opens: its snapshot may replace the file.
            if (!Services.ReleaseSmoke.IsRunning) Services.AppUpdates.FinishRollBack();

            // Prepare fails closed by itself: without a key that opens the database, or with a database that is gone, it is locked.
            if (GlobalConfig.databaseKey is null)
                locked = Services.DatabaseEncryption.Prepare(DeviceSecrets.ForThisComputer(GlobalConfig.appFolder), DateTime.Now)
                         != Services.DatabaseLockState.Ready;
        }

        void OpenDatabase()
        {
        using (Services.LogService.Time("Start-up: schema"))
        try
        {
            // A database with test sessions is backed up before the test-suite upgrade changes its schema; when
            // that backup fails the upgrade is postponed and the next start tries again.
            var includeSuites = Models.Testing.Suites.SuiteSeeder.PrepareStartup(desktopLifetime is not null, DateTime.Now);

            // Creates missing tables and upgrades older databases; safe to run every time, and also
            // repairs an empty/zero-byte file. Its last step creates the test suites.
            var administrator = Services.DatabaseEncryption.NewAdministratorPasswordHash() ?? Services.Practices.NewAdministratorPasswordHash();
            DatabaseSchema.EnsureCreated(includeSuites, administrator);
            Services.DatabaseEncryption.ForgetNewAdministratorPassword();
            if (administrator is not null) Services.Practices.ForgetNewAdministratorPassword();
            Services.DatabaseEncryption.MarkUsed();

            // The orphan sweep of test suite pictures runs after the schema step, on the thread pool, so it never delays the first frame.
            // Only in the desktop app: a headless test run shares one test database with its tests, and a background read would race them.
            // And only when the suite tables exist (the upgrade may have been postponed): without them every picture would look unused.
            if (desktopLifetime is not null && includeSuites)
            _ = Task.Run(() =>
            {
                try
                {
                    Models.Testing.Suites.SuiteImageSweep.SweepImages(
                        new Services.ContentImageStore("TestSuites/images"), DateTime.UtcNow);
                }
                catch (Exception e)
                {
                    Services.LogService.Error("Test suite image sweep did not run", e);
                }
            });

            // A simulated study left Running by an Olympus that closed mid-run becomes Interrupted (one UPDATE, before any job exists).
            if (desktopLifetime is not null)
            {
                try { Services.Simulation.SimulationJobs.RecoverAtStartup(); }
                catch (Exception e) { Services.LogService.Error("Simulation start-up recovery did not run", e); }
            }

            // Image saves interrupted between registering and moving are finished first (A15-22), then the simulation
            // cache's staging folder is swept. Synchronous, before the sign-in window shows: it is quick, and no save or
            // job can start while it runs.
            if (desktopLifetime is not null)
                Services.StartupTasks.RecoverFiles();

            // This computer's simulation cache quota and stage-cache cap (Settings › Simulation), read once before any job.
            Services.Simulation.SimulationStorageSettings.LoadAndApply();
        }
        catch (Exception e)
        {
            Services.LogService.Error("Could not initialise local storage", e);
        }
        }

        if (!locked) OpenDatabase();
        else
            Services.DatabaseEncryption.Unlocked += (_, _) =>
            {
                // Before the main view model's handler (subscribed later, with the window) shows the sign-in page.
                OpenDatabase();
                if (desktopLifetime is not null) StartBackgroundWork();
            };

        if (desktopLifetime is not null)
        {
            // The scheduled backup runs after the first frame (StartupTasks.RunDeferred, below); another is made on
            // exit if the database changed since.
            desktopLifetime.Exit += (_, _) =>
            {
                // A start from now on waits for the end of this process instead of passing its request on (Q86).
                Services.AppInstance.Current?.BeginClosing();
                // Simulation jobs stop first (Exit already asked about a running one), so no job writes during the exit backup.
                Services.Simulation.SimulationJobs.CancelAllAndWait();
                Services.SyncAttachmentHasher.Stop();
                // No scanner can send images while Olympus closes; the port is freed.
                Services.Dicom.DicomListener.Shared.Stop();
                // The last changes go to the sync service before the exit backup (at most 30 s; idle until sync is set up, D167).
                // Deletes waiting for their Undo time run first, so their tombstones go with the last push.
                Services.PendingDeletes.Current.FlushAll();
                Services.Sync.AppSync.StopForExit();
                // The open test designer saves first, so the exit backup holds the latest draft.
                try { TestSuitesViewModel.FlushOpenDraft(); ReportTemplatesViewModel.FlushOpenDraft(); }
                catch (Exception e) { Services.LogService.Error("Could not save the open draft on exit", e); }
                Services.StartupTasks.RunOnExit(DateTime.Now);
                // Q18: copies dragged out today stay (Outlook may still read them); older ones go.
                Services.DragOutFiles.Purge(TimeSpan.FromDays(1));
                Services.TempReportFile.Purge(Services.TempReportFile.StillRead);   // the start removes the rest
                // Last: a downloaded app update installs once this process has ended (D340); after Restart Now Olympus starts again.
                // A switch of practice starts Olympus again the same way, or here when there is no update (Q86).
                Services.AppStart.StartAgain(updateStartsIt: !Services.ReleaseSmoke.IsRunning && Services.AppUpdates.Current.ApplyOnExit());
            };
        }

        using (Services.LogService.Time("Start-up: test protocols"))
        try
        {
            // Writes the default test protocol files (TestProtocols/*.json) that are missing or outdated.
            Models.Testing.TestProtocolService.EnsureFiles();
        }
        catch (Exception e)
        {
            Services.LogService.Error("Could not prepare the test protocols", e);
        }

        // Saved colour theme (Settings › Appearance); the XAML default is dark.
        using (Services.LogService.Time("Start-up: theme"))
        {
            Services.UiDensityService.Apply(Services.UiScaleService.Settings.Density);
            // Style first: the theme is then built once, with the style's materials in it.
            Services.UiStyleService.Apply(Services.UiScaleService.Settings.Style);
            Services.ThemeService.Apply(Services.UiScaleService.Settings.Theme, Services.UiScaleService.Settings.Colours);
            // Accessibility after Density: its larger targets win over the density's sizes (SET.07). Region before the window (SET.01).
            Services.AccessibilityService.Apply(Services.UiScaleService.Settings.Accessibility);
            // Field mode (SET.18): larger targets and the Flat style while on; the chosen style is kept
            if (Services.UiScaleService.Settings.FieldMode is { On: true } fieldMode) Services.FieldMode.Apply(fieldMode);
            Services.RegionService.Apply(Services.UiScaleService.Settings.Region);
        }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            using (Services.LogService.Time("Start-up: window"))
            {
                var window = new MainWindow();
                desktop.MainWindow = window;
                // Q85: before the view model, which tells it who is signed in. Only here, so no test can reach the taskbar or a key.
                // Not in the release smoke test (B3.14): it must not touch the real install's taskbar list or Windows Hello.
                if (OperatingSystem.IsWindows() && !Services.ReleaseSmoke.IsRunning)
                {
                    Services.DesktopShortcuts.Current = Services.WindowsDesktopShortcuts.For(window);
                    Services.DesktopShortcuts.Current.Start();
                }
                window.DataContext = serviceProvider.GetRequiredService<MainViewModel>();
                window.TakeRequests(Services.AppInstance.Current);
                // Q33: only here, so nothing else (a test, macOS) can reach Windows Hello
                if (OperatingSystem.IsWindowsVersionAtLeast(10) && !Services.ReleaseSmoke.IsRunning)
                    Services.HelloUnlock.Current = Services.HelloUnlock.For(new Services.WindowsHello(() => window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero));
            }

            // The release smoke test (B3.14) opens every page and exits: no background work, no update checks.
            if (Services.ReleaseSmoke.IsRunning)
            {
                var smokeWindow = desktop.MainWindow!;
                var main = (MainViewModel)smokeWindow.DataContext!;
                smokeWindow.Opened += (_, _) => Dispatcher.UIThread.Post(() => _ = Services.ReleaseSmoke.RunAsync(smokeWindow, main, desktop));
                return;
            }

            // A locked database starts them when it is unlocked (above).
            if (!locked) StartBackgroundWork();
            // In-app updates (D340): checks the update feed 30 s after start, then every 4 hours; nothing on a dev build.
            Dispatcher.UIThread.Post(Services.AppUpdates.Start, DispatcherPriority.Background);
        }
    }

    private static void StartBackgroundWork()
    {
        // The integrity check and the scheduled backup grow with the database: run them on the thread pool once
        // the window is up.
        Dispatcher.UIThread.Post(() => Task.Run(() => Services.StartupTasks.RunDeferred(DateTime.Now)), DispatcherPriority.Background);
        // The sync file registry (D146) is kept current in the background: a pass now and every 10 minutes.
        Dispatcher.UIThread.Post(() => Services.SyncAttachmentHasher.Start(TimeSpan.FromMinutes(10)), DispatcherPriority.Background);
        // The text of attached PDFs for the search box (Documents group): new and changed files are read in the background.
        Dispatcher.UIThread.Post(() => _ = Services.DocumentIndex.RefreshInBackground(), DispatcherPriority.Background);
        // The sync schedule (D167): a restore waits for a sync run to stop before it replaces the database.
        Services.BackupService.DatabaseRestoring += (_, _) => Services.Sync.AppSync.CancelRun();
        // Runs only while a server address is saved and the signed-in account holds a token here (3b).
        Services.Sync.AppSyncSetup.Install();
        Dispatcher.UIThread.Post(Services.Sync.AppSync.Start, DispatcherPriority.Background);
        // The DICOM listener (DCM.19) binds its port only when Settings › DICOM Listener turns it on; off by default.
        Dispatcher.UIThread.Post(() => Task.Run(Services.Dicom.DicomListener.StartAtStartup), DispatcherPriority.Background);
    }
}