using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Test Suites page (administrators only): the Suites tab (suite list, suite version list, the draft editor for the
/// selected draft suite version with its override layers on a sub-tab, and Publish) and the Releases tab.
/// </summary>
public partial class TestSuitesViewModel : PageViewModel
{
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
        _list = new SuiteListViewModel(suites) { Confirm = ConfirmAsync };
        _releases = new ReleasesViewModel(releases, suites);
        _list.PropertyChanged += OnListChanged;
        LoadDraft();
    }

    /// <summary>True when a draft suite version is open in the editor.</summary>
    public bool HasDraft => Draft is not null;

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SuiteListViewModel.SelectedVersion)) LoadDraft();
    }

    private void LoadDraft()
    {
        if (Draft is { IsDirty: true } open && open.SaveCommand.CanExecute(null) && List.SelectedVersion?.Version.Id != open.VersionId)
        {
            open.SaveCommand.Execute(null);
            if (open.IsDirty)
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
        }
        if (List.SelectedVersion is not { State: SuiteStates.Draft } row)
        {
            Draft = null;
            Scope = null;
            return;
        }
        if (Draft?.VersionId == row.Version.Id) return;
        var definition = SuiteDefinition.FromJson(row.Version.Definition);
        var basedOn = _suiteManager.GetVersion(row.Version.BasedOnVersionId) is { } b ? SuiteDefinition.FromJson(b.Definition) : null;
        var history = _suiteManager.GetVersions(row.Version.SuiteId).Where(v => v.State != SuiteStates.Draft)
            .Select(v => SuiteDefinition.FromJson(v.Definition)).ToList();
        var draft = new SuiteDraftViewModel(_suiteManager, row.Version.Id, definition, basedOn, history);
        Draft = draft;
        Scope = new ScopeViewModel(draft.Definition, draft.MarkChanged);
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
        if (draft.IsDirty)
        {
            draft.SaveCommand.Execute(null);
            if (draft.IsDirty) return;
        }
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
                Draft = null;
                Scope = null;
                List.Reload();
                Releases.Refresh();
            })
            .Show();
    }
}
