using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// The team's orders and questions beyond drugs and interventions: labs and blood gases (SMD.02), the 12-lead ECG (SMD.03),
/// the imaging dose tally with its ALARA prompt (SMD.10) and the screening before CT with contrast or MR (SMD.11), the patient
/// and family questions (SMD.08) and the SBAR handover (SMD.07). Everything goes on the event log, so it is saved with the run.
/// </summary>
public sealed partial class SimMedViewModel
{
    // ------------------------------------------------------------------ labs (SMD.02)

    public IReadOnlyList<LabTest> LabChoices => LabTests.All;

    [ObservableProperty] private LabTest _selectedLab = LabTests.All[0];

    /// <summary>The labs ordered in this run, newest first, with their state.</summary>
    public ObservableCollection<LabOrderRow> LabOrders { get; } = [];

    public bool HasLabOrders => LabOrders.Count > 0;

    /// <summary>Orders the chosen lab: the result comes back after its turnaround, read from the patient at that moment.</summary>
    [RelayCommand]
    private void OrderLab(LabTest? test)
    {
        test ??= SelectedLab;
        if (IsDisposed) return;
        var row = new LabOrderRow(test, Physiology.Seconds);
        LabOrders.Insert(0, row);
        OnPropertyChanged(nameof(HasLabOrders));
        Physiology.Record("Lab ordered: " + test.Name, SimEventKind.Note, SimEventLane.C, test.Key);
        Physiology.Schedule(test.TurnaroundSeconds, "Result: " + test.Name, p =>
        {
            row.Result = LabTests.Result(test, p);
            p.Record($"Result {test.Name}: {row.Result}", SimEventKind.Assessed, SimEventLane.C);
        }, log: false);
        Tick();
    }

    /// <summary>Called every tick: the "due in" countdown of each lab still out.</summary>
    private void RefreshLabs()
    {
        foreach (var row in LabOrders.Where(r => r.Result is null)) row.Update(Physiology.Seconds);
    }

    // ------------------------------------------------------------------ 12-lead ECG (SMD.03)

    /// <summary>The last 12-lead taken; null before the first.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTwelveLead))]
    private TwelveLeadEcg? _twelveLead;

    [ObservableProperty] private string _twelveLeadTime = string.Empty;

    public bool HasTwelveLead => TwelveLead is not null;

    /// <summary>The team's reading of the 12-lead, logged as a decision.</summary>
    [ObservableProperty] private string _twelveLeadReading = string.Empty;

    /// <summary>Takes a 12-lead of the patient now (rhythm, rate, ischaemia) and logs it for the debrief.</summary>
    [RelayCommand]
    private void TakeTwelveLead()
    {
        if (IsDisposed) return;
        var p = Physiology;
        var inferior = p.ComplicationsUnderWay.Any(c => c.Kind == ComplicationKind.InferiorStemi && c.IsActive);
        TwelveLead = TwelveLeadEcg.Record(p.Rhythm, p.Current.HeartRate, p.Morphology, inferior);
        TwelveLeadTime = SimMedText.Clock(p.Seconds);
        p.Record("12-lead ECG: " + TwelveLead.Interpretation, SimEventKind.Assessed, SimEventLane.C, SimActions.TwelveLeadKey);
        Tick();
    }

    /// <summary>Logs the team's reading of the 12-lead as a decision.</summary>
    [RelayCommand]
    private void LogTwelveLeadReading()
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(TwelveLeadReading)) return;
        Physiology.RecordDecision("12-lead read as: " + TwelveLeadReading.Trim());
        TwelveLeadReading = string.Empty;
        Tick();
    }

    // ------------------------------------------------------------------ imaging dose and screening (SMD.10, SMD.11)

    /// <summary>The screening the chosen study needs for this patient (SMD.11), one tick box each.</summary>
    public ObservableCollection<ScreeningRow> Screening { get; } = [];

    public bool NeedsScreening => Screening.Count > 0;

    /// <summary>The studies ordered in this run with their dose (SMD.10).</summary>
    public ObservableCollection<string> DoseLines { get; } = [];

    [ObservableProperty] private string _doseTotalText = "No imaging dose yet";

    private int _doseCount;

    /// <summary>The tally passed the ALARA prompt's line (a repeat CT or a high total).</summary>
    [ObservableProperty] private bool _isImagingDoseHigh;

    /// <summary>The dose of the chosen study, shown before it is sent.</summary>
    public string SelectedStudyDoseText => "Typical effective dose: " + ImagingSafety.DoseText(ImagingSafety.EffectiveDoseMsv(SelectedStudy));

    partial void OnSelectedStudyChanged(ImagingStudy value) => RefreshScreening();

    private void RefreshScreening()
    {
        Screening.Clear();
        foreach (var check in ImagingSafety.Required(SelectedStudy, Physiology.Patient)) Screening.Add(new ScreeningRow(check));
        OnPropertyChanged(nameof(NeedsScreening));
        OnPropertyChanged(nameof(SelectedStudyDoseText));
    }

    /// <summary>
    /// Before the order goes: each screening answer the team gave is logged (met), each skipped one is logged as a warning and
    /// scores Missed; then the ALARA prompt when this order is a repeat CT or takes the total too high.
    /// </summary>
    private void BeforeImagingOrder(ImagingStudy study)
    {
        foreach (var row in Screening)
            if (row.IsDone) Physiology.Record($"Screened before {study.Name}: {row.Name}", SimEventKind.Assessed, SimEventLane.E, ImagingSafety.Key(row.Check));
            else Physiology.Record($"Not screened before {study.Name}: {row.Name}", SimEventKind.Warning, SimEventLane.E);
        var before = Physiology.ImagingOrders.Where(o => o.OrderedAt >= _recorder.StartSeconds).Select(o => o.Study).ToList();
        if (ImagingSafety.AlaraPrompt(study, before) is { } alara) Physiology.Record(alara, SimEventKind.Warning, SimEventLane.E);
        foreach (var row in Screening) row.IsDone = false;
    }

    private void RefreshDose()
    {
        var ordered = Physiology.ImagingOrders.Where(o => o.OrderedAt >= _recorder.StartSeconds).Select(o => o.Study).ToList();
        if (ordered.Count == _doseCount) return;
        _doseCount = ordered.Count;
        var (lines, total) = ImagingSafety.Tally(ordered);
        DoseLines.Clear();
        foreach (var (study, msv) in lines) DoseLines.Add($"{study} · {ImagingSafety.DoseText(msv)}");
        var cts = ordered.Count(s => s.Modality == "CT");
        DoseTotalText = ordered.Count == 0 ? "No imaging dose yet"
            : $"Total {ImagingSafety.DoseText(total)}" + (cts >= 2 ? $" · {cts} CTs" : "");
        IsImagingDoseHigh = cts >= 2 || total >= ImagingSafety.HighTotalMsv;
    }

    /// <summary>The expectations of the run so far: the scenario's, then the imaging screening (SMD.11).</summary>
    private IReadOnlyList<ExpectationResult> LiveExpectations()
    {
        var p = Physiology;
        var screening = ImagingSafety.Expectations(p.Events.Where(e => e.Seconds >= _recorder.StartSeconds).ToList(), p.Patient);
        return screening.Count == 0 ? p.Expectations() : [.. p.Expectations(), .. screening];
    }

    // ------------------------------------------------------------------ imaging suite safety actions (SMD.18)

    public IReadOnlyList<SuiteAction> SuiteActions => ImagingSuite.Actions;

    /// <summary>Logs a CT or MR suite safety action (stop the scan, clear zone IV, quench...): scenarios move on and score it.</summary>
    [RelayCommand]
    private void DoSuiteAction(SuiteAction? action)
    {
        if (action is null || IsDisposed) return;
        Physiology.Record(action.Name, SimEventKind.Note, SimEventLane.Other, action.Key);
        Tick();
    }

    // ------------------------------------------------------------------ patient and family questions (SMD.08)

    /// <summary>The running scenario's questions (or the chosen one's before a start), each released once with one click.</summary>
    public ObservableCollection<QuestionRow> PatientQuestions { get; } = [];

    public bool HasPatientQuestions => PatientQuestions.Count > 0;

    private Scenario? _questionsFor;

    private void RefreshQuestions()
    {
        var scenario = Physiology.Scenario?.Scenario ?? SelectedScenario;
        if (ReferenceEquals(scenario, _questionsFor)) return;
        _questionsFor = scenario;
        PatientQuestions.Clear();
        foreach (var q in scenario.Questions ?? []) PatientQuestions.Add(new QuestionRow(q, ReleaseAnswer));
        OnPropertyChanged(nameof(HasPatientQuestions));
    }

    private void ReleaseAnswer(QuestionRow row)
    {
        if (IsDisposed) return;
        row.IsReleased = true;
        Physiology.Record($"Asked \"{row.Question}\": {row.Answer}", SimEventKind.Assessed, SimEventLane.Other);
        Tick();
    }

    // ------------------------------------------------------------------ SBAR handover (SMD.07)

    [ObservableProperty] private string _handoverSituation = string.Empty;
    [ObservableProperty] private string _handoverBackground = string.Empty;
    [ObservableProperty] private string _handoverAssessment = string.Empty;
    [ObservableProperty] private string _handoverRecommendation = string.Empty;

    /// <summary>What the check found: each item with whether the handover mentions it.</summary>
    public ObservableCollection<HandoverItem> HandoverItems { get; } = [];

    [ObservableProperty] private string _handoverSummary = string.Empty;

    /// <summary>Logs the handover and checks it against the log: vitals, treatments given and results still pending.</summary>
    [RelayCommand]
    private void CheckHandover()
    {
        if (IsDisposed) return;
        var sbar = new SbarHandover(HandoverSituation, HandoverBackground, HandoverAssessment, HandoverRecommendation);
        if (sbar.IsEmpty)
        {
            HandoverSummary = "Type the team's handover first.";
            return;
        }
        var events = Physiology.Events.Where(e => e.Seconds >= _recorder.StartSeconds).ToList();
        var pending = LabOrders.Where(l => l.Result is null).Select(l => l.Name)
            .Concat(Physiology.ImagingOrders.Where(o => o.OrderedAt >= _recorder.StartSeconds
                                                        && o.Status is ImagingOrderStatus.Ordered or ImagingOrderStatus.OnTable).Select(o => o.Study.Name));
        var items = HandoverCheck.Check(sbar, events, pending);
        HandoverItems.Clear();
        foreach (var i in items) HandoverItems.Add(i);
        HandoverSummary = HandoverCheck.Summary(items);
        Physiology.Record("Handover (SBAR): " + sbar, SimEventKind.TeamDecision, SimEventLane.Decisions);
        Physiology.Record("Handover check: " + HandoverSummary);
        Tick();
    }

    /// <summary>A scenario start: labs, the 12-lead, the handover and the questions start fresh.</summary>
    private void ResetOrdersForRun()
    {
        LabOrders.Clear();
        OnPropertyChanged(nameof(HasLabOrders));
        TwelveLead = null;
        TwelveLeadTime = string.Empty;
        HandoverSituation = HandoverBackground = HandoverAssessment = HandoverRecommendation = string.Empty;
        HandoverItems.Clear();
        HandoverSummary = string.Empty;
        _questionsFor = null;
        _doseCount = -1;
        RefreshDose();
        RefreshScreening();
    }

    /// <summary>Called by every tick.</summary>
    private void TickOrders()
    {
        RefreshLabs();
        RefreshDose();
        RefreshQuestions();
    }
}
