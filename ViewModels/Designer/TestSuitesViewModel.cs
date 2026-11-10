using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Test Suites page (administrators only): the Suites tab (suite list, suite version list, the draft editor for the
/// selected draft suite version with its override layers on a sub-tab, and Publish) and the Releases tab. The open draft is
/// saved when the page is left (<see cref="Dispose"/>), when another suite version is selected, and when the app exits
/// (<see cref="FlushOpenDraft"/>), so there is no unsaved-changes prompt.
/// </summary>
public partial class TestSuitesViewModel : PageViewModel, IDisposable
{
    private static WeakReference<TestSuitesViewModel>? _openPage;

    private readonly SuiteManager _suiteManager;

    /// <summary>Hosts the confirmation and Publish dialogs.</summary>
    [ObservableProperty] private DialogManager _dialog;

    /// <summary>The suite list and suite version list.</summary>
    [ObservableProperty] private SuiteListViewModel _list;

    /// <summary>The Releases tab's content.</summary>
    [ObservableProperty] private ReleasesViewModel _releases;

    /// <summary>The editor of the selected draft suite version, or null when the selection is not a draft.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDraft))] private SuiteDraftViewModel? _draft;

    /// <summary>The override layer editor of the selected draft, or null.</summary>
    [ObservableProperty] private ScopeViewModel? _scope;

    /// <summary>Creates the page on the real managers.</summary>
    public TestSuitesViewModel() : this(new SuiteManager(), new ReleaseManager())
    {
    }

    /// <summary>Creates the page on the given managers.</summary>
    public TestSuitesViewModel(SuiteManager suites, ReleaseManager releases)
    {
        _suiteManager = suites;
        _dialog = new DialogManager();
        _dialog.Register<PublishSuiteView, PublishSuiteViewModel>();
        _list =new SuiteListViewModel(suites) { Confirm = ConfirmAsync };
        _releases = new ReleasesViewModel(releases, suites);
        _list.PropertyChanged += OnListChanged;
        _openPage = new WeakReference<TestSuitesViewModel>(this);
        LoadDraft();
    }

    /// <summary>True when a draft suite version is open in the editor.</summary>
    public bool HasDraft => Draft is not null;

    /// <summary>Saves the open draft, stops its autosave and lets go of the page; called when the user leaves the page.</summary>
    public void Dispose()
    {
        List.PropertyChanged -= OnListChanged;
        if (Draft is { } draft)
        {
            // There is no unsaved-changes prompt (the draft is not live), so a refused save must not be silent: keep a copy and say so.
            if (!draft.Flush()) ReportUnsavedEdits(draft, notify: true);
            draft.Stop();
        }
        if (_openPage is { } open && open.TryGetTarget(out var page) && ReferenceEquals(page, this)) _openPage = null;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Saves the draft that the Test Suites page has open, if any (the app calls it on exit, before the exit backup). Never throws;
    /// returns true when nothing was left unsaved.
    /// </summary>
    public static bool FlushOpenDraft()
    {
        if (_openPage is not { } open || !open.TryGetTarget(out var page) || page.Draft is not { } draft) return true;
        if (draft.Flush()) return true;
        page.ReportUnsavedEdits(draft, notify: false);
        return false;
    }

    /// <summary>
    /// What the user was told when edits could not be saved on leaving the page (or on exit): why, and where the copy of the draft
    /// was kept (a file in the Recovery folder that Import on the Suites tab reads). Null when nothing was lost.
    /// </summary>
    public string? LeaveNotice { get; private set; }

    /// <summary>
    /// The draft could not be saved while the page was being left: keeps a copy of the unsaved suite definition in the Recovery folder
    /// (the draft's own JSON; Import would refuse a half-finished draft, so it is not in the exchange format), logs it and, when
    /// <paramref name="notify"/>, raises a notice for the main window. Leaving is never blocked (spec §8.5: no navigation veto).
    /// </summary>
    private void ReportUnsavedEdits(SuiteDraftViewModel draft, bool notify)
    {
        string? path = null;
        Attempt(() => path = WriteRecoveryCopy(draft), "The unsaved edits could not be kept.");
        var why = string.IsNullOrWhiteSpace(draft.SaveError) ? "the save was refused" : draft.SaveError.TrimEnd('.');
        LeaveNotice = path is null
            ? $"Your edits to the draft could not be saved ({why}) and no copy could be kept."
            : $"Your edits to the draft could not be saved ({why}). A copy of the draft was kept in {path}.";
        LogService.Warn(LeaveNotice);
        if (notify) UserNotices.Warn("Test Suites", LeaveNotice);
    }

    private string WriteRecoveryCopy(SuiteDraftViewModel draft)
    {
        var folder = Path.Combine(GlobalConfig.appFolder, "Recovery");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"suite-draft-{draft.VersionId}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.json");
        File.WriteAllText(file, draft.Definition.ToJson());
        return file;
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedVersion)) LoadDraft();
    }

    private void LoadDraft()
    {
        if (Draft is { } gone && List.SelectedVersion?.Version.Id != gone.VersionId && !IsOpenDraft(gone.VersionId))
        {
            // The draft was deleted (Delete Draft, New Draft From... over it) or is no longer a draft: its edits have nowhere to go.
            CloseDraft();
        }
        if (Draft is { } open && List.SelectedVersion?.Version.Id != open.VersionId && !open.Flush())
        {
            // The save was refused: keep the open draft (its SaveError says why) and put the selection back.
            var back = List.Versions.FirstOrDefault(v => v.Version.Id == open.VersionId);
            if (back is not null)
            {
                List.PropertyChanged -= OnListChanged;
                List.SelectedVersion = back;
                List.PropertyChanged += OnListChanged;
            }
            return;
        }
        if (List.SelectedVersion is not { State: SuiteStates.Draft } row)
        {
            CloseDraft();
            return;
        }
        if (Draft?.VersionId == row.Version.Id) return;
        var definition = SuiteDefinition.FromJson(row.Version.Definition);
        var basedOn = _suiteManager.GetVersion(row.Version.BasedOnVersionId) is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = _suiteManager.GetVersions(row.Version.SuiteId).Where(v => v.State != SuiteStates.Draft)
            .Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var draft = new SuiteDraftViewModel(_suiteManager, row.Version.Id, definition, basedOn, history);
        draft.DefinitionReplaced += (_, _) =>
        {
            if (ReferenceEquals(Draft, draft)) Scope = NewScope(draft);
        };
        Draft?.Stop();
        Draft = draft;
        Scope = NewScope(draft);
    }

    /// <summary>True when the suite version still exists and is a draft (a database error counts as still open, so the save is attempted and reports it).</summary>
    private bool IsOpenDraft(int versionId)
    {
        try
        {
            return _suiteManager.GetVersion(versionId) is { State: SuiteStates.Draft };
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Olympus_2.Services.LogService.Warn("Could not check whether the open draft still exists.", e);
            return true;
        }
    }

    /// <summary>The override layer editor on the draft's current definition (an edit in it counts as a structure edit for Undo).</summary>
    private static ScopeViewModel NewScope(SuiteDraftViewModel draft) => new(draft.Definition, () => draft.MarkEdited(null));

    /// <summary>Stops the open draft's autosave and clears the draft and its layer editor.</summary>
    private void CloseDraft()
    {
        Draft?.Stop();
        Draft = null;
        Scope = null;
    }

    /// <summary>Asks a yes/no question in a dialog; true when the user chose Yes.</summary>
    private Task<bool> ConfirmAsync(string text)
    {
        var done = new TaskCompletionSource<bool>();
        Dialog.CreateDialog("Test Suites", text)
            .WithPrimaryButton("Yes", () =>
            {
                Dialog.Close(true);
                done.TrySetResult(true);
            })
            .WithCancelButton("No", () =>
            {
                Dialog.Close(false);
                done.TrySetResult(false);
            })
            .Show();
        return done.Task;
    }

    /// <summary>Publish: saves the open draft and opens the Publish dialog; afterwards both tabs reload.</summary>
    [RelayCommand]
    private void Publish()
    {
        if (Draft is not { } draft) return;
        if (!draft.Flush()) return;
        PublishSuiteViewModel dialog;
        try
        {
            dialog = new PublishSuiteViewModel(Dialog, draft.VersionId, _suiteManager);
        }
        catch (SuiteLifecycleException e)
        {
            List.Message = e.Message;
            return;
        }
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithSuccessCallback(_ =>
            {
                List.Message = $"Published as version {dialog.PublishedVersionNumber}.";
                CloseDraft();
                List.Reload();
                Releases.Refresh();
            })
            .Show();
    }
}
