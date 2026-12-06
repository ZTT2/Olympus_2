using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms.Voxel;

namespace Olympus_2.ViewModels.Scanner;

/// <summary>A slice thickness the scan-range card offers.</summary>
public sealed record ScannerSliceOption(string Label, double Mm)
{
    public override string ToString() => Label;
}

// The topogram and the scan range planned on it (D260).
public sealed partial class ScannerConsoleViewModel
{
    /// <summary>The height (cm) the whole-body phantom stands for: its distances are scaled by the patient's height over this.</summary>
    public const double PhantomReferenceHeightCm = 165;

    /// <summary>The height (cm) the male whole-body phantom stands for (D261).</summary>
    public const double ManPhantomReferenceHeightCm = 175;

    /// <summary>The reference height of this exam's phantom, cm.</summary>
    public double ReferenceHeightCm => Exam.Female ? PhantomReferenceHeightCm : ManPhantomReferenceHeightCm;

    private readonly Func<CancellationToken, CtVoxelVolume?>? _phantom;

    /// <summary>The topogram on screen, or null before one is taken.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTopogram))]
    private TopogramImage? _topogram;

    /// <summary>The topogram row of the patient's vertex.</summary>
    public double VertexRow { get; private set; }

    /// <summary>True while the topogram is being taken.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TakeTopogramCommand))]
    private bool _isTakingTopogram;

    public bool HasTopogram => Topogram is not null;

    /// <summary>The planned range: its head end and foot end as distances from the vertex, mm.</summary>
    [ObservableProperty] private double _rangeHeadMm;
    [ObservableProperty] private double _rangeFootMm;

    public IReadOnlyList<ScannerSliceOption> SliceOptions { get; } =
        CtTechnique.SliceChoices.Select(mm => new ScannerSliceOption(mm.ToString("0.#", CultureInfo.CurrentCulture) + " mm", mm)).ToList();

    [ObservableProperty] private ScannerSliceOption? _selectedSlice;

    [ObservableProperty] private string _rangeText = string.Empty;
    [ObservableProperty] private string _lengthText = string.Empty;
    [ObservableProperty] private string _imagesText = string.Empty;
    [ObservableProperty] private string _scanTimeText = string.Empty;
    [ObservableProperty] private string _ctdiText = string.Empty;
    [ObservableProperty] private string _dlpText = string.Empty;
    [ObservableProperty] private string _rangeCoversText = string.Empty;

    [ObservableProperty] private string _topogramDlpText = string.Empty;
    [ObservableProperty] private string _examDlpText = string.Empty;

    /// <summary>The lateral topogram beside the AP one (both views taken), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLateralTopogram))]
    private TopogramImage? _lateralTopogram;

    public bool HasLateralTopogram => LateralTopogram is not null;

    /// <summary>True when the only view taken is lateral (<see cref="Topogram"/> is then the lateral one).</summary>
    [ObservableProperty] private bool _topogramIsLateral;

    /// <summary>The topogram taken (its views and the length exposed), or null; its dose is part of the exam's.</summary>
    [ObservableProperty] private TopogramPlanSetting? _takenTopogram;

    /// <summary>The topogram's start above the landmark and its length, mm, and its views, as the protocol sets them (changeable).</summary>
    [ObservableProperty] private decimal? _topogramStartMm;
    [ObservableProperty] private decimal? _topogramLengthMm;
    [ObservableProperty] private bool _topogramAp = true;
    [ObservableProperty] private bool _topogramLateral;

    /// <summary>The topogram the next Take topogram takes.</summary>
    public TopogramPlanSetting TopogramSetting
    {
        get
        {
            var b = Protocol?.Topogram ?? TopogramPlanSetting.For(Exam.Region);
            return new TopogramPlanSetting((double)(TopogramStartMm ?? (decimal)b.StartMm),
                Math.Clamp((double)(TopogramLengthMm ?? (decimal)b.LengthMm), 50, 2000), TopogramAp, TopogramLateral);
        }
    }

    private void ApplyTopogramSetting(TopogramPlanSetting s)
    {
        TopogramStartMm = (decimal)s.StartMm;
        TopogramLengthMm = (decimal)s.LengthMm;
        TopogramAp = s.Ap;
        TopogramLateral = s.Lateral;
    }

    /// <summary>The exam's DLP so far and planned: the topogram's and the scan's, mGy·cm.</summary>
    public double ExamDlpMGyCm => Plan.DlpMGyCm + (TakenTopogram?.DlpMGyCm ?? 0);


    /// <summary>Millimetres of patient per topogram pixel along the body.</summary>
    public double MmPerRow => Topogram is { } t ? t.PixelMm * Exam.HeightCm / ReferenceHeightCm : 1;

    /// <summary>The topogram row of a distance from the vertex, and back.</summary>
    public double RowOf(double fromVertexMm) => VertexRow + fromVertexMm / MmPerRow;
    public double FromVertexOfRow(double row) => (row - VertexRow) * MmPerRow;

    /// <summary>The landmark set with Zero, as a distance from the vertex (null before Zero).</summary>
    public double? LandmarkFromVertexMm
    {
        get
        {
            if (State.ZeroHeadMm is not { } zero) return null;
            var vertex = zero - VertexFromTableEndMm;
            var z = -Spec.ExternalLaserOffsetMm;
            return ScannerPatientPositions.IsHeadFirst(GantryPosition) ? vertex - z : Profile.HeightMm - (vertex - z);
        }
    }

    /// <summary>The scan the range would make, in mm from the landmark (+ toward the head).</summary>
    public ScanPlan Plan
    {
        get
        {
            var landmark = LandmarkFromVertexMm ?? 0;
            var technique = Technique.ToScanTechnique(EffectiveDiameterCm);
            return new ScanPlan(landmark - RangeHeadMm, landmark - RangeFootMm, technique);
        }
    }

    private bool CanTakeTopogram() => !IsTakingTopogram;

    /// <summary>
    /// Takes the topogram the protocol sets (D277), from the landmark (Zero first): it starts <see cref="TopogramStartMm"/> above the
    /// landmark and runs <see cref="TopogramLengthMm"/> toward the feet, in the views ticked (AP, lateral or both), then shows it with a
    /// scan range over the study's region. Only that length is exposed (ALARA), and its dose goes into the exam's DLP.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanTakeTopogram))]
    private async Task TakeTopogramAsync()
    {
        if (State.ZeroHeadMm is null || LandmarkFromVertexMm is not { } landmark)
        {
            Say("Set Zero at the landmark first; the topogram starts there.", true);
            return;
        }
        if (_phantom is null)
        {
            Say("No body phantom is set up for this console.", true);
            return;
        }
        var setting = TopogramSetting;
        if (setting.Views == 0)
        {
            Say("Tick AP, lateral or both: the topogram needs a view.", true);
            return;
        }
        IsTakingTopogram = true;
        Say("Taking the topogram…", false);
        _ = BreathHoldAsync(setting.ExposureS, NewBreath());
        try
        {
            var views = await Task.Run<(TopogramImage? Ap, TopogramImage? Lateral)?>(() =>
            {
                if (_phantom(CancellationToken.None) is not { } v) return null;
                var pixel = Math.Max(2.0, Math.Max(Math.Max(v.DxMm, v.DyMm), v.DzMm));
                return (Ap: setting.Ap ? Olympus.Simulation.Geometry.Scanner.Topogram.Project(v, TopogramView.AnteriorPosterior, pixel) : null,
                    Lateral: setting.Lateral ? Olympus.Simulation.Geometry.Scanner.Topogram.Project(v, TopogramView.Lateral, pixel) : null);
            });
            if (views is not { } both)
            {
                Say("The body phantom is not on this computer yet (it downloads with Sim Rad's real phantoms). Try again when it is.", true);
                return;
            }
            var full = both.Ap ?? both.Lateral!;
            var vertex = FindVertexRow(full);
            var mmPerRow = full.PixelMm * Exam.HeightCm / ReferenceHeightCm;
            var first = (int)Math.Floor(vertex + (landmark - setting.StartMm) / mmPerRow);
            var rows = Math.Max(1, (int)Math.Ceiling(setting.LengthMm / mmPerRow));
            var main = full.Rows(first, rows);
            if (main is null)
            {
                Say("The topogram's start and length miss the patient. Check Zero and the topogram's start.", true);
                return;
            }
            var cropFirst = Math.Max(0, first);
            VertexRow = vertex - cropFirst;
            LateralTopogram = both.Ap is not null ? both.Lateral?.Rows(first, rows) : null;
            TopogramIsLateral = both.Ap is null;
            TakenTopogram = setting with { LengthMm = main.Height * mmPerRow };
            Topogram = main;
            SnapToStudy();
            RoomMode = ScannerRoomMode.Topogram;
            if (!IsMessageWarning)
                Say("Topogram taken. Drag the range's edges (or its middle) to cover the anatomy, then check the technique and the dose.", false);
        }
        finally
        {
            IsTakingTopogram = false;
        }
    }

    /// <summary>The topogram's head end and foot end as distances from the vertex, mm (the whole patient before one is taken).</summary>
    public double TopogramHeadMm => Topogram is not null ? Math.Max(0, FromVertexOfRow(0)) : 0;
    public double TopogramFootMm => Topogram is { } t ? Math.Min(Profile.HeightMm, FromVertexOfRow(t.Height - 1)) : Profile.HeightMm;

    /// <summary>Puts the range over the study's region (a little beyond it at each end), inside the topogram; warns when the topogram cut it.</summary>
    [RelayCommand]
    private void SnapToStudy()
    {
        var (head, foot) = TargetSpan();
        if (PlantCutOff(head, foot)) return;
        RangeHeadMm = Math.Max(TopogramHeadMm, head - 15);
        RangeFootMm = Math.Max(RangeHeadMm + 10, Math.Min(TopogramFootMm, foot + 15));
        if (HasTopogram && (head < TopogramHeadMm || foot > TopogramFootMm))
            Say("The topogram doesn't cover all of the study's anatomy, so the range stops at its edge. Take it again with another start or length.", true);
    }

    /// <summary>Moves one end of the range (drags on the topogram); the range keeps at least 10 mm and stays on the topogram.</summary>
    public void SetRangeEnd(bool head, double fromVertexMm)
    {
        fromVertexMm = Math.Clamp(fromVertexMm, TopogramHeadMm, TopogramFootMm);
        if (head) RangeHeadMm = Math.Min(fromVertexMm, RangeFootMm - 10);
        else RangeFootMm = Math.Max(fromVertexMm, RangeHeadMm + 10);
    }

    /// <summary>Moves the whole range by <paramref name="deltaMm"/> along the patient (+ toward the feet), on the topogram.</summary>
    public void MoveRange(double deltaMm)
    {
        var len = RangeFootMm - RangeHeadMm;
        var head = Math.Clamp(RangeHeadMm + deltaMm, TopogramHeadMm, Math.Max(TopogramHeadMm, TopogramFootMm - len));
        RangeHeadMm = head;
        RangeFootMm = head + len;
    }


    partial void OnRangeHeadMmChanged(double value) => RefreshPlan();
    partial void OnRangeFootMmChanged(double value) => RefreshPlan();
    partial void OnSelectedSliceChanged(ScannerSliceOption? value) => TechniqueEdited();

    private void RefreshPlan()
    {
        if (_applying) return;
        var c = CultureInfo.CurrentCulture;
        var p = Plan;
        string Signed(double v) => (v > 0 ? "+" : "") + v.ToString("0", c);
        RangeText = $"{Signed(p.StartMm)} → {Signed(p.EndMm)} mm";
        LengthText = p.LengthMm.ToString("0", c) + " mm";
        ImagesText = $"{p.Images} × {p.Technique.SliceMm.ToString("0.#", c)} mm";
        ScanTimeText = p.ScanTimeS.ToString("0.0", c) + " s";
        CtdiText = p.CtdiVolMGy.ToString("0.0", c) + (Technique.HeadPhantom ? " mGy (16 cm phantom)" : " mGy (32 cm phantom)");
        DlpText = p.DlpMGyCm.ToString("0", c) + " mGy·cm";
        TopogramDlpText = TakenTopogram is { } tp ? tp.DlpMGyCm.ToString("0.0", c) + " mGy·cm" : "Not taken";
        ExamDlpText = ExamDlpMGyCm.ToString("0", c) + " mGy·cm";
        var top = Profile.RegionAt(RangeHeadMm);
        var bottom = Profile.RegionAt(RangeFootMm);
        RangeCoversText = top is null || bottom is null ? string.Empty
            : top == bottom ? RegionName(top.Value)
            : $"{RegionName(top.Value)} to {RegionName(bottom.Value)}";
        RefreshTechnique();
        RefreshDose();
        RefreshTiming();
    }

    /// <summary>
    /// The anatomy the study needs, as distances from the vertex (D270): an abdomen and pelvis study both regions, a head and neck study
    /// both, a trauma series the head to the pelvis, else the exam's region.
    /// </summary>
    public (double Head, double Foot) TargetSpan()
    {
        BodyRegion[] regions = StudyKey == "ct-trauma" ? [BodyRegion.Head, BodyRegion.Neck, BodyRegion.Chest, BodyRegion.Abdomen, BodyRegion.Pelvis]
            : Exam.Region switch
            {
                BodyRegion.Abdomen => [BodyRegion.Abdomen, BodyRegion.Pelvis],
                BodyRegion.Neck => [BodyRegion.Head, BodyRegion.Neck],
                var r => [r],
            };
        var spans = regions.Select(RegionSpan).ToList();
        return (spans.Min(s => s.Head), spans.Max(s => s.Foot));
    }

    /// <summary>The span of a body region, as distances from the vertex.</summary>
    private (double Head, double Foot) RegionSpan(BodyRegion region)
    {
        double head = -1, foot = -1;
        for (var d = 0.0; d <= Profile.HeightMm; d += 5)
        {
            if (Profile.RegionAt(d) != region) continue;
            if (head < 0) head = d;
            foot = d;
        }
        return head < 0 ? (0, Profile.HeightMm) : (head, foot);
    }

    /// <summary>The first row from the top where the body starts (a line integral above 0.3, about 15 mm of tissue).</summary>
    private static double FindVertexRow(TopogramImage t)
    {
        for (var r = 0; r < t.Height; r++)
            for (var c = 0; c < t.Width; c++)
                if (t.At(c, r) > 0.3) return r;
        return 0;
    }
}
