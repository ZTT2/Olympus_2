using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Training;
using Olympus_2.Services;
using Olympus_2.ViewModels.SimPhysics;

namespace Olympus_2.ViewModels;

/// <summary>
/// Two small read-only training hooks of the testing dialog. A practice test (SPH.02): Sim Physics opens the dialog as a trial run on a
/// simulated unit (nothing is saved) with a <see cref="PracticeCheck"/>, and Score Me scores the results against the simulation's truth.
/// The competency list (SPH.10): beside a supervised trainee's testing, the trainee's competencies (signed, drills passed, open); an
/// account hides it with Hide, and turns it on again on the Sim Physics Competencies tab.
/// </summary>
public partial class TestSessionEditorViewModel
{
    /// <summary>The testing-layout flag of the competency list beside a trainee's testing (on unless hidden).</summary>
    public const string CompetencyListSetting = "TraineeCompetencies";

    /// <summary>The practice test's truth when Sim Physics opened this dialog as a practice test (always a trial run); null otherwise.</summary>
    public PracticeCheck? Practice { get; init; }

    public bool IsPractice => IsTrial && Practice is not null;

    /// <summary>The title of a trial run: a practice test says so.</summary>
    private string TrialTitle => Practice is not null ? "Practice test: nothing is saved" : "Trial run: nothing is saved";

    public string PracticeTitle => Practice?.Title ?? string.Empty;

    public IReadOnlyList<string> PracticeNotes => Practice?.Notes ?? [];

    public bool HasPracticeNotes => PracticeNotes.Count > 0;

    /// <summary>The scores once Score Me ran (empty before).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPracticeScored), nameof(CanScorePractice))]
    private IReadOnlyList<PracticeScore> _practiceScores = [];

    [ObservableProperty] private string? _practiceResultText;

    public bool IsPracticeScored => PracticeScores.Count > 0;

    public bool CanScorePractice => IsPractice && !IsPracticeScored;

    /// <summary>Score Me: the dialog's results against the truth, the total, then what the unit really had. Once per practice test.</summary>
    [RelayCommand]
    private void ScorePractice()
    {
        if (!CanScorePractice || Practice is not { } practice) return;
        var scores = PracticeTests.Score(practice.Truths, Tests.Select(t => t.ToResult()).ToList());
        var total = PracticeTests.Total(scores);
        PracticeResultText = string.Create(CultureInfo.CurrentCulture, $"Score {total:0} %. What the unit had: {practice.Reveal}");
        PracticeScores = scores;
        practice.Scored?.Invoke(total);
    }

    private TraineeCompetencyList? _traineeList;
    private bool _traineeListRead;

    /// <summary>The supervised trainee's list for this testing (read once, when first shown); null when this is not a trainee's testing.</summary>
    public TraineeCompetencyList? TraineeList
    {
        get
        {
            if (_traineeListRead) return _traineeList;
            _traineeListRead = true;
            if (IsTrial) return null;
            try
            {
                _traineeList = TraineeCompetencies.Read(GlobalConfig.currentUser, Physicist);
            }
            catch (Microsoft.Data.Sqlite.SqliteException e)
            {
                LogService.Warn("The trainee's competency list could not be read.", e);
            }

            return _traineeList;
        }
    }

    public string TraineeListSummary => TraineeList?.Summary ?? string.Empty;

    /// <summary>The list's rows (the Sim Physics rows, shown here without Sign off: signing stays on the Competencies tab).</summary>
    public IReadOnlyList<CompetencyRow> TraineeListRows => TraineeList?.Statuses.Select(s => new CompetencyRow(s, "Sign off on the Sim Physics page", _ => { })).ToList()
                                                          ?? [];

    /// <summary>True when the competency list shows: a supervised trainee's testing, and the account has not hidden it.</summary>
    public bool ShowsTraineeList => TraineeList is not null && TestingLayoutStore.LoadFlag(CompetencyListSetting, true);

    /// <summary>Hide: the account no longer sees the list beside testing (the Sim Physics Competencies tab turns it on again).</summary>
    [RelayCommand]
    private void HideTraineeList()
    {
        TestingLayoutStore.SaveFlag(CompetencyListSetting, false);
        OnPropertyChanged(nameof(ShowsTraineeList));
    }
}
