using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Opening the testing dialog from the unit's Testing tab, and test autosave's Recover / Discard question first.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>Shows the testing dialog; when it has autosaved work left behind (test autosave), asks Recover or Discard first.</summary>
    private void ShowEditor(TestSessionEditorViewModel editor)
    {
        OpenedEditor = null;
        if (_watchWho is { } who) editor.StartWatching(who);
        else if (editor.PendingRecovery() is { } recovered)
        {
            OfferRecovery(editor, recovered);
            return;
        }

        Present(editor);
    }

    /// <summary>The testing dialog last shown (Go to test in the check before signing moves in it); null while a question is showing.</summary>
    internal TestSessionEditorViewModel? OpenedEditor { get; private set; }

    /// <summary>"Recover unsaved changes from …?": Recover opens the dialog on the autosaved work, Discard deletes it and opens it as stored.</summary>
    private void OfferRecovery(TestSessionEditorViewModel editor, RecoveredSession recovered)
    {
        var when = recovered.SavedAtUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        _dialog.CreateDialog($"Recover unsaved changes from {when}?",
                "Olympus closed before this test was saved. Recover opens it with the readings, Not performed marks, notes and test equipment entered then; Discard deletes them.")
            .WithPrimaryButton("Recover", () =>
            {
                _dialog.Close(true);
                var next = editor;
                if (Attempt(() => next = editor.Recover(recovered), "Could not recover the autosaved changes.") is { } failure)
                    _notify("Testing", failure + " The test opens as it was saved.", false);
                Present(next);
            })
            .WithSecondaryButton("Discard", () =>
            {
                _dialog.Close(true);
                editor.DiscardRecovery();
                Present(editor);
            }, DialogButtonStyle.Destructive)
            .Show();
    }

    private void Present(TestSessionEditorViewModel editor)
    {
        OpenedEditor = editor;
        EditorShown?.Invoke(editor);
        editor.Replaced += Present;   // an amendment reopened on the test list of the newest formula rules (WP-69)
        editor.Reviewed += message =>   // Approve or Return with Comments (D306)
        {
            Refresh();
            _notify("Testing", message, true);
        };
        void Saved()
        {
            Refresh();
            var failed = editor.Result?.CountedResults.Count(r => r.Status == TestStatus.Fail) ?? 0;
            _notify("Testing", editor.Result switch
            {
                { IsSigned: true } => "Amendment saved",
                { IsComplete: true } when failed > 0 => $"Test completed: {failed.Plural("failed item")} added to Follow-ups",
                { IsComplete: true } => "Test completed",
                _ => "Test saved as a draft"
            }, true);
        }

        // A page that shows the testing screen in its own area (the Site Workspace, SWS-03) instead of as a dialog.
        if (EditorHost is { } host)
        {
            editor.ShowInPage(saved =>
            {
                if (editor.IsReplaced) return;   // its replacement is shown in its place
                host(null);
                if (saved) Saved();
                else EditorCancelled?.Invoke();
            });
            host(editor);
            return;
        }

        _dialog.CreateDialog(editor)
            .WithSuccessCallback(_ => Saved())
            .WithCancelCallback(() => { if (!editor.IsReplaced) EditorCancelled?.Invoke(); })
            .Show();
    }

    /// <summary>
    /// Set by a page that shows the testing screen in its own area instead of as a dialog (the Site Workspace's record area, SWS-03):
    /// called with the editor to show, and with null once it has closed.
    /// </summary>
    public Action<TestSessionEditorViewModel?>? EditorHost { get; set; }
}
