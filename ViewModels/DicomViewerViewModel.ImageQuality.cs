using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>An MTF method on the Image quality tab: the method and its label.</summary>
public sealed record MtfMethodOption(ImageMtfMethod Method, string Label, string Hint);

/// <summary>A ROI set on the Image quality tab: the set and its label.</summary>
public sealed record RoiSetOption(RoiSetKind Kind, string Label);

// The side panel's Image quality tab: stamp a ROI set (DCM.05), the z-profile of an ROI (DCM.06), measured MTF (DCM.01) and NPS (DCM.02).
public sealed partial class DicomViewerViewModel
{
    private CancellationTokenSource? _qualityCts;

    public static IReadOnlyList<RoiSetOption> RoiSetOptions { get; } =
        [new(RoiSetKind.Uniformity5, RoiSet.Name(RoiSetKind.Uniformity5)), new(RoiSetKind.Noise1, RoiSet.Name(RoiSetKind.Noise1))];

    public static IReadOnlyList<MtfMethodOption> MtfMethods { get; } =
    [
        new(ImageMtfMethod.Wire, "Wire", "Draw an ellipse ROI around the wire or bead, then measure"),
        new(ImageMtfMethod.CircularEdge, "Circular edge", "Draw an ellipse ROI on the edge of a round insert (the ROI is the insert), then measure"),
        new(ImageMtfMethod.SlantedEdge, "Slanted edge", "Draw a rectangle ROI across a slightly tilted straight edge, then measure"),
    ];

    [ObservableProperty] private RoiSetOption _selectedRoiSet = RoiSetOptions[0];

    /// <summary>The area of each stamped ROI, mm².</summary>
    [ObservableProperty] private decimal? _roiSetAreaMm2 = (decimal)RoiSet.DefaultAreaMm2;

    [ObservableProperty] private MtfMethodOption _selectedMtfMethod = MtfMethods[0];

    /// <summary>True while a z-profile, MTF or NPS is being worked out.</summary>
    [ObservableProperty] private bool _isMeasuringQuality;

    [ObservableProperty] private ZProfile? _zProfileResult;
    [ObservableProperty] private string _zProfileSummary = "Select an ROI, then plot its mean and SD on every image of the series.";

    [ObservableProperty] private ImageMtfResult? _mtfResult;
    [ObservableProperty] private string _mtfSummary = string.Empty;

    [ObservableProperty] private ImageNpsResult? _npsResult;
    [ObservableProperty] private ImageNpsResult? _npsBaseline;
    [ObservableProperty] private string _npsSummary = string.Empty;

    public IReadOnlyList<double>? ZProfileMeans => ZProfileResult?.Means;
    public IReadOnlyList<double>? ZProfileSds => ZProfileResult?.Sds;
    public IReadOnlyList<double>? MtfCurveValues => MtfResult?.Curve.Values;
    public IReadOnlyList<double>? NpsValues => NpsResult?.Values;
    public bool HasZProfile => ZProfileResult is not null;
    public bool HasMtf => MtfResult is not null;
    public bool HasNps => NpsResult is not null;

    partial void OnZProfileResultChanged(ZProfile? value)
    {
        OnPropertyChanged(nameof(ZProfileMeans));
        OnPropertyChanged(nameof(ZProfileSds));
        OnPropertyChanged(nameof(HasZProfile));
    }

    partial void OnMtfResultChanged(ImageMtfResult? value)
    {
        OnPropertyChanged(nameof(MtfCurveValues));
        OnPropertyChanged(nameof(HasMtf));
    }

    partial void OnNpsResultChanged(ImageNpsResult? value)
    {
        OnPropertyChanged(nameof(NpsValues));
        OnPropertyChanged(nameof(HasNps));
    }

    /// <summary>The ROI the tab works on: the selected one, else the only ROI on the slice.</summary>
    private Annotation? QualityRoi(params AnnotationKind[] kinds)
    {
        var pane = ActivePane;
        if (pane.Selected is { IsRoi: true } s && (kinds.Length == 0 || kinds.Contains(s.Kind))) return s;
        var rois = pane.Annotations.Where(a => a.IsRoi && !a.IsTransient && (kinds.Length == 0 || kinds.Contains(a.Kind))).ToList();
        return rois.Count == 1 ? rois[0] : null;
    }

    private CancellationToken RestartQuality()
    {
        _qualityCts?.Cancel();
        _qualityCts?.Dispose();
        _qualityCts = new CancellationTokenSource();
        return _qualityCts.Token;
    }

    /// <summary>Places the chosen ROI set on the slice shown (DCM.05).</summary>
    [RelayCommand]
    private void StampRoiSet()
    {
        if (RoiSetAreaMm2 is not > 0) { NotifyUser("ROI set", "Type an ROI area above zero.", success: false); return; }
        var placed = ActivePane.StampRoiSet(SelectedRoiSet.Kind, (double)RoiSetAreaMm2.Value);
        StatusText = placed == 0 ? "Open an image with a phantom on it first." : $"{SelectedRoiSet.Label}: {placed.Plural("ROI")} placed.";
    }

    /// <summary>Plots the selected ROI's mean and SD on every image of the series (DCM.06).</summary>
    [RelayCommand]
    private async Task RunZProfile()
    {
        if (QualityRoi() is not { } roi) { ZProfileSummary = "Select one ROI on the image first."; return; }
        var ct = RestartQuality();
        IsMeasuringQuality = true;
        try
        {
            var profile = await ActivePane.ZProfileAsync(roi, ct);
            ZProfileResult = profile;
            ZProfileSummary = profile is null ? "The z-profile needs an ROI on a series (not on MPR)." : profile.Summary(CultureInfo.CurrentCulture);
        }
        catch (OperationCanceledException) { }
        finally { IsMeasuringQuality = false; }
    }

    /// <summary>Measures the MTF from the selected ROI with the chosen method (DCM.01).</summary>
    [RelayCommand]
    private async Task MeasureMtf()
    {
        var method = SelectedMtfMethod.Method;
        var roi = QualityRoi(method == ImageMtfMethod.SlantedEdge ? [AnnotationKind.Rectangle] : [AnnotationKind.Ellipse]);
        if (roi is null || roi.Points.Count < 2) { MtfSummary = SelectedMtfMethod.Hint + "."; return; }
        if (!ActivePane.IsFrameCurrent || ActivePane.Frame is not { } frame) { MtfSummary = "Open an image first."; return; }
        var (a, b) = (roi.Points[0], roi.Points[^1]);
        var centre = new PixelPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        var radius = Math.Min(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)) / 2;
        IsMeasuringQuality = true;
        try
        {
            var result = await Task.Run(() => method switch
            {
                ImageMtfMethod.Wire => ImageMtf.Wire(frame, centre, radius),
                ImageMtfMethod.CircularEdge => ImageMtf.CircularEdge([frame], centre, radius),
                _ => ImageMtf.SlantedEdge(frame, a, b),
            });
            MtfResult = result;
            var unit = ImageMtf.UnitLabel(result.Unit);
            var c = CultureInfo.CurrentCulture;
            MtfSummary = $"MTF 50 % {result.F50.ToString("0.00", c)} {unit} · MTF 10 % {result.F10.ToString("0.00", c)} {unit}"
                         + (result.Warnings.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, result.Warnings) : string.Empty);
        }
        catch (ArgumentException e)
        {
            MtfResult = null;
            MtfSummary = e.Message;
        }
        finally { IsMeasuringQuality = false; }
    }

    /// <summary>The NPS of the active pane's series (DCM.02): every image, five ROIs each; compared with the kept baseline.</summary>
    [RelayCommand]
    private async Task MeasureNps()
    {
        var pane = ActivePane;
        if (pane.Series is null || pane.IsMpr) { NpsSummary = "Open a series of a water or uniform phantom first."; return; }
        var ct = RestartQuality();
        IsMeasuringQuality = true;
        try
        {
            var frames = new List<ImageFrame>();
            // The middle images of a long series are enough; the ends of a cone-beam scan are the least uniform.
            var count = Math.Min(pane.SliceCount, 20);
            var first = (pane.SliceCount - count) / 2;
            for (var i = first; i < first + count; i++)
                if (await pane.FrameOfAsync(i, ct) is { } f) frames.Add(f);
            var result = await Task.Run(() => ImageNoisePowerSpectrum.Measure(frames), ct);
            NpsResult = result;
            NpsSummary = NpsText(result);
        }
        catch (ArgumentException e)
        {
            NpsResult = null;
            NpsSummary = e.Message;
        }
        catch (OperationCanceledException) { }
        finally { IsMeasuringQuality = false; }
    }

    /// <summary>Keeps the NPS shown as the baseline the next NPS is compared with (this session).</summary>
    [RelayCommand]
    private void KeepNpsAsBaseline()
    {
        if (NpsResult is null) return;
        NpsBaseline = NpsResult;
        NpsSummary = NpsText(NpsResult);
    }

    private string NpsText(ImageNpsResult r)
    {
        var c = CultureInfo.CurrentCulture;
        var unit = ImageMtf.UnitLabel(r.Unit);
        var text = $"Noise SD {r.NoiseSd.ToString("0.0", c)} · mean frequency {r.MeanFrequency.ToString("0.00", c)} {unit} · peak {r.PeakFrequency.ToString("0.00", c)} {unit} · {r.RoiCount.Plural("ROI")}";
        if (NpsBaseline is { } baseline && !ReferenceEquals(baseline, r)) text += Environment.NewLine + ImageNoisePowerSpectrum.Compare(r, baseline).Verdict;
        if (r.Warnings.Count > 0) text += Environment.NewLine + string.Join(Environment.NewLine, r.Warnings);
        return text;
    }

    /// <summary>Copies the tab's results (z-profile table, MTF curve, NPS) as tab-separated text.</summary>
    [RelayCommand]
    private async Task CopyImageQuality(Control? anchor)
    {
        var text = ImageQualityPasteText(CultureInfo.CurrentCulture);
        if (text.Length == 0) { NotifyUser("Image quality", "There are no results to copy yet.", success: false); return; }
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard ?? ImageSeriesPicker.MainTopLevel()?.Clipboard;
        if (clipboard is null) { NotifyUser("Image quality", "Could not reach the clipboard.", success: false); return; }
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
        NotifyUser("Image quality", "Results copied");
    }

    /// <summary>The tab's results as tab-separated text (empty when there are none).</summary>
    public string ImageQualityPasteText(CultureInfo culture)
    {
        var sb = new StringBuilder();
        if (ZProfileResult is { } z) sb.Append("Z-profile · ").AppendLine(z.RoiName).Append(z.PasteText(culture)).AppendLine();
        if (MtfResult is { } m)
        {
            sb.Append("MTF\t").AppendLine(ImageMtf.UnitLabel(m.Unit));
            var f = m.Curve.FrequenciesLpPerCm;
            for (var i = 0; i < f.Count; i++)
            {
                var x = m.Unit == SpatialFrequencyUnit.LpPerMm ? ImageMtf.ToLpPerMm(f[i]) : f[i];
                sb.Append(x.ToString("0.000", culture)).Append('\t').AppendLine(m.Curve.Values[i].ToString("0.000", culture));
            }
            sb.AppendLine();
        }
        if (NpsResult is { } n)
        {
            sb.Append("NPS\t").AppendLine(n.ValueUnits);
            for (var i = 0; i < n.Frequencies.Count; i++)
                sb.Append(n.Frequencies[i].ToString("0.000", culture)).Append('\t').AppendLine(n.Values[i].ToString("0.###", culture));
        }
        return sb.ToString().TrimEnd();
    }
}
