using FellowOakDicom;
using Olympus.Simulation.Compute;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// A16-10: an acquisition and a Reconstruct… of the same study write the same series through one code path, so their DICOM tag listings
/// agree (dose and acquisition fields, Image Comments, the Olympus reconstruction block) except for the series' identity.
/// </summary>
public class SimulationJobsSeriesTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    /// <summary>The (0008,103E) Series Description: the series' own name, so the one row that may differ.</summary>
    private const string SeriesDescriptionTag = "(0008,103E)", SeriesNumberTag = "(0020,0011)";

    private static bool IsSeriesIdentity(string row) =>
        row.StartsWith(SeriesDescriptionTag, StringComparison.Ordinal) || row.StartsWith(SeriesNumberTag, StringComparison.Ordinal);

    private static DicomDataset FirstFile(SimulationReconstruction row) =>
        DicomFile.Open(Directory.GetFiles(SimulationStore.Default.ReconstructionFolder(row.Uid), "*.dcm").Order().First()).Dataset;

    [Fact]
    public void The_tag_listing_of_a_Reconstruct_series_equals_the_acquisitions_except_the_series_identity()
    {
        using var db = TestDatabase.Create();
        var runner = new IterativeRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Pat;
        try
        {
            var study = NewStudy("Same series");
            var request = Request();
            SimulationJobs.EnqueueAcquisition(study, request);
            Assert.True(SimulationJobs.WaitForIdle(Patience), "the acquisition did not finish");
            var stored = SimulationManager.Get(study.Id)!;
            Assert.True(stored.State == SimulatedStudyState.Complete, $"state {stored.State}: {stored.Error}");

            var settings = ReconstructionSettings.From(SimulationRequestMapper.Settings(stored), request.Recipe);
            SimulationJobs.EnqueueReconstruction(stored, request, new ReconstructionJobSpec("Bone again", settings));
            Assert.True(SimulationJobs.WaitForIdle(Patience), "the reconstruction did not finish");

            var rows = SimulationManager.Reconstructions(study.Id);
            Assert.Equal(2, rows.Count);
            List<string> Listing(SimulationReconstruction row) =>
                SimulationDicomFixture.Normalised(Directory.GetFiles(SimulationStore.Default.ReconstructionFolder(row.Uid), "*.dcm").Order().First());
            List<string> acquisition = Listing(rows[0]), reconstruction = Listing(rows[1]);

            // the dose tags, Image Comments and the private reconstruction block are in the acquisition's series ...
            Assert.Contains(acquisition, r => r.StartsWith("(0018,9345)", StringComparison.Ordinal));
            Assert.Contains(acquisition, r => r.StartsWith("(0020,4000)", StringComparison.Ordinal) && r.EndsWith("Br69 limited to MTF50 7.5 of 8.7 lp/cm", StringComparison.Ordinal));
            Assert.Contains(acquisition, r => r.StartsWith("(0033,1011)", StringComparison.Ordinal) && r.EndsWith("SAFIRE-style", StringComparison.Ordinal));
            // ... and the same ones, row for row, in the Reconstruct… series
            Assert.Equal(acquisition.Where(r => !IsSeriesIdentity(r)), reconstruction.Where(r => !IsSeriesIdentity(r)));
            Assert.Contains(reconstruction, r => r.StartsWith(SeriesDescriptionTag, StringComparison.Ordinal) && r.EndsWith("Bone again", StringComparison.Ordinal));
            Assert.Equal(2, runner.DoseCalls);   // both series read their dose through the job's runner

            // one study, one patient, one frame of reference, one device; two series, numbered in order
            DicomDataset a = FirstFile(rows[0]), b = FirstFile(rows[1]);
            foreach (var tag in new[] { DicomTag.StudyInstanceUID, DicomTag.FrameOfReferenceUID, DicomTag.PatientID, DicomTag.DeviceSerialNumber })
                Assert.Equal(a.GetString(tag), b.GetString(tag));
            Assert.NotEqual(a.GetString(DicomTag.SeriesInstanceUID), b.GetString(DicomTag.SeriesInstanceUID));
            Assert.Equal(["1", "2"], [a.GetString(DicomTag.SeriesNumber), b.GetString(DicomTag.SeriesNumber)]);
            // the fingerprint in the files names the recipe's noise flag where the Phantom QA reader looks (Preview adds quantum noise)
            Assert.True(Olympus_2.Services.Dicom.SimulationFingerprintReader.QuantumNoise(
                Directory.GetFiles(SimulationStore.Default.ReconstructionFolder(rows[1].Uid), "*.dcm").Order().First()));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_Reconstruct_whose_dose_cannot_be_read_is_still_stored_without_the_dose_fields()
    {
        using var db = TestDatabase.Create();
        var runner = new IterativeRunner();
        using var jobs = new JobsScope(acquisitions: runner);
        GlobalConfig.currentUser = Pat;
        try
        {
            var study = NewStudy("Dose fails");
            var request = Request();
            SimulationJobs.EnqueueAcquisition(study, request);
            Assert.True(SimulationJobs.WaitForIdle(Patience), "the acquisition did not finish");
            var stored = SimulationManager.Get(study.Id)!;
            runner.FailDose = true;

            SimulationJobs.EnqueueReconstruction(stored, request, new ReconstructionJobSpec("No dose", ReconstructionSettings.From(SimulationRequestMapper.Settings(stored), request.Recipe)));
            Assert.True(SimulationJobs.WaitForIdle(Patience), "the reconstruction did not finish");

            var rows = SimulationManager.Reconstructions(study.Id);
            Assert.Equal(2, rows.Count);
            Assert.True(FirstFile(rows[0]).Contains(DicomTag.CTDIvol));
            var ds = FirstFile(rows[1]);
            Assert.False(ds.Contains(DicomTag.CTDIvol));
            Assert.False(ds.Contains(DicomTag.XRayTubeCurrent));
            Assert.True(ds.Contains(DicomTag.ImageComments));   // everything else a series carries is still there
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>A runner whose result is a SAFIRE-style series with a limited kernel, and whose dose is a fixed CTDIvol.</summary>
    private sealed class IterativeRunner : ISimulationRunner
    {
        private int _doseCalls;

        public int DoseCalls => Volatile.Read(ref _doseCalls);

        /// <summary>True: <see cref="Dose"/> throws (a dose run that fails).</summary>
        public bool FailDose { get; set; }

        public ComputeBackend Backend => ComputeBackend.Cpu;

        public CtAcquisitionResult Run(CtAcquisitionRequest request, IProgress<PipelineProgress>? progress, CancellationToken cancellationToken)
        {
            var plain = Result(request);
            var fingerprint = plain.Fingerprint with
            {
                ReconKernel = new ReconKernelFingerprint
                {
                    Name = "Br69", Family = ReconKernelFingerprint.SiemensStyleFamily, KeyText = "fake", Limited = true,
                    ImageComments = "Br69 limited to MTF50 7.5 of 8.7 lp/cm",
                },
                Iterative = new IterativeFingerprint
                {
                    Method = "Siemens-style iterative", Profile = "SAFIRE-style", Strength = 3, IKernelKey = "fake", RawLoops = 3, ImageLoops = 3,
                    PriorWeight = 0.5, Kappa = 1.0, PixelMm = 1.0, StrengthTable = "ir-strength@1", TableCalibratedForUnit = true,
                    NoiseRatioBasis = "FBP", SeriesDescription = "Br69 S3 SAFIRE-style",
                },
            };
            return plain with { Fingerprint = fingerprint };
        }

        public SimulationDoseInfo? Dose(CtAcquisitionRequest request, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _doseCalls);
            if (FailDose) throw new InvalidOperationException("The dose run failed.");
            return SimulationDicomFixture.DoseInfo;
        }
    }
}
