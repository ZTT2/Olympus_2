using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>Where the console's run is: what the header's one Primary does next (SMD-01).</summary>
public enum SimMedRunStage { Idle, Running, Saved }

/// <summary>
/// The console header (SMD-01, SMD-02): the lead that names the scenario and phase, the one Primary that follows the run
/// (Start Scenario, End and Save Run, Debrief) and the workspace keys (Ctrl+1 to Ctrl+6).
/// </summary>
public sealed partial class SimMedViewModel
{
    /// <summary>The Primary's key, shown in its tooltip and bound by the page's view.</summary>
    public const string RunPrimaryKey = "Ctrl+Shift+Enter";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(RunPrimaryText), nameof(RunPrimaryIcon), nameof(RunPrimaryTip))]
    private SimMedRunStage _runStage;

    /// <summary>The run End and Save Run saved last; Debrief opens it.</summary>
    internal int? LastSavedRunId { get; private set; }

    public string RunPrimaryText => RunStage switch
    {
        SimMedRunStage.Running => "End and Save Run",
        SimMedRunStage.Saved => "Debrief",
        _ => "Start Scenario",
    };

    public LucideIconKind RunPrimaryIcon => RunStage switch
    {
        SimMedRunStage.Running => LucideIconKind.Square,
        SimMedRunStage.Saved => LucideIconKind.FileText,
        _ => LucideIconKind.Play,
    };

    public string RunPrimaryTip => RunStage switch
    {
        SimMedRunStage.Running => $"Save the run so far and end it ({RunPrimaryKey})",
        SimMedRunStage.Saved => $"Open the saved run in Plan, Review: the debrief PDF and the events CSV ({RunPrimaryKey})",
        _ => $"Start the scenario chosen in Prepare: {SelectedScenario.Name} ({RunPrimaryKey})",
    };

    /// <summary>The header's lead: the scenario and phase while one runs, else what the page is for.</summary>
    public string HeaderLead => HasScenario && RunStage == SimMedRunStage.Running ? $"{ScenarioName} · {PhaseText}" : Lead;

    partial void OnHasScenarioChanged(bool value) => OnPropertyChanged(nameof(HeaderLead));
    partial void OnScenarioNameChanged(string value) => OnPropertyChanged(nameof(HeaderLead));
    partial void OnPhaseTextChanged(string value) => OnPropertyChanged(nameof(HeaderLead));

    partial void OnRunStageChanged(SimMedRunStage value)
    {
        OnPropertyChanged(nameof(HeaderLead));
        OnPropertyChanged(nameof(IsConsoleDark));
        OnPropertyChanged(nameof(ConsoleTheme));
    }

    /// <summary>The header's Primary: start a scenario, end and save the run, or open its debrief.</summary>
    [RelayCommand]
    private void RunPrimary()
    {
        switch (RunStage)
        {
            case SimMedRunStage.Running: EndAndSaveRun(); break;
            case SimMedRunStage.Saved: Debrief(); break;
            default: StartScenario(); break;
        }
    }

    /// <summary>Saves the run and ends it: the idle lock is free again and the Primary becomes Debrief.</summary>
    [RelayCommand]
    private void EndAndSaveRun()
    {
        if (IsDisposed || SaveCurrentRun() is not { } id) return;   // RunMessage says why
        LastSavedRunId = id;
        MarkScenarioRunning(false);
        RunStage = SimMedRunStage.Saved;
        OpenRunSummary(id);   // SMD-09: the end-of-run summary in a side sheet
    }

    /// <summary>Opens the run just saved in Plan, Review; the Primary goes back to Start Scenario.</summary>
    [RelayCommand]
    private void Debrief()
    {
        if (IsDisposed) return;
        if (LastSavedRunId is { } id && SavedRuns.FirstOrDefault(r => r.Id == id) is { } row) ReviewRun(row);
        else PlanView = SimMedPlanView.Runs;
        Workspace = SimMedWorkspace.Plan;
        RunStage = SimMedRunStage.Idle;
    }

    /// <summary>Ctrl+1 to Ctrl+6: Prepare, Run, Treat, Imaging, Assess, Plan.</summary>
    [RelayCommand]
    private void ShowWorkspace(string? index)
    {
        if (int.TryParse(index, out var i) && i >= 0 && i <= (int)SimMedWorkspace.Plan) Workspace = (SimMedWorkspace)i;
    }

    /// <summary>Esc: closes the Resus bay sheet (only while it is open, so Esc keeps its meaning elsewhere).</summary>
    [RelayCommand(CanExecute = nameof(IsBayOpen))]
    private void CloseBay() => IsBayOpen = false;

    // ------------------------------------------------------------------ the monitor's state (SMD-10)

    /// <summary>True while the patient monitor window fills its screen (set by the page's view).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(MonitorPillText), nameof(MonitorPillTone))]
    private bool _isMonitorFullScreen;

    /// <summary>What the students see, as a pill beside Show Monitor: full screen, in a window, or closed.</summary>
    public string MonitorPillText => !IsMonitorOpen ? "Monitor closed" : IsMonitorFullScreen ? "Monitor full screen" : "Monitor in a window";

    public string MonitorPillTone => !IsMonitorOpen ? "Bad" : IsMonitorFullScreen ? "Ok" : "Info";

    /// <summary>"Pop Out" in the header's menu, with how many panels are out ("Pop Out (2 out)").</summary>
    public string PopOutMenuText => HasPoppedOut ? $"Pop Out ({PoppedOutText} out)" : "Pop Out";

    // ------------------------------------------------------------------ dark console while live (SMD-06)

    /// <summary>The page turns dark while a scenario runs (a display setting of this installation, on by default).</summary>
    public bool DarkConsoleWhileLive
    {
        get => Services.UiScaleService.Settings.SimMedDarkWhileLive;
        set
        {
            if (Services.UiScaleService.Settings.SimMedDarkWhileLive == value) return;
            Services.UiScaleService.Settings.SimMedDarkWhileLive = value;
            Services.UiScaleService.Save();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsConsoleDark));
            OnPropertyChanged(nameof(ConsoleTheme));
        }
    }

    /// <summary>The page shows in the dark theme: a scenario runs and <see cref="DarkConsoleWhileLive"/> is on.</summary>
    public bool IsConsoleDark => DarkConsoleWhileLive && RunStage == SimMedRunStage.Running;

    /// <summary>The page's theme: dark while live, else the app's own.</summary>
    public Avalonia.Styling.ThemeVariant ConsoleTheme => IsConsoleDark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Default;
}
