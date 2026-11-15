using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>Where one pipeline stage of a simulation job is, as the stage stepper shows it.</summary>
public enum StageStepState
{
    /// <summary>Not started yet.</summary>
    Pending,
    /// <summary>Running now (the stepper shows its percent).</summary>
    Running,
    /// <summary>Finished.</summary>
    Done,
    /// <summary>Stopped with an error.</summary>
    Failed
}

/// <summary>One stage of a stage stepper: its name, where it is and, while it runs, its percent (0 to 100).</summary>
public sealed record StageStep(string Name, StageStepState State, int? Percent = null)
{
    /// <summary>The label: the stage's name, with its percent while it runs ("Scatter 42 %").</summary>
    public string Text => State == StageStepState.Running && Percent is { } p
        ? string.Create(CultureInfo.CurrentCulture, $"{Name} {p} %")
        : Name;

    /// <summary>A static icon per state (no spinner: the stepper never moves on its own).</summary>
    public LucideIconKind Icon => State switch
    {
        StageStepState.Done => LucideIconKind.Check,
        StageStepState.Running => LucideIconKind.CircleDot,
        StageStepState.Failed => LucideIconKind.CircleX,
        _ => LucideIconKind.Circle
    };

    public bool IsDone => State == StageStepState.Done;
    public bool IsRunning => State == StageStepState.Running;
    public bool IsFailed => State == StageStepState.Failed;

    /// <summary>The tooltip: the stage and where it is, in words (the state is never told by colour alone).</summary>
    public string Tip => State switch
    {
        StageStepState.Done => $"{Name}: done",
        StageStepState.Running => Percent is { } p ? string.Create(CultureInfo.CurrentCulture, $"{Name}: running, {p} %") : $"{Name}: running",
        StageStepState.Failed => $"{Name}: failed",
        _ => $"{Name}: not started"
    };
}

/// <summary>
/// The stage stepper of a simulation job (job strip and jobs flyout): "Rasterise ✓ · Primary ✓ · Scatter 42 % · Reconstruct".
/// Static: no animation of any kind. Screen readers hear stage changes only: the control is a polite live region whose
/// accessible name names the current stage, and the name changes when the stage changes, never when only a percent does.
/// The look is the <c>ItemsControl.StageStepper</c> style in Styles/Controls.axaml.
/// </summary>
public sealed class StageStepper : ItemsControl
{
    public static readonly StyledProperty<IReadOnlyList<StageStep>?> StepsProperty =
        AvaloniaProperty.Register<StageStepper, IReadOnlyList<StageStep>?>(nameof(Steps));

    public StageStepper()
    {
        Classes.Add("StageStepper");
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
    }

    /// <summary>Uses the ItemsControl template; the class <c>StageStepper</c> carries the look.</summary>
    protected override Type StyleKeyOverride => typeof(ItemsControl);

    /// <summary>The stages in order. Replace the list to update it (a percent change is a new list too).</summary>
    public IReadOnlyList<StageStep>? Steps
    {
        get => GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    /// <summary>What a screen reader hears: the current stage, or that every stage is done, or where the job stopped.</summary>
    public string Announcement { get; private set; } = string.Empty;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != StepsProperty) return;
        ItemsSource = Steps;
        var announcement = AnnouncementFor(Steps);
        if (announcement == Announcement) return;
        Announcement = announcement;
        AutomationProperties.SetName(this, announcement);
    }

    /// <summary>The stage a screen reader hears, without the percent (so it is announced once per stage).</summary>
    internal static string AnnouncementFor(IReadOnlyList<StageStep>? steps)
    {
        if (steps is null || steps.Count == 0) return string.Empty;
        var count = steps.Count;
        string Position(int i) => string.Create(CultureInfo.CurrentCulture, $"stage {i + 1} of {count}");
        var failed = steps.Select((s, i) => (s, i)).FirstOrDefault(x => x.s.IsFailed);
        if (failed.s is not null) return $"Stopped at {failed.s.Name}, {Position(failed.i)}";
        var running = steps.Select((s, i) => (s, i)).FirstOrDefault(x => x.s.IsRunning);
        if (running.s is not null) return $"{running.s.Name}, {Position(running.i)}";
        if (steps.All(s => s.IsDone)) return string.Create(CultureInfo.CurrentCulture, $"All {count} stages done");
        var next = steps.Select((s, i) => (s, i)).First(x => !x.s.IsDone);
        return $"Waiting for {next.s.Name}, {Position(next.i)}";
    }
}
