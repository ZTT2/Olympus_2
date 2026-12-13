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
    public void RevealSession(int unitId, int sessionId, bool open) => Reveal(unitId, sessionId, open, sign: false);

    /// <summary>
    /// Signs a completed test of a unit from elsewhere in the app (the Site Workspace's Sign…, the Dashboard's Sign the report):
    /// selects it as <see cref="RevealSession"/> does, then runs Sign (the check before signing, then Sign Test), or Request
    /// Review… when the practice's peer review comes first. When neither is allowed, a notification says why.
    /// </summary>
    public void SignSession(int unitId, int sessionId) => Reveal(unitId, sessionId, open: true, sign: true);

    /// <summary>The revealed test is signed, not opened (<see cref="SignSession"/>).</summary>
    private bool _revealSigns;

    private void Reveal(int unitId, int sessionId, bool open, bool sign)
    {
        _revealSigns = open && sign;
        _signAfterReview = false;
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
        var signs = _revealSigns;
        _revealSigns = false;
        if (SelectedSession?.Id != id) return;
        if (signs) SignSelected();
        else OpenTest();
    }

    /// <summary>
    /// Sign on the selected test for a caller outside the Test Results tab: Sign when it is allowed, Request Review… when the
    /// peer review comes first, otherwise the reason in a notification (never a silent no).
    /// </summary>
    private void SignSelected()
    {
        if (SelectedSession is not { } session) return;
        if (CanSign)
        {
            SignThen(session, null);
            return;
        }

        if (CanRequestReview)
        {
            _signAfterReview = true;
            RequestReviewCommand.Execute(null);
            return;
        }

        _notify("Sign Test", SignRefusal(session), false);
    }

    /// <summary>Why <paramref name="session"/> can't be signed now, in words for a notification.</summary>
    internal string SignRefusal(Models.Testing.TestSession session) => session switch
    {
        { IsSigned: true } => $"This test is already signed by {session.SignedBy}.",
        { IsComplete: false } => "Complete the test first. Only a completed test is signed.",
        { HasNewerRules: true } => Models.Testing.Suites.Formulas.FormulaRuleSets.NewerRulesText,
        _ when !Models.Permissions.Allows(Models.Permission.SignTests) => Models.Permissions.SignRefusal,
        _ when IsUnitRetired => "This unit is retired, so its tests can't be signed.",
        _ when !CanManage => "Your account can't sign tests.",
        _ => SignTip
    };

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
