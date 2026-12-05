using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>A slab thickness the MPR group offers.</summary>
public sealed record MprSlabOption(string Label, double Mm)
{
    public override string ToString() => Label;
}

/// <summary>A slab mode the MPR group offers.</summary>
public sealed record MprSlabModeOption(string Label, MprSlabMode Mode)
{
    public override string ToString() => Label;
}

// Live multiplanar reformat (D251): the Layout tab's MPR group opens the active pane's series as axial, coronal and sagittal planes
// with a linked crosshair, plus a whole-volume MIP, in a 2 × 2 layout.
public sealed partial class DicomViewerViewModel
{
    private int _layoutBeforeMpr = 1;

    /// <summary>The live reformat on screen, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMprOpen))]
    [NotifyCanExecuteChangedFor(nameof(OpenMprCommand), nameof(CloseMprCommand), nameof(ResetMprCommand))]
    private MprSession? _mprSession;

    /// <summary>True while a reformat is on screen.</summary>
    public bool IsMprOpen => MprSession is not null;

    /// <summary>True while a volume is being built (the MPR button waits).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenMprCommand))]
    private bool _isBuildingMpr;

    /// <summary>The slab thicknesses offered.</summary>
    public IReadOnlyList<MprSlabOption> MprSlabOptions { get; } = new[]
    {
        new MprSlabOption("Thin", 0), new MprSlabOption("3 mm", 3), new MprSlabOption("5 mm", 5), new MprSlabOption("10 mm", 10),
        new MprSlabOption("20 mm", 20), new MprSlabOption("40 mm", 40),
    };

    /// <summary>The slab modes offered.</summary>
    public IReadOnlyList<MprSlabModeOption> MprSlabModeOptions { get; } = new[]
    {
        new MprSlabModeOption("Average", MprSlabMode.Average), new MprSlabModeOption("MIP", MprSlabMode.Maximum),
        new MprSlabModeOption("MinIP", MprSlabMode.Minimum),
    };

    [ObservableProperty] private MprSlabOption? _selectedMprSlab;
    [ObservableProperty] private MprSlabModeOption? _selectedMprSlabMode;

    partial void OnSelectedMprSlabChanged(MprSlabOption? value)
    {
        if (MprSession is { } s && value is not null) s.SlabMm = value.Mm;
    }

    partial void OnSelectedMprSlabModeChanged(MprSlabModeOption? value)
    {
        if (MprSession is { } s && value is not null) s.SlabMode = value.Mode;
    }

    private bool CanOpenMpr() => !IsMprOpen && !IsBuildingMpr;

    /// <summary>
    /// Builds a volume from the active pane's series and shows it as axial, coronal and sagittal planes and a coronal MIP. Says why
    /// in the status line when the series can't be reformatted.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenMpr))]
    private async Task OpenMprAsync()
    {
        if (ActivePane.Series is not { } series)
        {
            StatusText = "Open a series in a pane first, then choose MPR.";
            return;
        }
        IsBuildingMpr = true;
        StatusText = "Building the MPR volume…";
        try
        {
            MprVolumeBuild? build = null;
            (double, double)? window = null;
            var failure = await AttemptAsync(async () =>
            {
                (build, window) = await Task.Run(() =>
                {
                    var frames = FramesOf(series);
                    var middle = frames.Count > 0 ? frames[frames.Count / 2] : null;
                    (double, double)? w = middle is { HeaderWindowCentre: { } c, HeaderWindowWidth: { } wd } ? (c, wd) : null;
                    return (MprVolume.Build(frames), w);
                });
            }, "The series could not be reformatted.");
            if (IsDisposed) return;
            if (failure is not null) { StatusText = failure; return; }
            if (build?.Volume is not { } volume)
            {
                StatusText = build?.Refusal;
                return;
            }
            ShowMpr(new MprSession(volume, series, window));
        }
        finally
        {
            IsBuildingMpr = false;
        }
    }

    /// <summary>Shows <paramref name="session"/> in a 2 × 2 layout (tests call it with a volume of their own).</summary>
    public void ShowMpr(MprSession session)
    {
        _layoutBeforeMpr = Layout;
        Layout = 4;
        MprSession = session;
        SelectedMprSlab = MprSlabOptions[0];
        SelectedMprSlabMode = MprSlabModeOptions[0];
        Panes[0].ShowMpr(session, MprOrientation.Axial);
        Panes[1].ShowMpr(session, MprOrientation.Coronal);
        Panes[2].ShowMpr(session, MprOrientation.Sagittal);
        Panes[3].ShowMpr(session, MprOrientation.Coronal, projection: true);
        ActivePane = Panes[0];
        StatusText = $"MPR of {session.Source.Description}: drag to move the crosshair; drag a round handle to tilt a plane.";
    }

    /// <summary>Closes the reformat: the panes show the series again, in the layout they had.</summary>
    [RelayCommand(CanExecute = nameof(IsMprOpen))]
    private void CloseMpr()
    {
        if (MprSession is not { } s) return;
        foreach (var pane in Panes) pane.DetachMpr();
        MprSession = null;
        Layout = _layoutBeforeMpr;
        foreach (var pane in Panes) pane.Load(s.Source);
        StatusText = null;
    }

    /// <summary>Puts the planes back to standard axial, coronal and sagittal through the volume's centre.</summary>
    [RelayCommand(CanExecute = nameof(IsMprOpen))]
    private void ResetMpr() => MprSession?.Reset();

    /// <summary>A pane loaded with another series leaves the reformat; when none is left, the reformat closes.</summary>
    private void ForgetMprIfUnused()
    {
        if (MprSession is not null && !Panes.Any(p => p.IsMpr)) MprSession = null;
    }

    /// <summary>Every frame of <paramref name="series"/> in viewer order: preloaded ones as they are, the rest decoded now.</summary>
    private static List<ImageFrame> FramesOf(ImportedSeries series)
    {
        var preloaded = SeriesPreloader.FramesOf(series);
        var frames = new List<ImageFrame>(series.FrameCount);
        for (var i = 0; i < series.FrameCount; i++)
        {
            if (preloaded.Get(i) is { } f) { frames.Add(f); continue; }
            var (header, frame) = series.FrameAt(i);
            frames.Add(DicomPixelLoader.Load(header, frame));
        }
        return frames;
    }
}
