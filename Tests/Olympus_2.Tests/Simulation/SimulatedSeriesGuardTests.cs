using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Simulation;

/// <summary>Simulated series are flagged by any marker and refused where they would become real records (plan 3.7).</summary>
public class SimulatedSeriesGuardTests
{
    private static async Task<ImportedSeries> Scan(string folder)
    {
        var result = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        return Assert.Single(result.Series);
    }

    private static async Task<ImportedSeries> WriteSimulated(string folder)
    {
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(folder), null, TestContext.Current.CancellationToken);
        return await Scan(folder);
    }

    /// <summary>A synthetic series in which <paramref name="mark"/> adds exactly one marker to every slice.</summary>
    private static async Task<ImportedSeries> WriteMarked(string folder, Action<DicomDataset> mark, bool implicitVr = false)
    {
        Directory.CreateDirectory(folder);
        var series = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var study = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        for (var i = 0; i < 2; i++)
        {
            var ds = SyntheticDicom.CtSlice(size: 16, z: i * 5, seriesUid: series, studyUid: study, instance: i + 1);
            mark(ds);
            if (implicitVr) ds = new FellowOakDicom.Imaging.Codec.DicomTranscoder(ds.InternalTransferSyntax, DicomTransferSyntax.ImplicitVRLittleEndian).Transcode(ds);
            new DicomFile(ds).Save(Path.Combine(folder, $"s{i}.dcm"));
        }
        return await Scan(folder);
    }

    [Fact]
    public async Task A_series_from_the_simulation_writer_is_flagged()
    {
        using var t = new TempFolder();
        var series = await WriteSimulated(Path.Combine(t.Path, "sim"));
        Assert.True(series.IsSimulated);
        Assert.All(series.Slices, h => Assert.True(h.IsSimulated));
    }

    [Fact]
    public async Task Synthetic_demo_series_are_not_flagged_and_never_carry_the_synthetic_data_tag()
    {
        using var t = new TempFolder();
        var files = SyntheticDicom.WriteCtSeries(t.Path, 3);
        var series = await Scan(t.Path);
        Assert.False(series.IsSimulated);
        Assert.All(files, f => Assert.False(DicomFile.Open(f).Dataset.Contains(SimulationMarkers.SyntheticData)));
    }

    public static TheoryData<string> Markers => new()
    {
        "synthetic-data", "image-type", "patient-name", "manufacturer", "patient-id", "serial", "contributing-equipment",
        "contributing-equipment-model", "private-creator", "private-creator-implicit-vr",
    };

    [Theory]
    [MemberData(nameof(Markers))]
    public async Task Any_single_marker_flags_the_series(string marker)
    {
        using var t = new TempFolder();
        var series = await WriteMarked(t.Path, ds =>
        {
            switch (marker)
            {
                case "synthetic-data": ds.Add(new DicomCodeString(SimulationMarkers.SyntheticData, "YES")); break;
                case "image-type": ds.AddOrUpdate(DicomTag.ImageType, "DERIVED", "SECONDARY", "SIMULATED"); break;
                case "patient-name": ds.AddOrUpdate(DicomTag.PatientName, "SIMULATED^PHANTOM"); break;
                case "manufacturer": ds.AddOrUpdate(DicomTag.Manufacturer, "Olympus simulation"); break;
                case "patient-id": ds.AddOrUpdate(DicomTag.PatientID, "OLYMPUS-SIM-1A2B3C4D"); break;
                case "serial": ds.AddOrUpdate(DicomTag.DeviceSerialNumber, "SIM-1A2B3C4D"); break;
                case "contributing-equipment": ds.Add(Equipment(DicomTag.Manufacturer, "Olympus simulation")); break;
                case "contributing-equipment-model": ds.Add(Equipment(DicomTag.ManufacturerModelName, "Olympus simulation")); break;
                default: ds.Add(new DicomLongString(new DicomTag(0x0033, 0x0010), "OLYMPUS SIMULATION")); break;
            }
        }, implicitVr: marker == "private-creator-implicit-vr");
        Assert.True(series.IsSimulated, marker);
    }

    /// <summary>A Contributing Equipment Sequence with one item from manufacturer "Olympus" whose <paramref name="tag"/> is <paramref name="value"/>.</summary>
    private static DicomSequence Equipment(DicomTag tag, string value)
    {
        var item = new DicomDataset { { DicomTag.Manufacturer, "Olympus" } };
        item.AddOrUpdate(tag, value);
        return new DicomSequence(DicomTag.ContributingEquipmentSequence, item);
    }

    public static TheoryData<string> NearMisses => new() { "serial-prefix-only", "model-name-only", "other-equipment" };

    [Theory]
    [MemberData(nameof(NearMisses))]
    public async Task Look_alike_values_that_a_real_device_could_carry_do_not_flag_the_series(string nearMiss)
    {
        using var t = new TempFolder();
        var series = await WriteMarked(t.Path, ds =>
        {
            switch (nearMiss)
            {
                case "serial-prefix-only": ds.AddOrUpdate(DicomTag.DeviceSerialNumber, "SIM-4711"); break;
                case "model-name-only": ds.AddOrUpdate(DicomTag.ManufacturerModelName, "Simulated CT 64"); break;
                default: ds.Add(Equipment(DicomTag.ManufacturerModelName, "Workstation 9")); break;
            }
        });
        Assert.False(series.IsSimulated, nearMiss);
    }

    [Fact]
    public async Task The_private_creator_is_also_found_when_fo_dicom_reads_the_file()
    {
        using var t = new TempFolder();
        var series = await WriteSimulated(Path.Combine(t.Path, "sim"));
        var header = DicomFileReader.ReadWithFoDicom(series.Slices[0].FilePath).Header!;
        Assert.True(header.IsSimulated);
    }

    [Fact]
    public async Task Save_refuses_a_simulated_series()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        var series = await WriteSimulated(Path.Combine(t.Path, "sim"));
        var request = new SaveSeriesRequest(series, unit.id!.Value, SeriesKinds.Test, ImageSeriesManagerTests.Acr, false, null,
            Array.Empty<string>(), null, null, null, null, null, null);

        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => SeriesSaver.SaveAsync(request, null, TestContext.Current.CancellationToken));
        Assert.Equal(ImportedSeries.SimulatedSaveRefusal, e.Message);
        Assert.Empty(ImageSeriesManager.ForUnit(unit.id!.Value));
    }

    [Fact]
    public async Task A_synthetic_series_still_saves()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 16);
        var series = await Scan(t.Path);
        var request = new SaveSeriesRequest(series, unit.id!.Value, SeriesKinds.Test, ImageSeriesManagerTests.Acr, false, null,
            Array.Empty<string>(), null, null, null, null, null, null);

        var result = await SeriesSaver.SaveAsync(request, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, result.Files);
    }

    [Fact]
    public async Task The_picker_guard_keeps_only_the_real_series()
    {
        using var t = new TempFolder();
        var sim = await WriteSimulated(Path.Combine(t.Path, "sim"));
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "real"), 2, size: 16);
        var real = await Scan(Path.Combine(t.Path, "real"));

        var (allowed, refused) = SimulatedSeriesGuard.Partition(new[] { sim, real });
        Assert.Equal(1, refused);
        Assert.Same(real, Assert.Single(allowed));
    }

    [AvaloniaFact]
    public async Task The_viewer_page_import_skips_simulated_series_and_says_why()
    {
        using var t = new TempFolder();
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(Path.Combine(t.Path, "sim")), null, TestContext.Current.CancellationToken);
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "real"), 2, size: 16, seriesDescription: "Real");
        using var vm = new DicomViewerViewModel();

        await vm.ImportPathsAsync(new[] { t.Path });

        var item = Assert.Single(vm.Series);
        Assert.False(item.Series.IsSimulated);
        Assert.Contains(ImportedSeries.SimulatedRefusal, vm.StatusText);
        Assert.StartsWith("Imported 1 series", vm.StatusText);
    }

    [AvaloniaFact]
    public async Task The_viewer_page_import_of_only_simulated_images_adds_nothing()
    {
        using var t = new TempFolder();
        var folder = Path.Combine(t.Path, "sim");
        await DicomSimulationWriter.WriteAsync(SimulationDicomFixture.Request(folder), null, TestContext.Current.CancellationToken);
        using var vm = new DicomViewerViewModel();

        await vm.ImportPathsAsync(new[] { folder });

        Assert.Empty(vm.Series);
        Assert.Equal(ImportedSeries.SimulatedRefusal, vm.StatusText);
    }
}
