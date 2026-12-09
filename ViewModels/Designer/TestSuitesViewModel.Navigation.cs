using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Test Suites page: screens, breadcrumbs, the leave check and publishing.</summary>
public partial class TestSuitesViewModel
{
    // ------------------------------------------------------------------ Screens, breadcrumbs and the leave check

    private static bool IsEditingScreen(SuiteScreen screen) => screen is SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope or SuiteScreen.InputPages;

    private static bool NeedsDraft(SuiteScreen screen) =>
        screen is SuiteScreen.Outline or SuiteScreen.EditTest or SuiteScreen.Scope or SuiteScreen.Preview or SuiteScreen.InputPages or SuiteScreen.Problems or SuiteScreen.Publish;

    private static string ScreenTitle(SuiteScreen screen) => screen switch
    {
        SuiteScreen.Outline => "Tests and Outline",
        SuiteScreen.EditTest => "Edit Test",
        SuiteScreen.Scope => "Scope",
        SuiteScreen.Preview => "Preview and Try",
        SuiteScreen.InputPages => "Input Pages",
        SuiteScreen.Problems => "Problems",
        SuiteScreen.Publish => "Publish",
        SuiteScreen.Versions => "Versions",
        _ => "Test Suites"
    };

    /// <summary>
    /// True when the screen shown is an editing screen with edits that were not saved explicitly (autosave does not count). The leave check
    /// (<paramref name="exact"/>) compares the draft with its baseline; the pending-edits flag, refreshed after every edit, only asks whether
    /// there was an edit since the baseline, so a keystroke does not serialise the whole suite again (D129).
    /// </summary>
    private bool ComputePending(bool exact = false)
    {
        if (!IsEditingScreen(Screen)) return false;
        if (EditSource == SuiteEditSource.Library) return Library.HasPendingEdits;
        return exact ? Draft?.HasPendingEdits ?? false : Draft?.HasEditsSinceBaseline ?? false;
    }

    private void RefreshPending() => PendingEdits = ComputePending();

    /// <summary>
    /// Recomputes <see cref="Breadcrumbs"/>. Every crumb but the last opens a screen (<c>Target</c>) or a page tab (<c>PageTab</c>); the last one,
    /// the current screen, has both null. The draft's crumb opens the Tests and Outline screen, where Open Suite lands.
    /// </summary>
    private void RefreshBreadcrumbs()
    {
        var root = new BreadcrumbItem("Test Suites", SuiteScreen.SuiteList, null);
        var trail = new List<BreadcrumbItem>();
        var suite = List.SelectedSuite?.Name is { Length: > 0 } name ? name : "Suite";
        var draftName = suite + " Draft";
        string last;
        if (Screen == SuiteScreen.SuiteList)
        {
            last = "Test Suites";
        }
        else if (Screen == SuiteScreen.EditTest && EditSource == SuiteEditSource.Library)
        {
            trail.Add(root);
            trail.Add(new BreadcrumbItem("Test Library", null, 2));
            last = Library.Selected?.Name is { Length: > 0 } libraryName ? libraryName : "Test";
        }
        else if (Screen == SuiteScreen.Versions)
        {
            trail.Add(root);
            last = suite;
        }
        else if (Screen == SuiteScreen.Outline)
        {
            trail.Add(root);
            last = draftName;
        }
        else
        {
            trail.Add(root);
            trail.Add(new BreadcrumbItem(draftName, SuiteScreen.Outline, null));
            if (Screen == SuiteScreen.EditTest && EditSource == SuiteEditSource.Layer)
            {
                trail.Add(new BreadcrumbItem("Scope", SuiteScreen.Scope, null));
                last = $"Edit Test ({EditingLayerName})";
            }
            else if (Screen == SuiteScreen.EditTest)
            {
                last = "Edit Test";
            }
            else
            {
                last = ScreenTitle(Screen);
            }
        }
        trail.Add(new BreadcrumbItem(last, null, null));
        Breadcrumbs = trail;
    }

    private Task<LeaveChoice> AskLeaveAsync()
    {
        var reason = EditSource == SuiteEditSource.Library ? Library.Notice : Draft?.SaveError;
        var prompt = $"Your changes on the {ScreenTitle(Screen)} screen could not be saved" +
                     (string.IsNullOrWhiteSpace(reason) ? "." : $": {reason}") + " Try saving again, discard them, or stay?";
        if (LeaveChooser is { } chooser) return chooser(prompt);
        var done = new TaskCompletionSource<LeaveChoice>();
        LeaveScreenViewModel? dialog = null;
        dialog = new LeaveScreenViewModel(prompt, choice =>
        {
            done.TrySetResult(choice);
            try { Dialog.Close(dialog!, new CloseDialogOptions { Success = choice != LeaveChoice.Stay }); }
            catch (InvalidOperationException) { /* The dialog was never shown (no host window): the choice is already given. */ }
        });
        LeaveDialog = dialog;
        Dialog.CreateDialog(dialog)
            .Dismissible()
            .WithCancelCallback(() => done.TrySetResult(LeaveChoice.Stay))
            .Show();
        return done.Task;
    }

    /// <summary>Explicit save of the editor the screen shows (Save Test, Ctrl+S, the leave prompt's Save): saves, then takes a new baseline.</summary>
    private bool SaveActive()
    {
        bool saved;
        if (EditSource == SuiteEditSource.Library) saved = Library.SaveEditor();
        else if (Draft is { } draft)
        {
            saved = draft.Flush();
            if (saved) draft.MarkEditBaseline();
        }
        else saved = true;
        RefreshPending();
        return saved;
    }

    private bool DiscardActive()
    {
        var restored = EditSource == SuiteEditSource.Library ? Library.DiscardEditor() : Draft?.DiscardToBaseline() ?? true;
        RefreshPending();
        return restored;
    }

    /// <summary>
    /// Leaving an editing screen with edits (TST-10): saves them without asking and shows "Saved Tube output linearity" with Undo, which takes
    /// the draft back to how the screen found it through the undo stack (a library test has no undo stack: its toast has no Undo). Only when
    /// the save fails does the old question come back (Save again, Discard or Stay). True when the page may leave.
    /// </summary>
    private async Task<bool> SaveOnLeaveAsync()
    {
        var name = ActiveEditor?.Name is { Length: > 0 } n ? n : ScreenTitle(Screen);
        var draft = EditSource == SuiteEditSource.Library ? null : Draft;
        var before = draft?.EditBaseline;
        if (SaveActive())
        {
            if (draft is not null && before is not null) OfferUndoOfLeaveSave(draft, before, name);
            else NotifyUser("Test Suites", $"Saved {name}");
            return true;
        }
        var choice = await AskLeaveAsync();
        if (choice == LeaveChoice.Stay) return false;
        return choice == LeaveChoice.Save ? SaveActive() : DiscardActive();
    }

    /// <summary>The Undo toast of a save on leaving: refused once the draft changed again or another draft is open.</summary>
    private void OfferUndoOfLeaveSave(SuiteDraftViewModel draft, string before, string name)
    {
        var edits = draft.EditCount;
        UndoOffers.Offer(new ReversibleAction($"Saved {name}", () =>
        {
            if (!ReferenceEquals(Draft, draft) || draft.EditCount != edits)
                NotifyUser("Test Suites", "Not undone: the draft has changed since it was saved.", success: false);
            else if (!draft.RevertTo(before))
                NotifyUser("Test Suites", "Could not undo the save. " + draft.SaveError, success: false);
            RefreshPending();
        }));
    }

    /// <summary>
    /// The leave check, then the move: with edits pending on an editing screen it saves them first (<see cref="SaveOnLeaveAsync"/>; no edits, nothing to do).
    /// <paramref name="enter"/> prepares the target (selects the test or the draft row, sets the edit source) after the check and may refuse by returning false;
    /// it runs even while no draft is open (it may be what opens it), and the draft is checked again after it.
    /// Returns true when the screen changed.
    /// </summary>
    private async Task<bool> RequestScreenAsync(SuiteScreen target, Func<bool>? enter = null, int? pageTab = null, bool library = false)
    {
        Draft?.EnsureValidated();
        if (ComputePending(exact: true) && !await SaveOnLeaveAsync()) return false;
        if (Draft is { Trying: not null } open) open.Trying = null;   // the Try draft on unit sheet closes when the page moves on
        if (Publishing is { PublishedVersionNumber: null } && target != SuiteScreen.Publish)
        {
            // The publish sheet closes when the page moves on without publishing.
            Publishing = null;
        }
        if (target != SuiteScreen.Publish && Publishing?.PublishedVersionNumber is not null)
        {
            // Published while the screen was open: the draft is gone, so only the lists remain.
            FinishPublish();
            if (NeedsDraft(target)) target = SuiteScreen.SuiteList;
            enter = null;
        }
        else if (NeedsDraft(target) && Draft is null && !library && enter is null) return false;
        if (enter is not null && !enter()) return false;
        if (NeedsDraft(target) && Draft is null && !library)
        {
            // The enter step could not open a draft (a published row is selected and it did not select the draft): say so.
            List.Message = "No draft is open for this suite. Select its draft version first.";
            return false;
        }
        ApplyScreen(target);
        if (pageTab is { } tab) PageTab = tab;
        return true;
    }

    /// <summary>Shows a screen with no leave check, resets what only an edit screen uses and takes the baseline of an editing screen.</summary>
    private void ApplyScreen(SuiteScreen target)
    {
        // An edit may still wait for the validation pause: the screen shown next reads fresh problems (D129).
        Draft?.EnsureValidated();
        if (target is not (SuiteScreen.EditTest or SuiteScreen.Preview))
        {
            EditSource = SuiteEditSource.Suite;
            EditingLayerName = null;
        }
        Screen = target;
        if (target == SuiteScreen.Problems) RefreshProblems();
        if (IsEditingScreen(target))
        {
            if (EditSource == SuiteEditSource.Library) Library.MarkEditBaseline();
            else Draft?.MarkEditBaseline();
        }
        RefreshBreadcrumbs();
        RefreshPending();
    }

    /// <summary>Saves the editor that the current screen shows (explicit Save, Ctrl+S); the baseline is taken again.</summary>
    [RelayCommand]
    private void ActiveSave() => SaveActive();

    /// <summary>Opens a screen through the leave check.</summary>
    [RelayCommand]
    private async Task ShowScreenAsync(SuiteScreen screen)
    {
        switch (screen)
        {
            case SuiteScreen.Publish:
                await PublishAsync();
                break;
            case SuiteScreen.Versions:
                if (List.SelectedSuite is not null) await RequestScreenAsync(screen);
                break;
            case SuiteScreen.InputPages:
                await RequestScreenAsync(screen);
                break;
            case SuiteScreen.Preview:
                await RequestScreenAsync(screen, () =>
                {
                    PreviousScreen = Screen;
                    return true;
                });
                break;
            case SuiteScreen.EditTest:
                if (Draft?.SelectedTest is { } selected) await OpenTestAsync(selected);
                break;
            default:
                await RequestScreenAsync(screen);
                break;
        }
    }

    /// <summary>
    /// Open Suite (suite list row, suite preview): always lands in the suite's draft on the Tests and Outline screen. A suite with no draft
    /// gets one first, copied from its latest published version (else its latest retired one, else empty); the draft chip says so.
    /// </summary>
    [RelayCommand]
    private async Task OpenSuiteAsync()
    {
        if (List.SelectedSuite is not { } suite) return;
        if (List.Loading.HasError)
        {
            // What the list shows may be out of date (its versions did not load): a draft made now could copy the wrong version.
            List.Message = "The suite list could not be read, so the suite was not opened. Use Retry on the banner, then open it again.";
            return;
        }
        var draftRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Draft);
        if (draftRow is null)
        {
            if (!await StartDraftAsync(suite)) return;
            draftRow = List.Versions.FirstOrDefault(v => v.State == SuiteStates.Draft);
            if (draftRow is null)
            {
                List.Message = "The draft was made, but the suite list could not be read again. Open the suite again in a moment.";
                return;
            }
        }
        await RequestScreenAsync(SuiteScreen.Outline, () =>
        {
            if (!ReferenceEquals(List.SelectedVersion, draftRow)) List.SelectedVersion = draftRow;
            return Draft?.VersionId == draftRow.Version.Id;
        });
    }

    /// <summary>
    /// Makes the draft that Open Suite lands in: a copy of the newest published version (else the newest retired one, else an empty
    /// definition), then reloads the list. False, with the reason in the list's message, when the draft could not be made.
    /// </summary>
    private async Task<bool> StartDraftAsync(TestSuite suite)
    {
        static int Number(SuiteVersionRow row) => row.Version.VersionNumber ?? 0;
        var source = List.Versions.Where(v => v.State == SuiteStates.Published).MaxBy(Number)
                     ?? List.Versions.Where(v => v.State == SuiteStates.Retired).MaxBy(Number);
        SuiteVersion made;
        try
        {
            made = SuiteManager.CreateDraft(suite.Id, source?.Version.Id);
        }
        catch (SuiteLifecycleException e)
        {
            // Most often the list is out of date (a draft was made elsewhere since it was read): read it again, and open that draft if it is there.
            await List.ReloadAsync();
            if (List.Versions.Any(v => v.State == SuiteStates.Draft)) return true;
            List.Message = e.Message;
            return false;
        }
        catch (UnauthorizedAccessException e)
        {
            List.Message = e.Message;
            return false;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not start a draft of the suite being opened.", e);
            List.Message = "The suite could not be opened: its draft could not be started. Nothing was changed. Try again in a moment.";
            return false;
        }
        _draftMadeOnOpen = made.Id;
        await List.ReloadAsync();
        return true;
    }

    /// <summary>The draft that Open Suite made in this session (its chip says it was made on opening), or null.</summary>
    private int? _draftMadeOnOpen;

    /// <summary>Back To Tests and Outline: returns to the draft's Tests and Outline screen through the leave check.</summary>
    [RelayCommand]
    private Task BackToSuiteAsync() => RequestScreenAsync(SuiteScreen.Outline);

    /// <summary>Back To Suite List: returns to the suite list through the leave check.</summary>
    [RelayCommand]
    private Task BackToListAsync() => RequestScreenAsync(SuiteScreen.SuiteList);

    /// <summary>
    ///     The label of the Back button that runs <see cref="GoBackCommand"/>: "Back To " and the screen it returns to
    ///     ("Back To Tests and Outline", "Back To Suites", "Back To Edit Test", "Back To Test Library"), the one Back rule of the Test Suites page.
    /// </summary>
    public string GoBackText => "Back To " + BackTargetName(IsLibraryEdit ? null : PreviousScreen ?? (Draft is null ? SuiteScreen.SuiteList : SuiteScreen.Outline), IsLibraryEdit);

    /// <summary>The name a Back button gives a screen: the suite list is "Suites", the Test Library tab "Test Library", else the screen title.</summary>
    internal static string BackTargetName(SuiteScreen? screen, bool library = false) => library
        ? "Test Library"
        : screen switch
        {
            SuiteScreen.SuiteList or null => "Suites",
            { } other => ScreenTitle(other)
        };

    /// <summary>Back: returns to <see cref="PreviousScreen"/> (the Test Library tab for a library test) through the leave check.</summary>
    [RelayCommand]
    private Task GoBackAsync()
    {
        if (IsLibraryEdit) return BackToLibraryAsync();
        return RequestScreenAsync(PreviousScreen ?? (Draft is null ? SuiteScreen.SuiteList : SuiteScreen.Outline));
    }

    /// <summary>Opens the screen or page tab of a breadcrumb through the leave check.</summary>
    [RelayCommand]
    private Task NavigateToCrumbAsync(BreadcrumbItem crumb)
    {
        if (crumb.PageTab is not null) return BackToLibraryAsync();
        return crumb.Target is { } target ? ShowScreenAsync(target) : Task.CompletedTask;
    }

    /// <summary>Opens a test of the draft on the Edit Test screen through the leave check.</summary>
    [RelayCommand]
    private async Task OpenTestAsync(SuiteTest test)
    {
        if (Draft is null) return;
        var id = test.Id;
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            // After Discard the definition was rebuilt, so the test is found again by its id.
            if (Draft is not { } draft || draft.Definition.Find(id) is not { } found) return false;
            if (!ReferenceEquals(draft.SelectedTest, found)) draft.SelectedTest = found;
            EditSource = SuiteEditSource.Suite;
            EditingLayerName = null;
            if (Screen is not (SuiteScreen.EditTest or SuiteScreen.Preview)) PreviousScreen = Screen;
            return true;
        });
    }

    private async Task MoveTestAsync(int delta)
    {
        if (Draft is not { SelectedTest: { } current } draft || EditSource != SuiteEditSource.Suite || Screen != SuiteScreen.EditTest) return;
        var order = draft.OutlineOrder().ToList();
        var to = order.IndexOf(current) + delta;
        if (to < 0 || to >= order.Count) return;
        await OpenTestAsync(order[to]);
    }

    /// <summary>Goes to the previous test in outline order through the leave check.</summary>
    [RelayCommand]
    private Task PreviousTestAsync() => MoveTestAsync(-1);

    /// <summary>Goes to the next test in outline order through the leave check.</summary>
    [RelayCommand]
    private Task NextTestAsync() => MoveTestAsync(1);

    /// <summary>Preview This Test: opens the Preview screen for the test being edited; Back returns to the Edit Test screen.</summary>
    [RelayCommand]
    private async Task PreviewThisTestAsync()
    {
        if (Screen != SuiteScreen.EditTest || !ShowSuiteLinks) return;
        await RequestScreenAsync(SuiteScreen.Preview, () =>
        {
            PreviousScreen = SuiteScreen.EditTest;
            return true;
        });
    }

    /// <summary>Edit In Layer: opens the selected layer test on the Edit Test screen through the leave check.</summary>
    [RelayCommand]
    private async Task EditLayerTestAsync()
    {
        if (Scope is not { SelectedLayer: { } layer, SelectedTest: { } selected, Editor: not null } scope) return;
        var layerIndex = scope.Layers.IndexOf(layer);
        var testId = selected.Test.Id;
        var layerName = string.IsNullOrWhiteSpace(layer.Model) ? layer.Make : $"{layer.Make} {layer.Model}";
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            // After Discard the scope editor was rebuilt, so the layer and test are selected again.
            if (Scope is not { } current || layerIndex < 0 || layerIndex >= current.Layers.Count) return false;
            if (!ReferenceEquals(current.SelectedLayer, current.Layers[layerIndex])) current.SelectedLayer = current.Layers[layerIndex];
            if (current.Tests.FirstOrDefault(t => t.Test.Id == testId) is not { } resolved) return false;
            if (!ReferenceEquals(current.SelectedTest, resolved)) current.SelectedTest = resolved;
            if (current.Editor is null) return false;
            EditSource = SuiteEditSource.Layer;
            EditingLayerName = layerName;
            PreviousScreen = SuiteScreen.Scope;
            return true;
        });
    }

    /// <summary>Edit Test on the Test Library tab: opens a library entry on the Edit Test screen.</summary>
    [RelayCommand]
    private async Task EditLibraryTestAsync(LibraryEntry entry)
    {
        await RequestScreenAsync(SuiteScreen.EditTest, () =>
        {
            if (!ReferenceEquals(Library.Selected, entry)) Library.Selected = entry;
            if (!ReferenceEquals(Library.Selected, entry) || Library.Editor is null) return false;
            EditSource = SuiteEditSource.Library;
            EditingLayerName = null;
            PreviousScreen ??= SuiteScreen.SuiteList;
            return true;
        }, pageTab: 2, library: true);
    }

    /// <summary>Back To Test Library: returns to the Test Library tab through the leave check.</summary>
    [RelayCommand]
    private Task BackToLibraryAsync() => RequestScreenAsync(SuiteScreen.SuiteList, pageTab: 2);

    /// <summary>
    /// Publish… (Ctrl+P): saves the open draft and opens the publish side sheet beside it (TST-08), so the draft stays in view; the sheet
    /// checks the problems the same way publishing does. From a screen outside the designer frame the page goes to Tests and Outline first.
    /// Afterwards both tabs reload.
    /// </summary>
    [RelayCommand]
    private async Task PublishAsync()
    {
        if (Draft is null) return;
        if (!ShowsSuiteToolbar && !await RequestScreenAsync(SuiteScreen.Outline)) return;
        if (Draft is not { } draft) return;
        if (!draft.Flush()) return;   // the frame's save-state line says why
        draft.Trying = null;   // one side sheet at a time
        draft.EnsureValidated();   // publishing never runs on problems an edit has not been checked for
        try
        {
            Publishing = new PublishSuiteViewModel(OnPublishClosed, draft.VersionId);
        }
        catch (SuiteLifecycleException e)
        {
            List.Message = e.Message;
        }
    }

    /// <summary>True while the publish side sheet is open.</summary>
    public bool IsPublishSheetOpen => Publishing is not null;

    partial void OnPublishingChanged(PublishSuiteViewModel? value) => OnPropertyChanged(nameof(IsPublishSheetOpen));

    /// <summary>Cancel or Close on the publish sheet: after a publish both tabs reload and the list shows, else the sheet just closes.</summary>
    private void OnPublishClosed(bool published)
    {
        if (published) FinishPublish();
        else Publishing = null;
    }

    private void FinishPublish()
    {
        if (Publishing?.PublishedVersionNumber is not { } number) return;
        NotifyUser("Test Suites", $"Published {Publishing.SuiteName} v{number}");
        List.Message = $"Published as version {number}.";
        Publishing = null;
        CloseDraft();
        List.Reload();
        Releases.Refresh();
        ApplyScreen(SuiteScreen.SuiteList);
    }
}
