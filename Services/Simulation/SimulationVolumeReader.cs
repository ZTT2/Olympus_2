using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using Olympus.Simulation.Physics.Ct;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// Reads a reconstruction (simulated)'s DICOM folder back into a library <see cref="CtImageVolume"/> (HU, scanner frame), for the
/// Ground truth tab's measurements: the files <see cref="Dicom.DicomSimulationWriter"/> wrote (16-bit, one frame per file, rescale slope 1),
/// ordered by slice position. Off the UI thread.
/// </summary>
public static class SimulationVolumeReader
{
    /// <summary>Reads every DICOM file of <paramref name="folder"/>.</summary>
    /// <exception cref="InvalidDataException">The folder holds no images, or they do not share one grid.</exception>
    public static CtImageVolume Read(string folder, CancellationToken cancellationToken = default)
    {
        var slices = new List<(double Z, int Rows, int Columns, double Spacing, double X, double Y, double Thickness, float[] Hu)>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            DicomFile dicom;
            try
            {
                dicom = DicomFile.Open(file);
            }
            catch (DicomFileException)
            {
                continue;
            }
            var ds = dicom.Dataset;
            if (!ds.Contains(DicomTag.PixelData)) continue;
            int rows = ds.GetSingleValue<ushort>(DicomTag.Rows), columns = ds.GetSingleValue<ushort>(DicomTag.Columns);
            var position = ds.GetValues<double>(DicomTag.ImagePositionPatient);
            double spacing = ds.GetValues<double>(DicomTag.PixelSpacing)[0];
            double slope = ds.GetSingleValueOrDefault(DicomTag.RescaleSlope, 1.0), intercept = ds.GetSingleValueOrDefault(DicomTag.RescaleIntercept, 0.0);
            double thickness = ds.GetSingleValueOrDefault(DicomTag.SliceThickness, 0.0);
            var frame = DicomPixelData.Create(ds).GetFrame(0).Data;
            var hu = new float[rows * columns];
            for (int i = 0; i < hu.Length; i++) hu[i] = (float)(BitConverter.ToUInt16(frame, 2 * i) * slope + intercept);
            slices.Add((position[2], rows, columns, spacing, position[0], position[1], thickness, hu));
        }
        if (slices.Count == 0) throw new InvalidDataException("The reconstruction's folder holds no images.");
        slices.Sort((a, b) => a.Z.CompareTo(b.Z));
        var first = slices[0];
        if (slices.Any(s => s.Rows != first.Rows || s.Columns != first.Columns || Math.Abs(s.Spacing - first.Spacing) > SpacingToleranceMm))
            throw new InvalidDataException("The reconstruction's images do not share one grid.");
        var all = new float[slices.Count * first.Rows * first.Columns];
        for (int s = 0; s < slices.Count; s++) slices[s].Hu.CopyTo(all, s * first.Rows * first.Columns);
        return new CtImageVolume
        {
            Columns = first.Columns, Rows = first.Rows, PixelSpacingMm = first.Spacing, SliceThicknessMm = first.Thickness,
            FirstPixelCentreMm = (first.X, first.Y), SliceCentresZMm = slices.Select(s => s.Z).ToArray(), Hu = all, Method = string.Empty,
            Kernel = string.Empty,
        };
    }

    /// <summary>Pixel spacings that differ by less than this are one grid, mm.</summary>
    private const double SpacingToleranceMm = 1e-6;
}
