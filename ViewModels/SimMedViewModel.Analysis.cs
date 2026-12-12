using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Plan › Runs across saved runs: two runs side by side by expectation (SMD.05, the shared compare table) and one trainee's
/// profile (SMD.06): runs attended, roles, time to the key actions and expectations missed more than once. Only the runs this
/// account may see count (<see cref="SimMedStore.Runs()"/>).
/// </summary>
public sealed partial class SimMedViewModel
{
    [ObservableProperty] private SavedRunRow? _compareRunA;
    [ObservableProperty] private SavedRunRow? _compareRunB;

    /// <summary>The comparison shown; null before Compare.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasRunComparison))]
    private CompareTableViewModel? _runComparison;

    public bool HasRunComparison => RunComparison is not null;

    [ObservableProperty] private string _analysisMessage = string.Empty;

    /// <summary>Compares the two chosen runs (a different scenario is allowed; its expectations simply have no partner).</summary>
    [RelayCommand]
    private void CompareRuns()
    {
        if (CompareRunA is null || CompareRunB is null || CompareRunA.Id == CompareRunB.Id)
        {
            AnalysisMessage = "Choose two different runs.";
            return;
        }
        var runs = new[] { CompareRunA.Id, CompareRunB.Id }.Select(SimMedStore.Run).OfType<SimRunRecord>().ToList();
        if (runs.Count < 2)
        {
            AnalysisMessage = SimMedStore.NotFoundMessage;
            return;
        }
        var (items, fields) = SimRunAnalysis.Compare(runs);
        RunComparison = new CompareTableViewModel(items, fields);
        AnalysisMessage = runs[0].ScenarioName == runs[1].ScenarioName ? string.Empty : "The two runs are of different scenarios.";
    }

    // ------------------------------------------------------------------ trainee profile (SMD.06)

    /// <summary>The trainees of the saved runs.</summary>
    public ObservableCollection<TraineeChoice> TraineeChoices { get; } = [];

    [ObservableProperty] private TraineeChoice? _selectedTraineeChoice;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTraineeProfile))]
    private TraineeProfile? _traineeProfile;

    public bool HasTraineeProfile => TraineeProfile is not null;

    /// <summary>The profile's lines, by section, for the panel.</summary>
    public ObservableCollection<string> ProfileRoles { get; } = [];
    public ObservableCollection<string> ProfileTimes { get; } = [];
    public ObservableCollection<string> ProfileMissed { get; } = [];
    public ObservableCollection<string> ProfileRuns { get; } = [];

    [ObservableProperty] private string _profileSummary = string.Empty;

    /// <summary>Called after the saved runs change: the trainee list follows them.</summary>
    private void RefreshTraineeChoices()
    {
        var keep = SelectedTraineeChoice?.Key;
        TraineeChoices.Clear();
        foreach (var (key, name) in SimRunAnalysis.Trainees(SavedRuns.Select(r => r.Run))) TraineeChoices.Add(new TraineeChoice(key, name));
        SelectedTraineeChoice = TraineeChoices.FirstOrDefault(t => t.Key == keep);
    }

    [RelayCommand]
    private void ShowTraineeProfile()
    {
        if (SelectedTraineeChoice is not { } choice)
        {
            AnalysisMessage = "Choose a trainee.";
            return;
        }
        var runs = SavedRuns.Where(r => r.Run.Trainees.Any(t => SimRunAnalysis.TraineeKey(t) == choice.Key))
            .Select(r => SimMedStore.Run(r.Id)).OfType<SimRunRecord>().ToList();
        var profile = SimRunAnalysis.Profile(choice.Key, runs);
        TraineeProfile = profile;
        Fill(ProfileRoles, profile.Roles.Select(r => $"{r.Role}: {r.Runs} run{(r.Runs == 1 ? "" : "s")}"));
        Fill(ProfileTimes, profile.TimeToActions.Select(t => $"{t.Action}: {SimMedText.Clock(t.AverageSeconds)} on average ({t.Runs})"));
        Fill(ProfileMissed, profile.RecurringMissed.Select(m => $"{m.Expectation}: missed in {m.Missed} runs"));
        Fill(ProfileRuns, profile.RunTitles);
        ProfileSummary = $"{profile.Name}: {profile.RunCount} run{(profile.RunCount == 1 ? "" : "s")}"
                         + (profile.RecurringMissed.Count == 0 ? ", no expectation missed more than once." : ".");
        AnalysisMessage = string.Empty;
    }

    private static void Fill(ObservableCollection<string> target, IEnumerable<string> lines)
    {
        target.Clear();
        foreach (var l in lines) target.Add(l);
    }
}
