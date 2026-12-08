using System;
using System.Collections.Generic;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The check before signing (<see cref="SignCheck"/>) on the unit's Test Results tab.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>
    /// What the check before signing finds in the stored test session: compared with the unit's previous completed test, through
    /// the suite of its stamped version (renamed tests, and which Not performed tests a test it reads made so). Empty when nothing
    /// is found or the test can't be read (logged: signing goes on as before).
    /// </summary>
    internal IReadOnlyList<SignCheckItem> SignCheckFor(int sessionId)
    {
        IReadOnlyList<SignCheckItem> items = Array.Empty<SignCheckItem>();
        Attempt(() =>
        {
            if (TestManager.GetSession(sessionId) is not { } stored) return;
            var previous = TestManager.GetPreviousCompleted(stored.UnitId, stored.Id, stored.TestDate)?.Counted();
            Func<string, IReadOnlyList<string>>? idsOf = null;
            Func<string, IEnumerable<string>>? dependsOn = null;
            if (stored.SuiteVersionId is not null && ReleaseManager.AssignmentFor(stored) is { Resolved: { } resolved })
            {
                idsOf = resolved.IdsOf;
                dependsOn = SuiteDependencyGraph.Build(resolved.TestList).DependsOn;
            }

            items = SignCheck.Find(stored, previous, idsOf, dependsOn);
        }, "Could not check the test before signing.");
        return items;
    }

    /// <summary>The check before signing's dialog: Go back, Sign anyway (opens Sign Test) or Go to test on a line.</summary>
    private void ShowSignCheck(TestSession session, IReadOnlyList<SignCheckItem> items)
    {
        var check = new SignCheckViewModel(_dialog, $"{session.TestType} of {session.TestDateDisplay} · {session.OverallResult}", items,
            () => ShowSigner(session), testId => GoToTest(session.Id!.Value, testId));
        _dialog.CreateDialog(check).Dismissible().Show();
    }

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
