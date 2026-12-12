using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;

namespace Olympus_2.ViewModels.SimMed;

/// <summary>A lab the team ordered (SMD.02): Due in m:ss until the result is back, then the result.</summary>
public sealed partial class LabOrderRow(LabTest test, double orderedAt) : ObservableObject
{
    public LabTest Test { get; } = test;
    public string Name => Test.Name;
    public double DueAt { get; } = orderedAt + test.TurnaroundSeconds;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBack), nameof(StateText), nameof(Tone))]
    private string? _result;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StateText))]
    private double _secondsLeft = test.TurnaroundSeconds;

    public bool IsBack => Result is not null;

    public string StateText => IsBack ? "Back" : "Due " + SimMedText.Clock(SecondsLeft);

    public string Tone => IsBack ? "Ok" : "Warn";

    internal void Update(double now) => SecondsLeft = Math.Max(0, DueAt - now);
}

/// <summary>A screening question the team must answer before a study (SMD.11), ticked when asked.</summary>
public sealed partial class ScreeningRow(ScreeningCheck check) : ObservableObject
{
    public ScreeningCheck Check { get; } = check;
    public string Name => Check.Name;

    [ObservableProperty] private bool _isDone;
}

/// <summary>A question the team may ask the patient or family (SMD.08): Release puts the answer on the log once.</summary>
public sealed partial class QuestionRow(PatientQuestion question, Action<QuestionRow> release) : ObservableObject
{
    public string Question { get; } = question.Question;
    public string Answer { get; } = question.Answer;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ReleaseCommand))]
    private bool _isReleased;

    private bool CanRelease => !IsReleased;

    [RelayCommand(CanExecute = nameof(CanRelease))]
    private void Release() => release(this);
}

/// <summary>A trainee of the saved runs, for the profile (SMD.06): the account or typed name.</summary>
public sealed record TraineeChoice(string Key, string Name)
{
    public override string ToString() => Name;
}
