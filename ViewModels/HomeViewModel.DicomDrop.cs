using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Drop a DICOM folder anywhere: files or folders dropped on the main window (outside the DICOM Viewer's own drop targets) are
/// read on the thread pool, shown in *Import DICOM* with the unit each series most likely comes from, saved to that unit through
/// *Save to unit* (so the wrong-unit check still asks) and, when a test was chosen, linked to it and opened.
/// </summary>
public partial class HomeViewModel
{
    public const string ImportTitle = "Import DICOM";
    public const string ImportNotAllowedMessage = "Only administrators and physicists can import DICOM images.";
    public const string NoImagesMessage = "No DICOM images found.";

    private DialogManager? _dialog;
    private Func<IReadOnlyList<string>, Task>? _importDicom;
    private bool _importing, _isClosingDialogs;
    private TaskCompletionSource<bool>? _shellDialogDone;

    /// <summary>Dialogs the shell opens over every page (*Import DICOM* and the *Save to unit* dialogs that follow it).</summary>
    public DialogManager Dialog => _dialog ??= NewShellDialog();

    private static DialogManager NewShellDialog()
    {
        var dialog = new DialogManager();
        dialog.Register<ImportDicomView, ImportDicomViewModel>();
        dialog.Register<SaveSeriesView, SaveSeriesViewModel>();
        dialog.Register<DocumentViewerView, DocumentViewerViewModel>();
        dialog.Register<UserGuideView, UserGuideViewModel>();
        dialog.Register<KeyboardShortcutsView, KeyboardShortcutsViewModel>();
        dialog.Register<ReportProblemView, ReportProblemViewModel>();
        dialog.Register<AskDataView, AskDataViewModel>();   // B5.29
        return dialog;
    }

    /// <summary>Who may import dropped DICOM images: administrators and physicists (Save to unit is theirs).</summary>
    public static bool CanImportDicom => CanOpenPhysicistApplications && ClientAccess.CanEdit(GlobalConfig.currentUser);

    /// <summary>What a drop on the shell runs with the dropped paths (<see cref="ImportDicomAsync"/>); tests replace it.</summary>
    public Func<IReadOnlyList<string>, Task> ImportDicom
    {
        get => _importDicom ?? ImportDicomAsync;
        set => _importDicom = value;
    }

    /// <summary>
    /// Files or folders dropped on the shell: imported for administrators and physicists, a short notice for other accounts.
    /// </summary>
    internal Task DropFiles(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return Task.CompletedTask;
        if (!CanImportDicom)
        {
            UserNotices.Warn(ImportTitle, ImportNotAllowedMessage);
            return Task.CompletedTask;
        }
        return ImportDicom(paths);
    }

    /// <summary>Reads the headers off the UI thread, then runs *Import DICOM*; a drop while one is open is ignored.</summary>
    private async Task ImportDicomAsync(IReadOnlyList<string> paths)
    {
        if (_importing) return;
        _importing = true;
        try
        {
            SeriesScanResult? scan = null;
            if (await AttemptAsync(async () => scan = await DicomSeriesLoader.ScanAsync(paths, null, CancellationToken.None),
                    "Could not read the dropped files.") is { } failed)
            {
                UserNotices.Warn(ImportTitle, failed);
                return;
            }
            if (scan is null) return;
            try { await ImportScannedAsync(scan); }
            finally
            {
                foreach (var folder in scan.TempFolders) Cleanup.TryDeleteFolder(folder);
            }
        }
        finally { _importing = false; }
    }

    private async Task ImportScannedAsync(SeriesScanResult scan)
    {
        // A simulated series is never saved as a real image series of a unit.
        var (allowed, refused) = SimulatedSeriesGuard.Partition(scan.Series);
        if (refused > 0) UserNotices.Warn(ImportTitle, ImportedSeries.SimulatedSaveRefusal);
        if (allowed.Count == 0)
        {
            if (refused == 0)
                UserNotices.Warn(ImportTitle, scan.Skipped.Count == 0 ? NoImagesMessage : $"{NoImagesMessage} ({scan.Skipped.Count.Plural("file")} skipped.)");
            return;
        }

        var chooser = ImportDicomViewModel.Create(Dialog, allowed);
        if (!await ShowShellDialogAsync(chooser)) return;

        var user = GlobalConfig.currentUser?.UserId;
        var saved = 0;
        (int Site, int Unit, int Session)? open = null;
        foreach (var group in chooser.Result)
        {
            var (count, sessionId) = await SaveGroupAsync(group);
            if (GlobalConfig.currentUser?.UserId != user) return;   // signed out meanwhile
            saved += count;
            if (count > 0 && open is null && sessionId is { } session && group.Unit is { id: { } unitId, SiteID: { } siteId })
                open = (siteId, unitId, session);
        }
        if (saved > 0) UserNotices.Info(ImportTitle, $"Saved {saved.Plural("image series", "image series")}.");
        if (open is { } test) OpenTestSession(test.Site, test.Unit, test.Session);
    }

    /// <summary>
    /// Saves one unit's series through *Save to unit* (unit locked; with a test, the test session and kind too, as the testing
    /// dialog's *Add image series…* does). A new test is saved as a draft first and removed again when nothing was saved to it.
    /// </summary>
    private async Task<(int Saved, int? SessionId)> SaveGroupAsync(ImportDicomGroup group)
    {
        if (group.Unit.id is not { } unitId) return (0, null);
        int? sessionId = group.Test.Kind == ImportTestKind.Draft ? group.Test.SessionId : null;
        var created = false;
        if (group.Test.Kind == ImportTestKind.NewTest)
        {
            sessionId = NewDraftTest(group.Unit);
            created = sessionId is not null;
        }

        var editor = new SaveSeriesViewModel(Dialog, group.Series,
            new SaveSeriesContext(unitId, sessionId, sessionId is null ? null : SeriesKinds.Test));
        await ShowShellDialogAsync(editor);
        var count = editor.Result.Count;
        if (created && count == 0 && Attempt(() => TestManager.DeleteSession(sessionId!.Value), "Could not remove the empty test.") is { } failed)
            UserNotices.Warn(ImportTitle, failed);
        return (count, sessionId);
    }

    /// <summary>A new test session of the unit saved as a draft (as New Test, then Save Draft); null with a notice when it can't be.</summary>
    private int? NewDraftTest(Units unit)
    {
        var resolved = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit);
        if (resolved.Assignment is not { } assignment)
        {
            UserNotices.Warn(ImportTitle, resolved.DisabledReason ?? "This unit can't be tested yet; the images are saved to the unit only.");
            return null;
        }
        var unitType = Modalities.Normalize(unit.Modality) ?? unit.Modality ?? string.Empty;
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, unitType, TestSession.TestTypes[0], DateTime.Today,
            GlobalConfig.currentUser?.DisplayName, assignment);
        if (Attempt(() => TestManager.SaveSession(session), "Could not start the test.") is { } failed)
        {
            UserNotices.Warn(ImportTitle, failed);
            return null;
        }
        return session.Id;
    }

    /// <summary>Shows a dialog over the shell; true when it closed with success.</summary>
    private Task<bool> ShowShellDialogAsync<T>(T viewModel) where T : class
    {
        if (_isClosingDialogs) return Task.FromResult(false);
        var done = _shellDialogDone = new TaskCompletionSource<bool>();
        Dialog.CreateDialog(viewModel)
            .WithSuccessCallback(_ => done.TrySetResult(true))
            .WithCancelCallback(() => done.TrySetResult(false))
            .Show();
        return done.Task;
    }
}
