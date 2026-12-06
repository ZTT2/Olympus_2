using System.Linq;

namespace Olympus_2.ViewModels;

/// <summary>Selecting (and opening) a given test from elsewhere in the app, such as the Site Workspace's Open Test.</summary>
public partial class UnitTestingViewModel
{
    /// <summary>The test to open once it is selected (<see cref="RevealSession"/> with open; null: none).</summary>
    private int? _openSessionId;

    /// <summary>A <see cref="RevealSession"/> for a unit that is not on screen yet; applied when that unit's tests load.</summary>
    private (int Unit, int Session, bool Open)? _pendingReveal;

    /// <summary>
    /// Selects a test of a unit and, with <paramref name="open"/>, opens it (the Site Workspace's Open Test). Works while the
    /// unit is not on screen yet or its tests are still loading: the test is selected, and opened, when the list arrives.
    /// </summary>
    public void RevealSession(int unitId, int sessionId, bool open)
    {
        if (_unit?.id != unitId || _sessionsUnitId != unitId)
        {
            _pendingReveal = (unitId, sessionId, open);
            return;
        }

        _pendingReveal = null;
        _openSessionId = open ? sessionId : null;
        if (Sessions.Any(s => s.Id == sessionId))
        {
            SelectSession(sessionId);
            OpenRevealedSession();
        }
        else
        {
            _reselectSessionId = sessionId;
        }
    }

    private void OpenRevealedSession()
    {
        if (_openSessionId is not { } id) return;
        _openSessionId = null;
        if (SelectedSession?.Id == id) OpenTest();
    }
}
