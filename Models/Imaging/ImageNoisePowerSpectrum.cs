using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Simulation.Truth;

namespace Olympus_2.Models.Imaging;

/// <summary>
/// A noise power spectrum measured on real images, radially averaged. <see cref="Frequencies"/> are in <see cref="Unit"/>;
/// <see cref="Values"/> in <see cref="ValueUnits"/> (value² × the unit's length², such as HU²·cm²). <see cref="Integral"/> is the NPS
/// integrated over the whole 2D band (value², the variance of the detrended ROIs); <see cref="RoiVariance"/> is the mean variance of the
/// ROIs with only their mean removed, so the two agree when the ROIs hold no slow trend. <see cref="PeakFrequency"/> and
/// <see cref="MeanFrequency"/> (the centroid, TG-233's f_av) are in <see cref="Unit"/>. <see cref="FromRepeatScans"/> is true when the
/// noise came from the difference of two repeat scans.
/// </summary>
public sealed record ImageNpsResult(
    SpatialFrequencyUnit Unit,
    string ValueUnits,
    IReadOnlyList<double> Frequencies,
    IReadOnlyList<double> Values,
    double PeakFrequency,
    double MeanFrequency,
    double Integral,
    double RoiVariance,
    int RoiCount,
    int RoiSize,
    bool FromRepeatScans,
    IReadOnlyList<string> Warnings)
{
    /// <summary>The noise standard deviation from the spectrum, √<see cref="Integral"/> (value units).</summary>
    public double NoiseSd => Math.Sqrt(Integral);
}

/// <summary>
/// An NPS compared with a baseline: the ratios of the mean and peak frequencies (current / baseline), the change of the noise SD
/// (√integral) in %, and a one-line verdict.
/// </summary>
public sealed record NpsComparison(double MeanFrequencyRatio, double PeakFrequencyRatio, double NoiseChangePercent, string Verdict);

/// <summary>
/// The noise power spectrum of real images of a uniform (water) phantom (pure; no Avalonia or fo-dicom). It reuses the simulation's
/// <see cref="Nps.Measure"/>: square ROIs (a power-of-two side) at the same centres on every frame, each detrended (mean, plane or
/// second-order surface), NPS = Δx·Δy/(N·N) · ⟨|FFT|²⟩ over all ROIs, then ring-averaged to the pixel Nyquist. Two repeat scans can be
/// used instead of one: their difference / √2 removes the phantom's structure (<see cref="MeasureRepeatScans"/>).
/// </summary>
public static class ImageNoisePowerSpectrum
{
    /// <summary>Default ROI side, pixels.</summary>
    public const int DefaultRoiSize = 64;

    /// <summary>The smallest ROI side, pixels.</summary>
    public const int MinRoiSize = 8;

    /// <summary>Under this many ROIs in all the spectrum is noisy: the result gets a warning.</summary>
    public const int FewRois = 10;

    /// <summary>Mean-frequency changes smaller than this (%) count as the same grain in <see cref="Compare"/>.</summary>
    public const double SameGrainPercent = 2.0;

    /// <summary>
    /// The NPS of <paramref name="frames"/> (slices of a uniform phantom, all the same size) over square ROIs of
    /// <paramref name="roiSize"/> pixels centred at <paramref name="roiCentres"/> on every frame (default: one ROI in the image centre).
    /// A side that is not a power of two is rounded down to one; an ROI that crosses the image's border is moved inside it (each with a
    /// warning).
    /// </summary>
    public static ImageNpsResult Measure(IReadOnlyList<ImageFrame> frames, int roiSize = DefaultRoiSize, IReadOnlyList<PixelPoint>? roiCentres = null,
        NpsDetrend detrend = NpsDetrend.Quadratic, SpatialFrequencyUnit unit = SpatialFrequencyUnit.LpPerCm)
    {
        ArgumentNullException.ThrowIfNull(frames);
        CheckFrames(frames, nameof(frames));
        return Run(frames[0], frames.Select(f => f.Values).ToList(), roiSize, roiCentres, detrend, unit, fromRepeatScans: false);
    }

    /// <summary>
    /// The NPS of the noise of two repeat scans of the same phantom: frame k of <paramref name="scanA"/> minus frame k of
    /// <paramref name="scanB"/>, divided by √2, which removes the phantom's structure and keeps one scan's noise. Otherwise as
    /// <see cref="Measure"/>.
    /// </summary>
    public static ImageNpsResult MeasureRepeatScans(IReadOnlyList<ImageFrame> scanA, IReadOnlyList<ImageFrame> scanB, int roiSize = DefaultRoiSize,
        IReadOnlyList<PixelPoint>? roiCentres = null, NpsDetrend detrend = NpsDetrend.Quadratic, SpatialFrequencyUnit unit = SpatialFrequencyUnit.LpPerCm)
    {
        ArgumentNullException.ThrowIfNull(scanA);
        ArgumentNullException.ThrowIfNull(scanB);
        CheckFrames(scanA, nameof(scanA));
        CheckFrames(scanB, nameof(scanB));
        if (scanA.Count != scanB.Count) throw new ArgumentException("The two scans must have the same number of frames.", nameof(scanB));
        if (scanA[0].Width != scanB[0].Width || scanA[0].Height != scanB[0].Height)
            throw new ArgumentException("The two scans must have the same image size.", nameof(scanB));
        var noise = new List<float[]>(scanA.Count);
        for (int k = 0; k < scanA.Count; k++) noise.Add(Nps.NoiseOnly(scanA[k].Values, scanB[k].Values));
        return Run(scanA[0], noise, roiSize, roiCentres, detrend, unit, fromRepeatScans: true);
    }

    /// <summary>
    /// <paramref name="current"/> against <paramref name="baseline"/>. A higher mean frequency means finer grain. Results in lp/cm and lp/mm
    /// compare with each other; a result in cycles/pixel compares only with another in cycles/pixel.
    /// </summary>
    public static NpsComparison Compare(ImageNpsResult current, ImageNpsResult baseline)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(baseline);
        if ((current.Unit == SpatialFrequencyUnit.CyclesPerPixel) != (baseline.Unit == SpatialFrequencyUnit.CyclesPerPixel))
            throw new ArgumentException("A spectrum in cycles/pixel compares only with another in cycles/pixel.", nameof(baseline));
        double toCurrent = PerMm(baseline.Unit) / PerMm(current.Unit);
        double meanRatio = current.MeanFrequency / (baseline.MeanFrequency * toCurrent);
        double peakRatio = current.PeakFrequency / (baseline.PeakFrequency * toCurrent);
        double noiseChange = (current.NoiseSd / baseline.NoiseSd - 1.0) * 100.0;

        double grain = (meanRatio - 1.0) * 100.0;
        string verdict = !double.IsFinite(grain) ? "Grain cannot be compared with the baseline"
            : Math.Abs(grain) < SameGrainPercent ? $"Grain the same as baseline (within {Format(SameGrainPercent)} %)"
            : grain > 0 ? $"Grain finer than baseline by {Format(grain)} %"
            : $"Grain coarser than baseline by {Format(-grain)} %";
        if (double.IsFinite(noiseChange))
            verdict += noiseChange >= 0 ? $"; noise {Format(noiseChange)} % higher" : $"; noise {Format(-noiseChange)} % lower";
        return new NpsComparison(meanRatio, peakRatio, noiseChange, verdict + ".");
    }

    private static ImageNpsResult Run(ImageFrame first, List<float[]> images, int roiSize, IReadOnlyList<PixelPoint>? roiCentres,
        NpsDetrend detrend, SpatialFrequencyUnit unit, bool fromRepeatScans)
    {
        var warnings = new List<string>();
        (double pixelMm, SpatialFrequencyUnit used) = ImageMtf.PixelSize(first, unit, warnings);
        int w = first.Width, h = first.Height;

        int limit = Math.Min(Math.Min(w, h), Math.Max(roiSize, 1));
        int n = 1;
        while (n * 2 <= limit) n *= 2;
        if (n < MinRoiSize) throw new ArgumentException($"The ROI must be at least {MinRoiSize} pixels on each side.", nameof(roiSize));
        if (n != roiSize) warnings.Add($"ROI size set to {n} pixels (a power of two that fits).");

        IReadOnlyList<PixelPoint> centres = roiCentres is { Count: > 0 } ? roiCentres : [new PixelPoint((w - 1) / 2.0, (h - 1) / 2.0)];
        var rois = new List<PixelRoi>(centres.Count);
        bool moved = false;
        foreach (PixelPoint c in centres)
        {
            int firstColumn = (int)Math.Round(c.X - (n - 1) / 2.0), firstRow = (int)Math.Round(c.Y - (n - 1) / 2.0);
            int col = Math.Clamp(firstColumn, 0, w - n), row = Math.Clamp(firstRow, 0, h - n);
            moved |= col != firstColumn || row != firstRow;
            rois.Add(new PixelRoi(row, col));
        }
        if (moved) warnings.Add("An ROI crossed the image border and was moved inside it.");

        NoisePowerSpectrum nps = Nps.Measure(images, w, pixelMm, n, rois, detrend);
        if (nps.RoiCount < FewRois) warnings.Add($"Only {nps.RoiCount} ROI{(nps.RoiCount == 1 ? "" : "s")}: the spectrum is noisy; add slices or ROIs.");

        double fScale = ImageMtf.FrequencyScale(used, pixelMm), vScale = AreaScale(used, pixelMm);

        string area = used switch
        {
            SpatialFrequencyUnit.LpPerCm => "cm²",
            SpatialFrequencyUnit.LpPerMm => "mm²",
            _ => "pixel²",
        };
        string valueUnits = (string.IsNullOrEmpty(first.Units) ? "value" : first.Units) + "²·" + area;
        return new ImageNpsResult(used, valueUnits,
            nps.Radial.FrequenciesLpPerCm.Select(f => f * fScale).ToList(),
            nps.Radial.Values.Select(v => v * vScale).ToList(),
            nps.PeakLpPerCm * fScale, nps.MeanLpPerCm * fScale, nps.Integral(), RoiVariance(images, w, n, rois), nps.RoiCount, n, fromRepeatScans, warnings);
    }

    /// <summary>Factor from value²·mm² (with <paramref name="pixelMm"/>) to value² × the unit's length².</summary>
    private static double AreaScale(SpatialFrequencyUnit unit, double pixelMm) => unit switch
    {
        SpatialFrequencyUnit.LpPerCm => 1.0 / (ImageMtf.MmPerCm * ImageMtf.MmPerCm),
        SpatialFrequencyUnit.LpPerMm => 1.0,
        _ => 1.0 / (pixelMm * pixelMm),
    };

    /// <summary>Cycles per mm in one of the unit (per pixel counts as per mm: only compared with itself).</summary>
    private static double PerMm(SpatialFrequencyUnit unit) => unit == SpatialFrequencyUnit.LpPerCm ? 1.0 / ImageMtf.MmPerCm : 1.0;

    private static double RoiVariance(List<float[]> images, int columns, int n, List<PixelRoi> rois)
    {
        double total = 0;
        foreach (float[] image in images)
            foreach (PixelRoi roi in rois)
            {
                double sum = 0, sum2 = 0;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        double v = image[(roi.FirstRow + i) * columns + roi.FirstColumn + j];
                        sum += v;
                        sum2 += v * v;
                    }
                double cells = (double)n * n, mean = sum / cells;
                total += Math.Max(0.0, sum2 / cells - mean * mean);
            }
        return total / (images.Count * rois.Count);
    }

    private static void CheckFrames(IReadOnlyList<ImageFrame> frames, string name)
    {
        if (frames.Count == 0) throw new ArgumentException("At least one frame is needed.", name);
        if (frames.Any(f => f is null || f.Width != frames[0].Width || f.Height != frames[0].Height))
            throw new ArgumentException("Every frame must have the same size.", name);
    }

    private static string Format(double percent) => percent.ToString("0", CultureInfo.InvariantCulture);
}
