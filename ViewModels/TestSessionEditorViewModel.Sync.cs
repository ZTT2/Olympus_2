using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>
/// The testing dialog's "Changed on another computer by …. Reload" banner (3b W6; OLY-19 §8.6): only for a saved draft that can
/// be edited. Reload reopens the test as it is now in a new dialog, through <see cref="Replaced"/> as an amendment on newer
/// rules does; nothing here is saved.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>"Changed on another computer by …. Reload" for a saved draft that can be edited (3b W6).</summary>
    public RecordChangedBannerViewModel ChangedBanner { get; }

    /// <summary>Reload (the banner): the test as it is now in the database opens in a new dialog in place of this one.</summary>
    private void ReloadAsReplacement()
    {
        if (_sessionId is not { } id || TestManager.GetSession(id) is not { } fresh) return;
        TestSessionEditorViewModel next;
        if (fresh.SuiteVersionId is not null && ReleaseManager.AssignmentFor(fresh) is { Resolved: not null } assignment)
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, assignment.Resolved, fresh);
        else
            next = new TestSessionEditorViewModel(_dialog, Site, Unit, Protocol, fresh) { ProtocolProblem = ProtocolProblem };
        IsReplaced = true;
        FinishClosing();
        CloseForReplacement();
        Replaced?.Invoke(next);
    }
}
