using System;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// One finding for several units (Q21) from a failed test's card: the test's own follow-up is opened when it has none yet, then the
// other units are ticked and each gets a follow-up of its own.
public partial class TestSessionEditorViewModel
{
    internal void OpenSharedFinding(TestEntryViewModel entry)
    {
        if (IsReadOnly || IsTrial || !EnsureSessionSaved() || _sessionId is not { } sessionId) return;
        var source = 0;
        if (Attempt(() => source = TestIssues.OpenForTest(sessionId, entry.Definition.Id, entry.Name, TestIssues.Major, DateTime.UtcNow),
                "Could not open the follow-up.") is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        entry.HasFollowUpNow = true;
        ValidationMessage = Attempt(() => SharedFindingViewModel.Open(InnerDialog, source, Site.SiteID,
            dialog => InfoMessage = $"Created {dialog.Created.Count.Plural("follow-up")} for {entry.Name} on other units."), "The units could not be read.");
    }
}
