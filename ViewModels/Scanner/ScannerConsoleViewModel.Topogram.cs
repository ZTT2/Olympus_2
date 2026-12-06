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

    public IReadOnlyList<ScannerSliceOption> SliceOptions { get; } = new[]
    {
        new ScannerSliceOption("1 mm", 1), new ScannerSliceOption("3 mm", 3), new ScannerSliceOption("5 mm", 5),
    };

    [ObservableProperty] private ScannerSliceOption? _selectedSlice;

    [ObservableProperty] private string _rangeText = string.Empty;
    [ObservableProperty] private string _lengthText = string.Empty;
    [ObservableProperty] private string _imagesText = string.Empty;
    [ObservableProperty] private string _scanTimeText = string.Empty;
    [ObservableProperty] private string _ctdiText = string.Empty;
    [ObservableProperty] private string _dlpText = string.Empty;
    [ObservableProperty] private string _rangeCoversText = string.Empty;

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
            var technique = ScanTechnique.RoutineBody with { SliceMm = SelectedSlice?.Mm ?? 1 };
            return new ScanPlan(landmark - RangeHeadMm, landmark - RangeFootMm, technique);
        }
    }

    private bool CanTakeTopogram() => !IsTakingTopogram;

    /// <summary>
    /// Takes the AP topogram from the landmark (Zero first): projects the whole-body phantom, then shows it with a scan range centred on
    /// the study's region.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanTakeTopogram))]
    private async Task TakeTopogramAsync()
    {
        if (State.ZeroHeadMm is null)
        {
            Say("Set Zero at the landmark first; the topogram starts there.", true);
            return;
        }
        if (_phantom is null)
        {
            Say("No body phantom is set up for this console.", true);
            return;
        }
        IsTakingTopogram = true;
        Say("Taking the topogram…", false);
        _ = BreathHoldAsync(TopogramExposureS, NewBreath());
        try
        {
            var image = await Task.Run(() => _phantom(CancellationToken.None) is { } v ? Olympus.Simulation.Geometry.Scanner.Topogram.Project(v, TopogramView.AnteriorPosterior) : null);
            if (image is null)
            {
                Say("The body phantom is not on this computer yet (it downloads with Sim Rad's real phantoms). Try again when it is.", true);
                return;
            }
            VertexRow = FindVertexRow(image);
            Topogram = image;
            SelectedSlice ??= SliceOptions[0];
            SnapToStudy();
            RoomMode = ScannerRoomMode.Topogram;
            Say("Topogram taken. Drag the range's edges (or its middle) to cover the anatomy, then check the dose.", false);
        }
        finally
        {
            IsTakingTopogram = false;
        }
    }

    /// <summary>Puts the range over the study's region (a little beyond it at each end).</summary>
    [RelayCommand]
    private void SnapToStudy()
    {
        var (head, foot) = TargetSpan();
        if (PlantCutOff(head, foot)) return;
        RangeHeadMm = Math.Max(0, head - 15);
        RangeFootMm = Math.Min(Profile.HeightMm, foot + 15);
    }

    /// <summary>Moves one end of the range (drags on the topogram); the range keeps at least 10 mm.</summary>
    public void SetRangeEnd(bool head, double fromVertexMm)
    {
        fromVertexMm = Math.Clamp(fromVertexMm, 0, Profile.HeightMm);
        if (head) RangeHeadMm = Math.Min(fromVertexMm, RangeFootMm - 10);
        else RangeFootMm = Math.Max(fromVertexMm, RangeHeadMm + 10);
    }

    /// <summary>Moves the whole range by <paramref name="deltaMm"/> along the patient (+ toward the feet).</summary>
    public void MoveRange(double deltaMm)
    {
        var len = RangeFootMm - RangeHeadMm;
        var head = Math.Clamp(RangeHeadMm + deltaMm, 0, Profile.HeightMm - len);
        RangeHeadMm = head;
        RangeFootMm = head + len;
    }

    partial void OnRangeHeadMmChanged(double value) => RefreshPlan();
    partial void OnRangeFootMmChanged(double value) => RefreshPlan();
    partial void OnSelectedSliceChanged(ScannerSliceOption? value) => RefreshPlan();

    private void RefreshPlan()
    {
        var c = CultureInfo.CurrentCulture;
        var p = Plan;
        string Signed(double v) => (v > 0 ? "+" : "") + v.ToString("0", c);
        RangeText = $"{Signed(p.StartMm)} → {Signed(p.EndMm)} mm";
        LengthText = p.LengthMm.ToString("0", c) + " mm";
        ImagesText = $"{p.Images} × {p.Technique.SliceMm.ToString("0.#", c)} mm";
        ScanTimeText = p.ScanTimeS.ToString("0.0", c) + " s";
        CtdiText = p.CtdiVolMGy.ToString("0.0", c) + " mGy";
        DlpText = p.DlpMGyCm.ToString("0", c) + " mGy·cm";
        var top = Profile.RegionAt(RangeHeadMm);
        var bottom = Profile.RegionAt(RangeFootMm);
        RangeCoversText = top is null || bottom is null ? string.Empty
            : top == bottom ? RegionName(top.Value)
            : $"{RegionName(top.Value)} to {RegionName(bottom.Value)}";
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
