using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;

namespace Olympus_2.ViewModels;

/// <summary>
/// The physicist's call on the Summary tab: Safe to use, Use with restrictions or Remove from service, with a note, when the authority verdicts leave the
/// unit's safety to the physicist (<see cref="PhysicistCall.TestsNeedingCall"/>). Signing waits for it then (<see cref="TestManager.CallBlocker"/>).
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The call chosen, one of <see cref="PhysicistCall.Calls"/>, or null.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowPhysicistCall), nameof(CallNoteHint), nameof(CallProblem), nameof(HasCallProblem))]
    private string? _physicistCallChoice;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CallProblem), nameof(HasCallProblem))] private string? _physicistCallNote;

    public IReadOnlyList<string> PhysicistCallOptions => PhysicistCall.Calls;

    /// <summary>The tests whose verdicts ask for the call, by name, as entered now.</summary>
    public IReadOnlyList<string> TestsNeedingCall => Tests
        .Where(t => t.HasVerdicts && (t.Verdicts.Any(v => v.Verdict != AuthorityVerdict.Meets) || !t.Verdicts.Any(v => v.Regulatory)))
        .Select(t => t.Name).ToList();

    public bool NeedsPhysicistCall => TestsNeedingCall.Count > 0;

    /// <summary>The call card shows when a call is needed or one is recorded.</summary>
    public bool ShowPhysicistCall => NeedsPhysicistCall || PhysicistCallChoice is not null;

    /// <summary>"kVp accuracy, HVL: a regulatory or advisory limit is not met, is close, or is only advisory. Is the unit safe to use?"</summary>
    public string CallPrompt => NeedsPhysicistCall
        ? $"{string.Join(", ", TestsNeedingCall)}: a regulatory or advisory limit is not met, is close, or is only advisory. Is the unit safe to use? Signing waits for your call."
        : "Your call on whether the unit is safe to use.";

    public string CallNoteHint => PhysicistCallChoice is null or PhysicistCall.SafeToUse ? "Why (optional)" : "The restriction, or why (required)";

    /// <summary>What still stops signing: no call, or a restriction with no note.</summary>
    public string CallProblem => !NeedsPhysicistCall ? string.Empty
        : PhysicistCallChoice is null ? "Choose a call before signing."
        : PhysicistCallNow() is { NeedsNote: true } ? "Add a note: what the restriction is, or why." : string.Empty;

    public bool HasCallProblem => CallProblem.Length > 0;

    /// <summary>Clear Call: takes back a call that is no longer wanted (the readings changed and no call is needed).</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void ClearCall()
    {
        PhysicistCallChoice = null;
        PhysicistCallNote = null;
    }

    private void InitPhysicistCall(TestSession? session)
    {
        PhysicistCallChoice = session?.PhysicistCall?.Call;
        PhysicistCallNote = session?.PhysicistCall?.Note;
    }

    /// <summary>The call as entered now, or null.</summary>
    internal PhysicistCall? PhysicistCallNow() => PhysicistCallChoice is { } call ? new PhysicistCall(call, PhysicistCallNote.NullIfBlank()) : null;

    private void RaisePhysicistCallChanged()
    {
        OnPropertyChanged(nameof(TestsNeedingCall));
        OnPropertyChanged(nameof(NeedsPhysicistCall));
        OnPropertyChanged(nameof(ShowPhysicistCall));
        OnPropertyChanged(nameof(CallPrompt));
        OnPropertyChanged(nameof(CallProblem));
        OnPropertyChanged(nameof(HasCallProblem));
    }
}
