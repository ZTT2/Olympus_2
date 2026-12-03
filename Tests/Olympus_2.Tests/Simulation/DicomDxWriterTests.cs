using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FellowOakDicom;
using Olympus.Simulation.Geometry;
using Olympus.Simulation.Physics.Radiography;
using Olympus.Simulation.Pipeline;
using Olympus_2.Services.Dicom;
using Xunit;

namespace Olympus_2.Tests.Simulation;

public class DicomDxWriterTests
{
    private static RadiographResult Small()
    {
        const int Size = 64;
        var g = ProjectionGeometry.AnteriorPosterior(Vec3.Zero, 150, 1829, 0.139, Size, Size);
        return new RadiographResult
        {
            View = RadiographView.ChestPa, Geometry = g, PatientOrientation = "L\\F", Technique = new TubeTechnique(120, 12, 2.7), Mode = ExposureMode.Aec,
            Mas = 2.5, Grid = true, Columns = Size, Rows = Size, FieldWidthMm = 8, FieldHeightMm = 8,
            ForProcessing = Enumerable.Range(0, Size * Size).Select(i => (ushort)(i % 1000 + 300)).ToArray(),
            ForPresentation = Enumerable.Range(0, Size * Size).Select(i => (ushort)(i % 4096)).ToArray(),
            ExposureIndex = 297, TargetExposureIndex = 300, DeviationIndex = -0.04, IncidentAirKermaMGy = 0.12, EntranceSurfaceAirKermaMGy = 0.16,
            DapGyCm2 = 0.09, SourceToSkinMm = 1500,
            OrganDoses = new OrganDoseReport([new TissueDose("Lung", 0.12, 0.05, 900), new TissueDose("Breast", 0.12, 0.0, 0)], 0.012, "test"),
            ScatterToPrimary = 0.3, Histories = 1000, Seconds = new Dictionary<string, double>(),
        };
    }

    [Fact]
    public async Task Writes_presentation_processing_and_dose_report_in_one_simulated_study()
    {
        string folder = Path.Combine(Path.GetTempPath(), "olympus-dx-writer-" + Guid.NewGuid().ToString("N"));
        try
        {
            DxDicomResult w = await DicomDxWriter.WriteAsync(new DxDicomRequest(Small(), "Room DX", "Chest X-ray, PA and lateral", folder) { StudyKey = "k1" },
                TestContext.Current.CancellationToken);
            DicomDataset present = (await DicomFile.OpenAsync(w.ForPresentationFile)).Dataset;
            DicomDataset process = (await DicomFile.OpenAsync(w.ForProcessingFile)).Dataset;
            DicomDataset dose = (await DicomFile.OpenAsync(w.DoseReportFile)).Dataset;

            Assert.Equal(DicomDxWriter.DxForPresentation, present.GetString(DicomTag.SOPClassUID));
            Assert.Equal(DicomDxWriter.DxForProcessing, process.GetString(DicomTag.SOPClassUID));
            Assert.Equal(DicomDxWriter.XRayRadiationDoseSr, dose.GetString(DicomTag.SOPClassUID));
            foreach (DicomDataset ds in new[] { present, process, dose })
            {
                Assert.True(SimulationMarkers.IsSimulated(ds));
                Assert.Equal(w.StudyUid, ds.GetString(DicomTag.StudyInstanceUID));
            }
            Assert.Equal("120", present.GetString(DicomTag.KVP));
            Assert.Equal(2500, present.GetSingleValue<int>(DicomTag.ExposureInuAs));
            Assert.Equal("PA", present.GetString(DicomTag.ViewPosition));
            Assert.Equal(297.0, double.Parse(present.GetString(DicomTag.ExposureIndex), System.Globalization.CultureInfo.InvariantCulture), 3);
            Assert.Equal("FOR PROCESSING", process.GetString(DicomTag.PresentationIntentType));
            Assert.Equal((ushort)12, present.GetSingleValue<ushort>(DicomTag.BitsStored));

            // The dose report holds the DAP (Gy·m²) in its irradiation event.
            DicomDataset ev = dose.GetSequence(DicomTag.ContentSequence).Single(i =>
                i.GetSequence(DicomTag.ConceptNameCodeSequence).First().GetString(DicomTag.CodeValue) == "113706");
            DicomDataset dap = ev.GetSequence(DicomTag.ContentSequence).Single(i =>
                i.GetSequence(DicomTag.ConceptNameCodeSequence).First().GetString(DicomTag.CodeValue) == "122130");
            double gym2 = double.Parse(dap.GetSequence(DicomTag.MeasuredValueSequence).First().GetString(DicomTag.NumericValue), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(0.09e-4, gym2, 9);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task Refuses_a_folder_that_already_holds_files()
    {
        string folder = Path.Combine(Path.GetTempPath(), "olympus-dx-writer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "x.txt"), "x", TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAsync<IOException>(() => DicomDxWriter.WriteAsync(new DxDicomRequest(Small(), "Room DX", "Chest", folder), TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(folder, true); }
    }
}
