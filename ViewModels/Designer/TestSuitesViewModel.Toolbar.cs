using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Test Suites page: the suite toolbar (when it shows, and its actions that change the selected test).</summary>
public partial class TestSuitesViewModel
{
    /// <summary>
    /// True while a screen of the open draft is shown (not Publish, which has its own header, nor a library test): the suite toolbar
    /// (way back to the suites, draft chip, problems, Save Draft, Publish, Add Test and the other draft actions) takes the breadcrumb's place.
    /// </summary>
    public bool ShowsSuiteToolbar =>
        Draft is not null && NeedsDraft(Screen) && Screen != SuiteScreen.Publish && !IsLibraryEdit && (IsSuitesTab || IsEditTestScreen);

    /// <summary>
    /// The toolbar's Preview switch: the physicist's preview of the selected test pushes in beside the editor on Tests and Outline.
    /// View state only, kept while the page is open.
    /// </summary>
    [ObservableProperty] private bool _isPreviewPaneOpen;

    /// <summary>True on Tests and Outline in the Editor view, where the Preview switch shows (the Preview pane sits beside the editor).</summary>
    public bool ShowsPreviewSwitch => Screen == SuiteScreen.Outline && DesignerView == DesignerView.Editor;

    /// <summary>True when Save selected test to library has a suite test to save: a test is selected and no layer test is on screen.</summary>
    public bool CanSaveSelectedToLibrary => Draft?.SelectedTest is not null && EditSource == SuiteEditSource.Suite;

    /// <summary>
    /// Runs a toolbar action that changes the selected test. Those belong to the Tests and Outline screen: from any other screen the
    /// page goes there first, through the leave check, so Edit Test never swaps its test behind the user's back (Stay cancels the action).
    /// </summary>
    private async Task OnOutlineAsync(Action<SuiteDraftViewModel> action)
    {
        if (Draft is null) return;
        if (Screen != SuiteScreen.Outline && !await RequestScreenAsync(SuiteScreen.Outline)) return;
        if (Draft is { } draft) action(draft);
    }

    /// <summary>Add Test › Blank test: a new test after the selected one, on Tests and Outline.</summary>
    [RelayCommand]
    private Task AddBlankTestAsync() => OnOutlineAsync(d => d.AddTestCommand.Execute(null));

    /// <summary>Add Test › From a pattern…: the Suggest From Pattern dialog, on Tests and Outline.</summary>
    [RelayCommand]
    private Task AddFromPatternAsync() => OnOutlineAsync(_ => SuggestFromPattern());

    /// <summary>Add Test › Duplicate selected test, on Tests and Outline.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedDraftTest))]
    private Task DuplicateSelectedTestAsync() => OnOutlineAsync(d =>
    {
        if (d.DuplicateTestCommand.CanExecute(null)) d.DuplicateTestCommand.Execute(null);
    });

    /// <summary>More › Suite header: the suite header editor (no test selected), on Tests and Outline.</summary>
    [RelayCommand]
    private Task ShowSuiteHeaderAsync() => OnOutlineAsync(d => d.ShowSuiteHeaderCommand.Execute(null));

    /// <summary>
    /// Limit Replay… (B4.07): the read-only replay of stored results through proposed limits, on the selected suite (its draft first; the open
    /// draft is saved first so the replay sees its limits), or on the first suite when none is selected.
    /// </summary>
    [RelayCommand]
    private void OpenLimitReplay()
    {
        FlushOpenDraft();
        var suiteId = List.SelectedSuite?.Id;
        Dialog.CreateDialog(new LimitReplayViewModel(Dialog, suiteId)).Dismissible().Show();
    }

    private bool HasSelectedDraftTest() => Draft?.SelectedTest is not null;

    /// <summary>True when the page tabs (Suites, Releases, Test Library) show: not while the designer frame or Edit Test fills the page.</summary>
    public bool ShowsPageTabs => !ShowsSuiteToolbar && !IsEditTestScreen;

    private SuiteScreenSlot? _designerSlot;
    private SuiteScreenSlot? _librarySlot;

    /// <summary>
    /// The screen of the open draft that the designer frame hosts (TST-03), or null while the frame is hidden. Only this screen's view
    /// exists: the frame's screen host builds it from <see cref="SuiteScreenSlot"/> when the screen changes. The same slot comes back
    /// while the screen stays, so the view is not built again on every change of the page.
    /// </summary>
    public SuiteScreenSlot? DesignerScreen
    {
        get
        {
            if (!ShowsSuiteToolbar) return _designerSlot = null;
            if (_designerSlot?.Screen != Screen) _designerSlot = new SuiteScreenSlot(Screen, this);
            return _designerSlot;
        }
    }

    /// <summary>The Edit Test screen of a Test Library test (no draft, no designer frame), or null.</summary>
    public SuiteScreenSlot? LibraryEditScreen
    {
        get
        {
            if (!(IsEditTestScreen && IsLibraryEdit)) return _librarySlot = null;
            return _librarySlot ??= new SuiteScreenSlot(SuiteScreen.EditTest, this);
        }
    }

    /// <summary>The toolbar's selection-dependent states follow the draft's selection, the draft and the edit source.</summary>
    private void RefreshToolbarSelection()
    {
        DuplicateSelectedTestCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanSaveSelectedToLibrary));
    }
}

/// <summary>One screen of the Test Suites page to host (TST-03): the screen and the page whose view models it shows.</summary>
public sealed class SuiteScreenSlot(SuiteScreen screen, TestSuitesViewModel page)
{
    /// <summary>The screen.</summary>
    public SuiteScreen Screen { get; } = screen;

    /// <summary>The page; the screen's view binds to it or to one of its view models.</summary>
    public TestSuitesViewModel Page { get; } = page;
}
