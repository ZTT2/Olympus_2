using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The check before signing (<see cref="SignCheck"/>) on the unit's Test Results tab.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>
    /// What the check before signing finds in the stored test session (<see cref="SignCheck.ForStored"/>). Empty when nothing
    /// is found or the test can't be read (logged: signing goes on as before).
    /// </summary>
    internal IReadOnlyList<SignCheckItem> SignCheckFor(int sessionId)
    {
        IReadOnlyList<SignCheckItem> items = Array.Empty<SignCheckItem>();
        Attempt(() => items = SignCheck.ForStored(sessionId), "Could not check the test before signing.");
        return items;
    }

    /// <summary>The check before signing's dialog: Go back, Sign anyway (opens Sign Test) or Go to test on a line.</summary>
    private void ShowSignCheck(TestSession session, IReadOnlyList<SignCheckItem> items, Action? then = null)
    {
        var check = new SignCheckViewModel(_dialog, $"{session.TestType} of {session.TestDateDisplay} · {session.OverallResult}", items,
            () => ShowSigner(session, then), testId => GoToTest(session.Id!.Value, testId));
        Check = check;
        _dialog.CreateDialog(check).WithCancelCallback(() => Check = null).Dismissible().Show();
    }

    /// <summary>Test seam: the Sign Test dialog while it is open.</summary>
    internal SignTestViewModel? Signer { get; private set; }

    /// <summary>Test seam: Check Before Signing while it is open.</summary>
    internal SignCheckViewModel? Check { get; private set; }

    /// <summary>Opens the test session in the testing dialog on the named test, so a note can be added before signing.</summary>
    private void GoToTest(int sessionId, string testId)
    {
        if (TestManager.GetSession(sessionId) is not { } session)
        {
            _notify("Testing", "The test no longer exists.", false);
            return;
        }

        OpenEditor(session);
        OpenedEditor?.ShowTest(testId);
    }
}
