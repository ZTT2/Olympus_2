using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using Olympus.PhantomQa.Nm;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>The SUV header values a PET series carries into a phantom analysis, read from its DICOM file (B5.12).</summary>
public class PhantomQaSeriesNuclearTests
{
    [Theory]
    [InlineData("101530", 10 * 3600 + 15 * 60 + 30.0)]
    [InlineData("0930", 9 * 3600 + 30 * 60.0)]
    [InlineData("08", 8 * 3600.0)]
    [InlineData("073000.500000", 7 * 3600 + 30 * 60 + 0.5)]
    [InlineData("10:15:30", 10 * 3600 + 15 * 60 + 30.0)]
    public void A_DICOM_time_is_seconds_after_midnight(string time, double seconds) => Assert.Equal(seconds, PhantomQaSeries.SecondsOfDay(time));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("noon")]
    public void A_bad_time_is_none(string? time) => Assert.Null(PhantomQaSeries.SecondsOfDay(time));

    [Fact]
    public async System.Threading.Tasks.Task A_PET_file_carries_its_dose_weight_times_and_units_into_the_series()
    {
        var folder = Directory.CreateTempSubdirectory("pet-suv").FullName;
        try
        {
            DicomSetup.EnsureInitialised();
            var study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
            var series = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
            for (int k = 0; k < 3; k++)
            {
                var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
                {
                    { DicomTag.SOPClassUID, DicomUID.PositronEmissionTomographyImageStorage },
                    { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID().UID },
                    { DicomTag.StudyInstanceUID, study }, { DicomTag.SeriesInstanceUID, series },
                    { DicomTag.Modality, "PT" }, { DicomTag.PatientID, "P1" }, { DicomTag.PatientName, "Phantom^PET" },
                    { DicomTag.Rows, (ushort)16 }, { DicomTag.Columns, (ushort)16 }, { DicomTag.BitsAllocated, (ushort)16 }, { DicomTag.BitsStored, (ushort)16 },
                    { DicomTag.HighBit, (ushort)15 }, { DicomTag.PixelRepresentation, (ushort)0 }, { DicomTag.SamplesPerPixel, (ushort)1 },
                    { DicomTag.PhotometricInterpretation, "MONOCHROME2" }, { DicomTag.PixelSpacing, "4\\4" }, { DicomTag.SliceThickness, "4" },
                    { DicomTag.ImageOrientationPatient, "1\\0\\0\\0\\1\\0" }, { DicomTag.ImagePositionPatient, $"-30\\-30\\{k * 4}" }, { DicomTag.InstanceNumber, (k + 1).ToString() },
                    { DicomTag.Units, "BQML" }, { DicomTag.DecayCorrection, "START" }, { DicomTag.PatientWeight, "70" }, { DicomTag.AcquisitionTime, "110000" },
                    { DicomTag.RescaleSlope, "1" }, { DicomTag.RescaleIntercept, "0" },
                };
                var item = new DicomDataset
                {
                    { DicomTag.RadionuclideTotalDose, "100000000" }, { DicomTag.RadionuclideHalfLife, "6586.2" }, { DicomTag.RadiopharmaceuticalStartTime, "100000" },
                };
                ds.Add(new DicomSequence(DicomTag.RadiopharmaceuticalInformationSequence, item));
                var pixels = new MemoryByteBuffer(new byte[16 * 16 * 2]);
                ds.Add(new DicomOtherWord(DicomTag.PixelData, pixels));
                await new DicomFile(ds).SaveAsync(Path.Combine(folder, $"s{k}.dcm"));
            }
            var scan = await DicomSeriesLoader.ScanAsync([folder], null, TestContext.Current.CancellationToken);
            var qa = PhantomQaSeries.From(scan.Series.Single(), cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal("BQML", qa.Attributes[NmAttributes.Units]);
            Assert.Equal(70, qa.Number(NmAttributes.WeightKg));
            Assert.Equal(1e8, qa.Number(NmAttributes.InjectedDoseBq));
            Assert.Equal(6586.2, qa.Number(NmAttributes.HalfLifeSeconds));
            Assert.Equal(36000, qa.Number(NmAttributes.InjectionSeconds));
            Assert.Equal(39600, qa.Number(NmAttributes.ScanSeconds));
            var (factor, why) = NmAttributes.SuvFactor(qa);
            Assert.Null(why);
            Assert.Equal(70000 / (1e8 * Math.Pow(2, -3600 / 6586.2)), factor!.Value, 9);
            Assert.DoesNotContain(qa.Attributes.Values, v => v.Contains("Phantom^PET", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
