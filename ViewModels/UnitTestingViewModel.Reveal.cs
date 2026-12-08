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
        _pendingNewTestUnitId = null;   // the newest request wins
        _newTestWhenLoaded = false;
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

    /// <summary>A <see cref="StartNewTest"/> for a unit that is not on screen yet: the unit's id, applied when its tests load.</summary>
    private int? _pendingNewTestUnitId;

    /// <summary>Set when the unit asked for by <see cref="StartNewTest"/> is loaded: New Test runs once its tests are on screen.</summary>
    private bool _newTestWhenLoaded;

    /// <summary>
    /// Start test from elsewhere in the app (the Dashboard, the Site Workspace, a site visit): opens the testing dialog on a
    /// new test of the unit, as New Test does, over the unit's Test Results tab. Works while the unit is not on screen yet or
    /// its tests are still loading: the dialog opens once its test list arrives. Nothing happens when the unit can't be
    /// tested (New Test's own checks: access, suite assignment).
    /// </summary>
    public void StartNewTest(int unitId)
    {
        if (_unit?.id != unitId || _sessionsUnitId != unitId)
        {
            _pendingReveal = null;
            _pendingNewTestUnitId = unitId;
            return;
        }

        _pendingNewTestUnitId = null;
        _newTestWhenLoaded = false;
        NewTestCommand.Execute(null);
    }

    /// <summary>Takes a <see cref="StartNewTest"/> asked for before <paramref name="unitId"/> was loaded (its test list is loading now).</summary>
    private void TakePendingNewTest(int? unitId)
    {
        _newTestWhenLoaded = unitId is not null && _pendingNewTestUnitId == unitId;
        _pendingNewTestUnitId = null;
    }

    private void StartPendingNewTest()
    {
        if (!_newTestWhenLoaded) return;
        _newTestWhenLoaded = false;
        NewTestCommand.Execute(null);
    }
}
