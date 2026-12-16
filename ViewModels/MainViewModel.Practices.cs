using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Switch Practice (Q86): shown on the sign-in page and in the account menu while this computer has two or more practices. A switch
/// is a full close and a new start of Olympus, so it asks everything that Exit Olympus asks first.
/// </summary>
public partial class MainViewModel
{
    /// <summary>The window title: with two or more practices it names the open one, also on the lock screen and the sign-in page.</summary>
    public string WindowTitle => Practices.HasSeveral ? $"{Practices.Open.Name} · Olympus" : "Olympus";

    public bool HasSeveralPractices => Practices.HasSeveral;

    public string OpenPracticeName => Practices.Open.Name;

    /// <summary>The practices that Switch Practice offers: all but the open one.</summary>
    public IReadOnlyList<PracticeEntry> OtherPractices => Practices.All.Where(p => p.Id != Practices.Open.Id).ToList();

    private void FollowPractices()
    {
        Practices.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(HasSeveralPractices));
            OnPropertyChanged(nameof(OpenPracticeName));
            OnPropertyChanged(nameof(OtherPractices));
        };
        Practices.LeaveWith = LeavePractice;
    }

    /// <summary>
    /// Remove from List takes the open practice away: unsaved work and a running simulation first, as a switch does, then
    /// <paramref name="change"/>, then Olympus closes and opens again.
    /// </summary>
    internal void LeavePractice(Action change)
    {
        if (!MayLeaveOpenPage(() => LeavePractice(change))) return;
        if (SimulationJobs.PromptBeforeLeaving(AppLeaveKind.Exit) == AppLeavePrompt.CancelSimulation)
            AskToCancelSimulation(SimulationJobs.CancelBeforeExitMessage, () => CloseAfter(change, "Practice not removed"));
        else CloseAfter(change, "Practice not removed");
    }

    /// <summary>Switch Practice › a practice: unsaved work and a running simulation first, then one question.</summary>
    [RelayCommand]
    private void SwitchPractice(PracticeEntry? practice)
    {
        if (practice is null || practice.Id == Practices.Open.Id || IdleLock.IsLocked) return;
        if (!MayLeaveOpenPage(() => SwitchPractice(practice))) return;
        if (SimulationJobs.PromptBeforeLeaving(AppLeaveKind.Exit) == AppLeavePrompt.CancelSimulation)
        {
            AskToCancelSimulation(SimulationJobs.CancelBeforeExitMessage, () => CloseAndOpen(practice));
            return;
        }

        Dialog.CreateDialog($"Switch to {practice.Name}?",
                $"Olympus closes {Practices.Open.Name} and opens again with {practice.Name}. You sign in there with your account in that practice.")
            .WithPrimaryButton("Switch Practice", () => CloseAndOpen(practice))
            .WithCancelButton("Cancel")
            .Dismissible()
            .Show();
    }

    internal void CloseAndOpen(PracticeEntry practice) => CloseAfter(() => Practices.PrepareSwitch(practice.Id), "Practice not switched");

    private void CloseAfter(Action change, string failure)
    {
        if (Attempt(change, "Could not store the choice on this computer.") is { } problem)
        {
            ToastManager.CreateToast(failure).WithContent(problem).DismissOnClick().ShowError();
            return;
        }

        RestartForPractice();
        CloseOlympus();
    }

    /// <summary>Marks the new start before Olympus closes; tests replace it.</summary>
    internal Action RestartForPractice { get; set; } = () =>
    {
        AppStart.IsRestartWanted = true;
        AppUpdates.Current.RestartAfterExit = true;   // an app update that installs now starts Olympus again itself
    };
}
