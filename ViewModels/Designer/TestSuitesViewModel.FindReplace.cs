using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing.Suites;
using ShadUI;

namespace Olympus_2.ViewModels;

// SUI.08: Find And Replace across every suite draft.
public partial class TestSuitesViewModel
{
    /// <summary>The open Find And Replace dialog (for tests), or null.</summary>
    public FindReplaceViewModel? FindReplaceDialog { get; private set; }

    /// <summary>Find And Replace In Drafts…: every suite's draft, the open one as it is in the editor.</summary>
    [RelayCommand]
    public void OpenFindReplace()
    {
        Draft?.Flush();
        var drafts = new List<FindReplaceDraft>();
        if (Attempt(() =>
            {
                foreach (var suite in SuiteManager.GetSuites())
                {
                    if (SuiteManager.GetDraft(suite.Id) is not { } version) continue;
                    var open = Draft is { } d && d.VersionId == version.Id;
                    drafts.Add(new FindReplaceDraft(suite.Name, version.Id, open ? Draft!.Definition : SuiteDefinition.FromJson(version.Definition), open));
                }
            }, "The drafts could not be read.") is { } error)
        {
            List.Message = error;
            return;
        }
        var dialog = new FindReplaceViewModel(Dialog, drafts, OnFindReplaceChangedOpenDraft,
            d => Attempt(() => SuiteManager.SaveDraft(d.VersionId, d.Definition), "The draft could not be saved."));
        FindReplaceDialog = dialog;
        Dialog.CreateDialog(dialog).Dismissible().WithSuccessCallback(_ => FindReplaceDialog = null).Show();
    }

    private void OnFindReplaceChangedOpenDraft(FindReplaceDraft changed)
    {
        if (Draft is { } draft && draft.VersionId == changed.VersionId) draft.AcceptOutsideEdit();
    }
}
