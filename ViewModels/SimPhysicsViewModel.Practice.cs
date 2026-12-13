using System;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Training;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The practice test (SPH.02): the QC Bench's simulated CT in the real testing dialog, on the CT suite the signed-in account tests with,
/// as a trial run (nothing is saved: no test session, result, report or audit entry), scored against the bench's truth.
/// </summary>
public sealed partial class SimPhysicsViewModel
{
    private DialogManager? _dialog;

    /// <summary>The page's dialog host (the practice test's testing dialog).</summary>
    public DialogManager Dialog => _dialog ??= NewDialog();

    private static DialogManager NewDialog()
    {
        var dialog = new DialogManager();
        UnitTabDialogs.Ensure<TestSessionEditorView, TestSessionEditorViewModel>(dialog);
        return dialog;
    }

    /// <summary>Opens the practice test; returns why it cannot open (no CT suite released yet), or null.</summary>
    private string? OpenPracticeTest(PracticeCheck check)
    {
        var editor = BuildPracticeDialog(Dialog, check, out var problem);
        if (editor is null) return problem;
        Dialog.CreateDialog(editor).Show();
        return null;
    }

    /// <summary>
    /// The testing dialog of a practice test: the simulated CT (<see cref="PracticeTests.SimulatedCt"/>, never stored) resolved on the
    /// CT suite the signed-in account tests with, on a test session that exists only in memory, in <see cref="SessionMode.Trial"/>.
    /// Null, with the reason, when no CT suite is released.
    /// </summary>
    public static TestSessionEditorViewModel? BuildPracticeDialog(DialogManager dialog, PracticeCheck check, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(check);
        var unit = PracticeTests.SimulatedCt();
        var result = ReleaseManager.ResolveFor(GlobalConfig.currentUser, unit);
        if (result.Assignment is not { Resolved: { } resolved } assignment)
        {
            problem = result.DisabledReason ?? "No CT test suite is released yet.";
            return null;
        }

        problem = null;
        var session = TestSessionFactory.NewFromSuite(0, Modalities.CT, TestSession.TestTypes[0], DateTime.Today,
            GlobalConfig.currentUser?.DisplayName, assignment);
        return new TestSessionEditorViewModel(dialog, PracticeTests.PracticeSite(), unit, resolved, session, false, SessionMode.Trial) { Practice = check };
    }
}
