using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Imaging.Mpr;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

/// <summary>
/// One live multiplanar reformat in the DICOM Viewer (D251): the volume built from a series, the linked crosshair every MPR pane
/// follows, and the slab. Presentation state only; the panes render from it (<see cref="ViewerPaneViewModel.ShowMpr"/>).
/// </summary>
public sealed partial class MprSession : ObservableObject
{
    /// <summary>The largest reformatted image side, pixels (keeps a drag responsive on big series).</summary>
    public const int MaxSizePx = 768;

    public MprSession(MprVolume volume, ImportedSeries source, (double Centre, double Width)? headerWindow = null)
    {
        HeaderWindow = headerWindow;
        Volume = volume;
        Source = source;
        _crosshair = new MprCrosshair(volume.Centre);
        PixelMm = Math.Min(volume.ColumnSpacingMm, volume.RowSpacingMm);
        var extent = Math.Max(Math.Max(volume.Width * volume.ColumnSpacingMm, volume.Height * volume.RowSpacingMm), volume.Depth * volume.SliceSpacingMm);
        FieldMm = extent * 1.05;
        if (FieldMm / PixelMm > MaxSizePx) PixelMm = FieldMm / MaxSizePx;
        SizePx = (int)Math.Ceiling(FieldMm / PixelMm);
    }

    /// <summary>The series' stored window (from its middle slice), given to every reformatted frame; null when the files have none.</summary>
    public (double Centre, double Width)? HeaderWindow { get; }

    /// <summary>The volume and the series it was built from.</summary>
    public MprVolume Volume { get; }
    public ImportedSeries Source { get; }

    /// <summary>The square field every MPR pane shows, mm, its pixel size and its pixel count.</summary>
    public double FieldMm { get; }
    public double PixelMm { get; }
    public int SizePx { get; }

    /// <summary>The point all three planes pass through, with the rotation and tilt.</summary>
    [ObservableProperty] private MprCrosshair _crosshair;

    /// <summary>Slab thickness, mm (0 = a thin slice).</summary>
    [ObservableProperty] private double _slabMm;

    /// <summary>How a thick slab is combined.</summary>
    [ObservableProperty] private MprSlabMode _slabMode = MprSlabMode.Average;

    /// <summary>Back to the standard planes through the volume's centre.</summary>
    public void Reset() => Crosshair = new MprCrosshair(Volume.Centre);

    /// <summary>
    /// The plane <paramref name="o"/> shows: through the crosshair, centred on the volume's centre as seen in that plane, so moving the
    /// crosshair within a pane does not move the picture.
    /// </summary>
    public MprPlane PlaneFor(MprOrientation o)
    {
        var c = Crosshair;
        var (u, v) = c.Axes(o);
        var toCentre = Volume.Centre - c.Centre;
        return c.Plane(o, PixelMm, SizePx, (toCentre.Dot(u), toCentre.Dot(v)));
    }

    /// <summary>
    /// The whole-volume projection plane for <paramref name="o"/>: centred on the volume, its slab as deep as the volume, so it does not
    /// change as the crosshair pages (the fourth pane's MIP).
    /// </summary>
    public (MprPlane Plane, double SlabMm) ProjectionFor(MprOrientation o)
    {
        var (u, v) = Crosshair.Axes(o);
        var plane = new MprPlane(Volume.Centre, u, v, PixelMm, SizePx, SizePx);
        return (plane, FieldMm);
    }

    /// <summary>The range of positions along <paramref name="o"/>'s normal that cut the volume, mm from the volume's centre.</summary>
    public (double Min, double Max) DepthRange(MprOrientation o)
    {
        var n = PlaneFor(o).Normal;
        double min = double.MaxValue, max = double.MinValue;
        var v = Volume;
        foreach (var i in new[] { 0.0, v.Width - 1 })
        foreach (var j in new[] { 0.0, v.Height - 1 })
        foreach (var k in new[] { 0.0, v.Depth - 1 })
        {
            var d = (v.PatientAt(i, j, k) - v.Centre).Dot(n);
            min = Math.Min(min, d);
            max = Math.Max(max, d);
        }
        return (min, max);
    }

    /// <summary>The paging step along a normal, mm.</summary>
    public double StepMm => Volume.MinSpacingMm;
}
