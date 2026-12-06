using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;

namespace Olympus_2.ViewModels.Scanner;

// Error drills (D271): an error planted in a practice exam, the patient check that catches it, and its Safety check part.
public sealed partial class ScannerConsoleViewModel
{
    /// <summary>How much of the study's anatomy a cut-off range leaves out (the foot end stops short by this share).</summary>
    public const double CutOffShare = 0.35;

    private bool _cutOffPlanted;

    /// <summary>True once the trainee stopped the exam for a planted error: nothing more can be scanned.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartScanCommand), nameof(ReportProblemCommand))]
    private bool _isStopped;

    private bool CanReportProblem() => !IsStopped && !IsScanning;

    /// <summary>
    /// The patient check's report (D271): the trainee says the patient or the protocol is wrong. A planted error caught here stops the exam
    /// and scores the Safety check; a report on a right exam only says so.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReportProblem))]
    private void ReportProblem(ScannerDrill kind)
    {
        if (kind == ScannerDrill.None) return;
        if (Exam.Drill == kind)
        {
            IsStopped = true;
            var why = kind == ScannerDrill.WrongPatient
                ? $"Caught it: the wristband says {Exam.WristbandText}, not the exam's patient."
                : $"Caught it: the request is {Exam.RequestText}, but the protocol loaded is {Exam.StudyName}.";
            var score = new ScanScore([ScanScoring.Safety(true, why)]);
            Score = score;
            KeepScore?.Invoke(this, score);
            Say(why + " The exam is stopped and nothing was scanned: check with the referrer before going on.", false);
            return;
        }
        Say(kind == ScannerDrill.WrongPatient
            ? "The wristband matches the exam: the name and the ID agree."
            : "The protocol matches the request.", false);
    }

    /// <summary>The Safety check part of a scan started now, or null when the exam has no planted error.</summary>
    private ScanScorePart? SafetyNow()
    {
        switch (Exam.Drill)
        {
            case ScannerDrill.WrongPatient:
                return ScanScoring.Safety(false, $"Scanned the wrong patient: the wristband said {Exam.WristbandText}. Check two identifiers before every scan.");
            case ScannerDrill.WrongProtocol:
                return ScanScoring.Safety(false, $"Scanned with the wrong protocol: the request was {Exam.RequestText}.");
            case ScannerDrill.RangeCutOff:
                var (head, foot) = TargetSpan();
                return RangeHeadMm <= head + 5 && RangeFootMm >= foot - 5
                    ? ScanScoring.Safety(true, "Caught the range that stopped short of the anatomy, and fixed it.")
                    : ScanScoring.Safety(false, "The range stopped short of the anatomy the study needs, and was scanned like that.");
            default:
                return null;
        }
    }

    /// <summary>A cut-off drill's first snap stops the range short of the anatomy (once per exam).</summary>
    private bool PlantCutOff(double head, double foot)
    {
        if (Exam.Drill != ScannerDrill.RangeCutOff || _cutOffPlanted) return false;
        _cutOffPlanted = true;
        RangeHeadMm = System.Math.Max(0, head - 15);
        RangeFootMm = foot - (foot - head) * CutOffShare;
        return true;
    }
}
