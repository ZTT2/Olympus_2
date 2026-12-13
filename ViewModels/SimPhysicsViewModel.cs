using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Training;
using Olympus_2.ViewModels.SimPhysics;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Sim Physics page (sidebar Education and training › Sim Physics; administrators, physicists and trainees): a training bench for
/// physics tasks. Tabs: Cases (case file first, service engineer questions, the part picture, the case builder; SPH.03, 13, 15, 16, 17),
/// Drills (ROI placement, what drift looks like, dose, shielding barrier, test-equipment mistakes, report writing; SPH.04–09), QC Bench
/// (SPH.02), Room Survey (SPH.19), Flashcards (SPH.11) and Competencies (SPH.10). Every finished drill is recorded for the signed-in
/// account toward its competencies.
/// </summary>
public sealed partial class SimPhysicsViewModel : PageViewModel
{
    public const string Lead = "A training bench for physics tasks: cases, drills, a QC bench, a room survey, flashcards and competency sign-off.";

    /// <summary>The drill names in the Drills tab's list, in order.</summary>
    public static IReadOnlyList<string> DrillNames { get; } =
        ["ROI placement", "What drift looks like", "Dose calculations", "Shielding barrier", "Test-equipment mistakes", "Report writing"];

    public SimPhysicsViewModel() : this(null)
    {
    }

    /// <param name="seed">The seed of each new question, room or bench (tests pass a fixed one); random when null.</param>
    public SimPhysicsViewModel(Func<int>? seed)
    {
        PageName = ApplicationPageNames.SimPhysics;
        Toast = new ToastManager();
        var next = seed ?? (() => Random.Shared.Next(1, 100_000));
        Cases = new CasesTabViewModel(Notify);
        Cases.CaseAnswered += right => Finished(DrillKinds.Case, right ? 100 : 0, right);
        Roi = new RoiDrillViewModel(Finished);
        Drift = new DriftDrillViewModel();
        Dose = new DoseDrillViewModel(Finished, next);
        Barrier = new BarrierDrillViewModel(Finished, next);
        Meter = new MeterDrillViewModel(Finished);
        Report = new ReportDrillViewModel(Finished);
        Bench = new BenchViewModel(Finished, next) { OpenPractice = OpenPracticeTest };
        Survey = new SurveyViewModel(Finished, next);
        Flashcards = new FlashcardsViewModel();
        Competencies = new CompetenciesViewModel(Notify);
    }

    [ObservableProperty] private ToastManager _toast;
    protected override ToastManager? Toasts => Toast;

    public CasesTabViewModel Cases { get; }
    public RoiDrillViewModel Roi { get; }
    public DriftDrillViewModel Drift { get; }
    public DoseDrillViewModel Dose { get; }
    public BarrierDrillViewModel Barrier { get; }
    public MeterDrillViewModel Meter { get; }
    public ReportDrillViewModel Report { get; }
    public BenchViewModel Bench { get; }
    public SurveyViewModel Survey { get; }
    public FlashcardsViewModel Flashcards { get; }
    public CompetenciesViewModel Competencies { get; }

    /// <summary>The tab on screen: 0 Cases, 1 Drills, 2 QC Bench, 3 Room Survey, 4 Flashcards, 5 Competencies.</summary>
    [ObservableProperty] private int _selectedTab;

    /// <summary>The drill on screen in the Drills tab (index into <see cref="DrillNames"/>).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsRoi), nameof(ShowsDrift), nameof(ShowsDose), nameof(ShowsBarrier), nameof(ShowsMeter), nameof(ShowsReport))]
    private int _selectedDrill;

    public bool ShowsRoi => SelectedDrill == 0;
    public bool ShowsDrift => SelectedDrill == 1;
    public bool ShowsDose => SelectedDrill == 2;
    public bool ShowsBarrier => SelectedDrill == 3;
    public bool ShowsMeter => SelectedDrill == 4;
    public bool ShowsReport => SelectedDrill == 5;

    /// <summary>Opens a case on the Cases tab (SPH.01, from a failed test). False when no case has the key.</summary>
    public bool OpenCase(string caseKey)
    {
        if (!Cases.Select(caseKey)) return false;
        SelectedTab = 0;
        return true;
    }

    private void Notify(string title, string message, bool success) => NotifyUser(title, message, success);

    private void Finished(string drill, double score, bool passed)
    {
        try
        {
            Models.Training.Competencies.RecordForCurrentUser(drill, score, passed);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Error("Sim Physics: record drill", e);
        }

        Competencies.Refresh();
    }

    [RelayCommand]
    private void NewCase()
    {
        SelectedTab = 0;
        Cases.NewCaseCommand.Execute(null);
    }
}
