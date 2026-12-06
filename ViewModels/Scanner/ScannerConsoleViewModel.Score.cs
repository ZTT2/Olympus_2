using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus_2.ViewModels.Scanner;

// The scan's score (D270): positioning, range, contrast timing and dose, as the console had them when the scan started.
public sealed partial class ScannerConsoleViewModel
{
    /// <summary>The score of the last scan, or null before one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScore), nameof(ScoreText), nameof(ScoreParts))]
    private ScanScore? _score;

    public bool HasScore => Score is not null;
    public string ScoreText => Score is { } s ? $"{s.Total} / {s.Max}" : string.Empty;
    public IReadOnlyList<ScanScorePart> ScoreParts => Score?.Parts ?? [];

    /// <summary>Keeps a finished scan's score (the tab writes it to the score history); null: not kept (tests).</summary>
    public Action<ScannerConsoleViewModel, ScanScore>? KeepScore { get; set; }

    /// <summary>The score of a scan started now.</summary>
    public ScanScore ScoreNow()
    {
        var (head, foot) = TargetSpan();
        var given = CanUseContrast && UseContrast;
        var score = ScanScoring.Score(new ScanScoreInput(
            CtTable.CentringErrorMm(Spec, CentringPatient, State),
            PositionWarning is not null,
            head, foot, RangeHeadMm, RangeFootMm,
            CanUseContrast ? StudyPhase : ContrastPhase.NonContrast,
            given ? ScanPhase : ContrastPhase.NonContrast,
            given,
            IsAboveDoseLevel)
        {
            TopogramHeadMm = HasTopogram ? TopogramHeadMm : null,
            TopogramFootMm = HasTopogram ? TopogramFootMm : null,
            HeadEndMm = RegionSpan(BodyRegion.Head).Foot,
        });
        return SafetyNow() is { } safety ? new ScanScore([.. score.Parts, safety]) : score;
    }
}
