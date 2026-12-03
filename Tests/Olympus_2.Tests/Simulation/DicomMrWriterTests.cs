using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using Olympus.Simulation.Physics.Mr;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;
using Xunit;

namespace Olympus_2.Tests.Simulation;

public class DicomMrWriterTests
{
    private const double PitchDeg = 10;
    private static readonly (double X, double Y, double Z) Centre = (1, 2, 3);
    private static readonly double Sin = Math.Sin(PitchDeg * Math.PI / 180), Cos = Math.Cos(PitchDeg * Math.PI / 180);

    private static readonly MrSeries Dwi = new("DWI", MrSequenceKind.DiffusionEpi, 1.5, 9000, 106, 16, 16, 240, 240, PhaseEncodeAxis.AnteriorPosterior, 2, 4, "test")
    {
        BValues = [0, 1000], Acceleration = 2, EchoSpacingMs = 0.9, FatSuppression = true,
    };

    private static readonly MrSeries Flair = new("FLAIR", MrSequenceKind.InversionRecoveryTse, 3.0, 6530, 108, 20, 16, 240, 200, PhaseEncodeAxis.LeftRight, 2, 4, "test")
    {
        TiMs = 2127, EchoTrainLength = 16, EchoSpacingMs = 9, SliceGapMm = 1, Averages = 2,
    };

    /// <summary>Two slices of <paramref name="s"/>, laid out as the pipeline's Meta does, with pixels from <paramref name="value"/>.</summary>
    private static List<MrImage> Images(MrSeries s, Func<int, int, float> value)
    {
        bool lr = s.PhaseAxis == PhaseEncodeAxis.LeftRight;
        int columns = lr ? s.PhaseMatrix : s.ReadoutMatrix, rows = lr ? s.ReadoutMatrix : s.PhaseMatrix;
        double columnSpacing = (lr ? s.PhaseFovMm : s.ReadoutFovMm) / columns, rowSpacing = (lr ? s.ReadoutFovMm : s.PhaseFovMm) / rows;
        var list = new List<MrImage>();
        for (int k = 0; k < s.Slices; k++)
        {
            double w = (k - (s.Slices - 1) / 2.0) * s.SliceSpacingMm;
            int slice = k;
            list.Add(new MrImage(rows, columns, rowSpacing, columnSpacing, Enumerable.Range(0, rows * columns).Select(i => value(slice, i)).ToArray(),
                (Centre.X, Centre.Y + w * Sin, Centre.Z + w * Cos)));
        }
        return list;
    }

    private static MrStudyResult Study() => new(
    [
        new MrSeriesResult(Dwi, "DWI b=0", Images(Dwi, (k, i) => 200 + 3 * i + k), 0, false, 1),
        new MrSeriesResult(Dwi, "DWI b=1000", Images(Dwi, (k, i) => 100 + i + k), 1000, false, 1),
        new MrSeriesResult(Dwi, "DWI ADC", Images(Dwi, (k, i) => i == 255 ? 5000 : 700 + i), null, true, 1),
        new MrSeriesResult(Flair, "FLAIR", Images(Flair, (k, i) => 50 + 0.5f * i), null, false, 1),
    ], 1.0, PitchDeg, Centre, (0, Sin, Cos));

    private static string NewFolder() => Path.Combine(Path.GetTempPath(), "olympus-mr-writer-" + Guid.NewGuid().ToString("N"));

    private static Task<(MrDicomResult Result, List<List<DicomDataset>> Series)> Write(string folder) => Write(folder, Study());

    private static async Task<(MrDicomResult Result, List<List<DicomDataset>> Series)> Write(string folder, MrStudyResult study)
    {
        MrDicomResult r = await DicomMrWriter.WriteAsync(new MrDicomRequest(study, "Room MR", "MR head, stroke", folder) { StudyKey = "k1", FirstSeriesNumber = 3 },
            TestContext.Current.CancellationToken);
        var series = new List<List<DicomDataset>>();
        foreach (MrDicomSeriesFiles s in r.Series)
        {
            var files = new List<DicomDataset>();
            foreach (string f in s.Files) files.Add((await DicomFile.OpenAsync(f)).Dataset);
            series.Add(files);
        }
        return (r, series);
    }

    private static double D(DicomDataset ds, DicomTag tag, int index = 0) => double.Parse(ds.GetValue<string>(tag, index), CultureInfo.InvariantCulture);

    private static ushort[] Stored(DicomDataset ds)
    {
        byte[] bytes = DicomPixelData.Create(ds).GetFrame(0).Data;
        var values = new ushort[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }

    [Fact]
    public async Task Writes_one_file_per_slice_per_series_in_one_simulated_study()
    {
        string folder = NewFolder();
        try
        {
            var (r, series) = await Write(folder);
            Assert.Equal(4, r.Series.Count);
            Assert.Equal(new[] { 3, 4, 5, 6 }, r.Series.Select(s => s.SeriesNumber));
            Assert.Equal(8, Directory.GetFiles(folder, "*.dcm", SearchOption.AllDirectories).Length);
            Assert.Equal(4, Directory.GetDirectories(folder).Length);
            Assert.Equal(4, r.Series.Select(s => s.SeriesUid).Distinct().Count());
            string[] descriptions = ["DWI b=0", "DWI b=1000", "DWI ADC", "FLAIR"];
            for (int s = 0; s < 4; s++)
            {
                Assert.All(r.Series[s].Files, f => Assert.Equal(Path.Combine(folder, (s + 3).ToString("000", CultureInfo.InvariantCulture)), Path.GetDirectoryName(f)));
                for (int k = 0; k < 2; k++)
                {
                    DicomDataset ds = series[s][k];
                    Assert.Equal(DicomMrWriter.MrImageStorage, ds.GetString(DicomTag.SOPClassUID));
                    Assert.Equal("MR", ds.GetString(DicomTag.Modality));
                    Assert.True(SimulationMarkers.IsSimulated(ds));
                    Assert.Equal(SimulationMarkers.SyntheticDataYes, ds.GetString(SimulationMarkers.SyntheticData));
                    Assert.Contains(SimulationMarkers.ImageTypeToken, ds.GetValues<string>(DicomTag.ImageType));
                    Assert.Equal("YES", ds.GetString(DicomTag.BurnedInAnnotation));
                    Assert.Equal(SimulationMarkers.Manufacturer, ds.GetString(DicomTag.Manufacturer));
                    Assert.Equal("Simulated Room MR", ds.GetString(DicomTag.ManufacturerModelName));
                    Assert.Equal(r.StudyUid, ds.GetString(DicomTag.StudyInstanceUID));
                    Assert.Equal(r.FrameOfReferenceUid, ds.GetString(DicomTag.FrameOfReferenceUID));
                    Assert.Equal(r.Series[s].SeriesUid, ds.GetString(DicomTag.SeriesInstanceUID));
                    Assert.Equal((s + 3).ToString(CultureInfo.InvariantCulture), ds.GetString(DicomTag.SeriesNumber));
                    Assert.Equal((k + 1).ToString(CultureInfo.InvariantCulture), ds.GetString(DicomTag.InstanceNumber));
                    Assert.Equal(descriptions[s], ds.GetString(DicomTag.SeriesDescription));
                }
            }
            // The study key gives the same study on a second write.
            string again = NewFolder();
            try
            {
                var (r2, _) = await Write(again);
                Assert.Equal(r.StudyUid, r2.StudyUid);
                Assert.Equal(r.FrameOfReferenceUid, r2.FrameOfReferenceUid);
            }
            finally { if (Directory.Exists(again)) Directory.Delete(again, true); }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Geometry_places_the_first_pixel_and_the_slices_in_LPS_on_the_tilted_plane()
    {
        string folder = NewFolder();
        try
        {
            var (_, series) = await Write(folder);
            List<DicomDataset> flair = series[3];
            DicomDataset first = flair[0];
            double[] o = Enumerable.Range(0, 6).Select(i => D(first, DicomTag.ImageOrientationPatient, i)).ToArray();
            Assert.Equal(1, o[0], 6); Assert.Equal(0, o[1], 6); Assert.Equal(0, o[2], 6);
            Assert.Equal(0, o[3], 6); Assert.Equal(Cos, o[4], 6); Assert.Equal(-Sin, o[5], 6);
            Assert.Equal(1, o[3] * o[3] + o[4] * o[4] + o[5] * o[5], 6);
            Assert.Equal(0, o[0] * o[3] + o[1] * o[4] + o[2] * o[5], 6);

            // FLAIR: 20 rows of 12 mm (AP), 16 columns of 12.5 mm (RL). Pixel Spacing is row spacing \ column spacing.
            Assert.Equal(12, D(first, DicomTag.PixelSpacing, 0), 6);
            Assert.Equal(12.5, D(first, DicomTag.PixelSpacing, 1), 6);
            Assert.Equal(4, D(first, DicomTag.SliceThickness), 6);
            Assert.Equal(5, D(first, DicomTag.SpacingBetweenSlices), 6);

            // Slice 0 centre is the study centre − 2.5 mm along the normal; the top-left pixel is N/2 pixels from it on each axis.
            double w = -2.5;
            (double X, double Y, double Z) c = (Centre.X, Centre.Y + w * Sin, Centre.Z + w * Cos);
            double ax = 8 * 12.5, ay = 10 * 12.0;
            Assert.Equal(c.X - ax, D(first, DicomTag.ImagePositionPatient, 0), 4);
            Assert.Equal(c.Y - ay * Cos, D(first, DicomTag.ImagePositionPatient, 1), 4);
            Assert.Equal(c.Z + ay * Sin, D(first, DicomTag.ImagePositionPatient, 2), 4);

            // The second slice is one slice spacing further along the normal (superior and tilted).
            double[] p0 = Enumerable.Range(0, 3).Select(i => D(flair[0], DicomTag.ImagePositionPatient, i)).ToArray();
            double[] p1 = Enumerable.Range(0, 3).Select(i => D(flair[1], DicomTag.ImagePositionPatient, i)).ToArray();
            Assert.Equal(0, p1[0] - p0[0], 4);
            Assert.Equal(5 * Sin, p1[1] - p0[1], 4);
            Assert.Equal(5 * Cos, p1[2] - p0[2], 4);
            Assert.Equal(5, D(flair[1], DicomTag.SliceLocation) - D(flair[0], DicomTag.SliceLocation), 4);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>
    /// A 3D series (SWI: its slices are partitions of one slab) is tagged MR Acquisition Type 3D (PS3.3 C.8.3.1) with a 3D sequence
    /// name, where every series used to be 2D.
    /// </summary>
    [Fact]
    public async Task A_three_dimensional_series_is_tagged_3D()
    {
        MrSeries swi = new("SWI", MrSequenceKind.SusceptibilityWeighted, 3.0, 27, 21, 20, 16, 240, 200, PhaseEncodeAxis.LeftRight, 2, 1.2, "test")
        {
            FlipDeg = 15, ThreeDimensional = true,
        };
        var study = new MrStudyResult([new MrSeriesResult(swi, "SWI", Images(swi, (k, i) => 100 + i), null, false, 1)], 1.0, PitchDeg, Centre, (0, Sin, Cos));
        string folder = NewFolder();
        try
        {
            var (_, series) = await Write(folder, study);
            DicomDataset first = series[0][0];
            Assert.Equal("3D", first.GetString(DicomTag.MRAcquisitionType));
            Assert.StartsWith("*swi3d", first.GetString(DicomTag.SequenceName), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task Technique_tags_follow_the_series_kind()
    {
        string folder = NewFolder();
        try
        {
            var (_, series) = await Write(folder);
            DicomDataset flair = series[3][0], dwi = series[1][0];

            Assert.Equal(new[] { "IR", "SE" }, flair.GetValues<string>(DicomTag.ScanningSequence));
            Assert.Equal(new[] { "SK", "MP" }, flair.GetValues<string>(DicomTag.SequenceVariant));
            Assert.Equal("2D", flair.GetString(DicomTag.MRAcquisitionType));
            Assert.Equal(6530, D(flair, DicomTag.RepetitionTime), 6);
            Assert.Equal(108, D(flair, DicomTag.EchoTime), 6);
            Assert.Equal(2127, D(flair, DicomTag.InversionTime), 6);
            Assert.Equal(90, D(flair, DicomTag.FlipAngle), 6);
            Assert.Equal("16", flair.GetString(DicomTag.EchoTrainLength));
            Assert.Equal(3.0, D(flair, DicomTag.MagneticFieldStrength), 6);
            Assert.Equal(42.577478 * 3, D(flair, DicomTag.ImagingFrequency), 4);
            Assert.Equal("1H", flair.GetString(DicomTag.ImagedNucleus));
            Assert.Equal(2, D(flair, DicomTag.NumberOfAverages), 6);
            Assert.Equal("ROW", flair.GetString(DicomTag.InPlanePhaseEncodingDirection));
            Assert.Equal(new ushort[] { 0, 20, 16, 0 }, flair.GetValues<ushort>(DicomTag.AcquisitionMatrix));
            Assert.Equal(100.0 * 200 / 240, D(flair, DicomTag.PercentPhaseFieldOfView), 3);
            Assert.False(flair.Contains(DicomTag.ParallelReductionFactorInPlane));
            Assert.DoesNotContain("FS", flair.GetValues<string>(DicomTag.ScanOptions));

            Assert.Equal(new[] { "EP", "SE" }, dwi.GetValues<string>(DicomTag.ScanningSequence));
            Assert.False(dwi.Contains(DicomTag.InversionTime));
            Assert.Equal("COL", dwi.GetString(DicomTag.InPlanePhaseEncodingDirection));
            Assert.Equal(new ushort[] { 16, 0, 0, 16 }, dwi.GetValues<ushort>(DicomTag.AcquisitionMatrix));
            Assert.Equal(2, dwi.GetSingleValue<double>(DicomTag.ParallelReductionFactorInPlane), 6);
            Assert.Contains("FS", dwi.GetValues<string>(DicomTag.ScanOptions));
            Assert.Equal(42.577478 * 1.5, D(dwi, DicomTag.ImagingFrequency), 4);
            Assert.True(dwi.GetString(DicomTag.SequenceName).Length <= 16);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Diffusion_images_carry_b_value_directionality_and_image_type_and_the_ADC_map_is_in_micro_mm2_per_s()
    {
        string folder = NewFolder();
        try
        {
            var (_, series) = await Write(folder);
            DicomDataset b0 = series[0][0], b1000 = series[1][0], adc = series[2][0];

            Assert.Equal(0, b0.GetSingleValue<double>(DicomTag.DiffusionBValue));
            Assert.Equal(1000, b1000.GetSingleValue<double>(DicomTag.DiffusionBValue));
            Assert.Equal("ISOTROPIC", b1000.GetString(DicomTag.DiffusionDirectionality));
            Assert.Equal(new[] { "ORIGINAL", "PRIMARY", "DIFFUSION", "TRACEW", "SIMULATED" }, b1000.GetValues<string>(DicomTag.ImageType));

            Assert.Equal(new[] { "DERIVED", "PRIMARY", "DIFFUSION", "ADC", "SIMULATED" }, adc.GetValues<string>(DicomTag.ImageType));
            Assert.False(adc.Contains(DicomTag.DiffusionBValue));
            ushort[] stored = Stored(adc);
            int columns = adc.GetSingleValue<ushort>(DicomTag.Columns);
            for (int i = DicomSimulationWriter.BurnedInBandRows * columns; i < stored.Length; i++)
                Assert.Equal(i == 255 ? 4095 : 700 + i, (int)stored[i]);

            Assert.Equal(new[] { "ORIGINAL", "PRIMARY", "", "SIMULATED" }, series[3][0].GetValues<string>(DicomTag.ImageType));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Magnitudes_are_stored_in_proportion_with_the_series_99_9th_percentile_near_4000()
    {
        string folder = NewFolder();
        try
        {
            var (_, series) = await Write(folder);
            List<DicomDataset> flair = series[3];
            int columns = flair[0].GetSingleValue<ushort>(DicomTag.Columns);
            int start = DicomSimulationWriter.BurnedInBandRows * columns;
            ushort[] stored = Stored(flair[1]);
            double scale = stored[^1] / (50 + 0.5 * (stored.Length - 1));
            for (int i = start; i < stored.Length; i++)
                Assert.Equal(scale * (50 + 0.5 * i), stored[i], 0.6);
            Assert.InRange(stored.Skip(start).Max(), 3990, 4010);
            Assert.Equal((ushort)12, flair[1].GetSingleValue<ushort>(DicomTag.BitsStored));
            Assert.Equal(4095, (int)stored[0]); // the band
            double centre = D(flair[1], DicomTag.WindowCenter), width = D(flair[1], DicomTag.WindowWidth);
            Assert.InRange(centre, 300, 3800);
            Assert.InRange(width, 1000, 4100);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Refuses_a_folder_that_already_holds_files()
    {
        string folder = NewFolder();
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "x.txt"), "x", TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAsync<IOException>(() => DicomMrWriter.WriteAsync(new MrDicomRequest(Study(), "Room MR", "MR head", folder), TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(folder, true); }
    }
}
