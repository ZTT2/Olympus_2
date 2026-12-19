using System.Net;
using System.Net.Sockets;
using FellowOakDicom;
using FellowOakDicom.IO;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>Phantomless QA (B4.06): the global noise level, the listener's clinical AE title and monitor, the store, the trend and the view.</summary>
[Collection("DicomListener")]
public class ClinicalNoiseTests
{
    public ClinicalNoiseTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A noisy axial CT slice: a 40 HU body (radius 25 mm) in air, Gaussian noise of <paramref name="sigma"/> HU.</summary>
    private static DicomDataset Slice(string seriesUid, int instance, double sigma, int seed, string? imageType = "ORIGINAL\\PRIMARY\\AXIAL")
    {
        var random = new Random(seed);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
        var ds = SyntheticDicom.CtSlice(size: 128, spacing: 0.5, z: instance * 5, seriesUid: seriesUid, instance: instance,
            hu: (x, y) => (x * x + y * y < 25 * 25 ? 40 : -1000) + sigma * Gauss(), seriesDescription: "Abdomen routine");
        ds.AddOrUpdate(DicomTag.ProtocolName, "Abdomen routine");
        if (imageType is not null) ds.AddOrUpdate(DicomTag.ImageType, imageType.Split('\\'));
        return ds;
    }

    private static (ClinicalNoiseMonitor Monitor, List<ClinicalNoiseSeries> Stored) Monitor(int? unit = 7)
    {
        var stored = new List<ClinicalNoiseSeries>();
        var monitor = new ClinicalNoiseMonitor((_, _) => unit, s =>
        {
            stored.Add(s);
            return true;
        });
        return (monitor, stored);
    }

    [Theory]
    [InlineData(5.0)]
    [InlineData(12.0)]
    [InlineData(25.0)]
    public void The_global_noise_level_is_the_noise_of_a_uniform_region(double sigma)
    {
        var random = new Random(3);
        const int size = 256;
        var hu = new float[size * size];
        for (var i = 0; i < hu.Length; i++)
        {
            int x = i % size;
            double gauss = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            // Soft tissue on the left, air on the right: the edge's large SDs sit in the tail and leave the mode alone.
            hu[i] = (float)((x < size * 0.6 ? 50 : -1000) + sigma * gauss);
        }
        var histogram = new NoiseHistogram(NoiseMethod.Default.BinHu);
        var added = GlobalNoiseLevel.AddImage(hu, size, size, 0.6, NoiseMethod.Default, histogram);

        Assert.True(added > 10000);
        Assert.InRange(histogram.Mode()!.Value, sigma * 0.95, sigma * 1.05);
    }

    [Fact]
    public void Too_few_soft_tissue_samples_give_no_mode()
    {
        var histogram = new NoiseHistogram(0.2);
        for (var i = 0; i < NoiseHistogram.MinCount - 1; i++) histogram.Add(10);
        Assert.Null(histogram.Mode());
        Assert.Equal("GNL 0–100 HU, 6 mm", NoiseMethod.Default.Key);
    }

    [Fact]
    public void A_settled_series_is_stored_as_numbers_with_its_header_values()
    {
        var (monitor, stored) = Monitor();
        var uid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        for (var i = 1; i <= 6; i++) Assert.True(monitor.Receive(Slice(uid, i, 10, i)));
        Assert.Equal(1, monitor.PendingSeries);

        monitor.Sweep(DateTime.UtcNow);                       // not quiet long enough yet
        Assert.Empty(stored);
        monitor.Sweep(DateTime.UtcNow + monitor.SettleDelay + TimeSpan.FromSeconds(1));

        var row = Assert.Single(stored);
        Assert.Equal(7, row.UnitId);
        Assert.InRange(row.NoiseHu, 9.3, 10.7);
        Assert.Equal(6, row.ImageCount);
        Assert.Equal(ClinicalNoiseStore.Hash(uid), row.SeriesUidHash);
        Assert.Equal(("Abdomen routine", 120.0, 12.3, 5.0, "STANDARD"), (row.Protocol, row.Kvp, row.CtdivolMgy, row.SliceThicknessMm, row.Kernel));
        Assert.Equal(new DateTime(2026, 11, 7), row.SeriesDate);
        Assert.Equal(0, monitor.PendingSeries);
        Assert.Equal(1, monitor.SeriesStored);
    }

    [Theory]
    [InlineData("ORIGINAL\\PRIMARY\\LOCALIZER")]
    [InlineData("DERIVED\\SECONDARY\\REFORMATTED")]
    public void Localisers_and_reformats_are_not_measured(string imageType)
    {
        var (monitor, _) = Monitor();
        Assert.False(monitor.Receive(Slice("1.2.3", 1, 10, 1, imageType)));
        Assert.Equal(1, monitor.ImagesSkipped);
    }

    [Fact]
    public void The_protocol_is_the_protocol_name_only_and_long_values_are_cut()
    {
        var ds = Slice("1.2.9", 1, 10, 1);
        ds.Remove(DicomTag.ProtocolName);
        ds.AddOrUpdate(DicomTag.SeriesDescription, "DOE^JANE 1961 abdomen");
        ds.AddOrUpdate(DicomTag.ConvolutionKernel, new string('K', 100));
        var header = ClinicalNoiseMonitor.Header(ds);
        Assert.Null(header.Protocol);
        Assert.Equal(64, header.Kernel!.Length);

        ds.AddOrUpdate(DicomTag.ProtocolName, new string('P', 80));
        Assert.Equal(64, ClinicalNoiseMonitor.Header(ds).Protocol!.Length);
    }

    [Fact]
    public void Waiting_series_are_capped()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < ClinicalNoiseMonitor.MaxPendingSeries; i++) Assert.True(monitor.Receive(Slice("1.3." + i, 1, 10, i)));
        Assert.False(monitor.Receive(Slice("1.3.999", 1, 10, 1)));                  // one series too many
        Assert.True(monitor.Receive(Slice("1.3.0", 2, 10, 2)));                     // a waiting series still takes images
        Assert.Equal(ClinicalNoiseMonitor.MaxPendingSeries, monitor.PendingSeries);
    }

    [Fact]
    public void A_coronal_image_is_not_measured()
    {
        var ds = Slice("1.2.3", 1, 10, 1);
        ds.AddOrUpdate(DicomTag.ImageOrientationPatient, "1", "0", "0", "0", "0", "-1");
        Assert.Equal("not axial", ClinicalNoiseMonitor.Skip(ds));
    }

    [Fact]
    public void Images_of_a_unit_not_measured_and_short_series_store_nothing()
    {
        var (off, offStored) = Monitor(unit: null);
        Assert.False(off.Receive(Slice("1.2.4", 1, 10, 1)));
        off.Flush();
        Assert.Empty(offStored);

        var (monitor, stored) = Monitor();
        for (var i = 1; i < ClinicalNoiseMonitor.MinImages; i++) monitor.Receive(Slice("1.2.5", i, 10, i));
        monitor.Flush();
        Assert.Empty(stored);
    }

    [Fact]
    public void The_clinical_AE_title_must_differ_and_is_kept_trimmed()
    {
        var folder = Directory.CreateTempSubdirectory("olympus-clinical-ae").FullName;
        try
        {
            var settings = DicomListenerSettings.Default with { ClinicalAeTitle = " OLYMPUS " };
            Assert.Equal("The clinical AE title must differ from the AE title.", settings.Problem);
            Assert.NotNull((settings with { ClinicalAeTitle = "BAD\\AE" }).Problem);
            Assert.Null((settings with { ClinicalAeTitle = "  " }).Problem);

            Assert.True(DicomListenerSettings.Save(settings with { ClinicalAeTitle = " OLY_NOISE " }, folder));
            var read = DicomListenerSettings.Load(folder);
            Assert.Equal("OLY_NOISE", read.ClinicalAeTitle);

            using var listener = new DicomListener();
            listener.Apply(read with { Enabled = false });
            Assert.False(listener.IsClinicalAe("OLY_NOISE"));             // no monitor attached
            listener.ClinicalMonitor = Monitor().Monitor;
            Assert.True(listener.IsClinicalAe(" OLY_NOISE"));
            Assert.True(listener.AcceptsCalledAe("OLY_NOISE"));
            Assert.True(listener.AcceptsCalledAe("OLYMPUS"));
            Assert.False(listener.IsClinicalAe("OLYMPUS"));
            Assert.False(listener.AcceptsCalledAe("OTHER"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_store_is_opt_in_audited_deduplicated_and_goes_with_its_unit()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-555");
        var id = unit.id!.Value;
        Assert.Empty(ClinicalNoiseStore.MonitoredUnits());

        ClinicalNoiseStore.SetMonitored(id, true, "Admin");
        ClinicalNoiseStore.SetMonitored(id, true, "Admin");          // no second row, no second entry
        Assert.Equal(new[] { id }, ClinicalNoiseStore.MonitoredUnits());
        using (var connection = db.Open())
            Assert.Equal(1L, Db.Scalar<long>(connection, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Unit' AND EntityID = $id AND Field = $f AND NewValue = 'Yes'",
                ("$id", id.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("$f", ClinicalNoiseStore.AuditField)));

        var row = new ClinicalNoiseSeries { UnitId = id, SeriesDate = new DateTime(2026, 12, 1), SeriesUidHash = ClinicalNoiseStore.Hash("9.9")!, NoiseHu = 11.2, ImageCount = 40, Method = NoiseMethod.Default.Key };
        Assert.True(ClinicalNoiseStore.Add(row));
        Assert.False(ClinicalNoiseStore.Add(row with { NoiseHu = 12 }));
        var read = Assert.Single(ClinicalNoiseStore.ForUnits(new[] { id }));
        Assert.Equal((11.2, 40, new DateTime(2026, 12, 1)), (read.NoiseHu, read.ImageCount, read.SeriesDate));
        Assert.Equal(TimeSpan.Zero, read.ReceivedDate!.Value.TimeOfDay);            // the day only

        EquipmentManager.DeleteUnit(unit.id);
        Assert.Empty(ClinicalNoiseStore.ForUnits(new[] { id }));
        Assert.Empty(ClinicalNoiseStore.MonitoredUnits());
    }

    [Fact]
    public void The_monitor_finds_a_turned_on_unit_by_serial_and_stores_no_patient_detail()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "SYN-DEVICE");
        using var monitor = new ClinicalNoiseMonitor(null, null);
        Assert.False(monitor.Receive(Slice("1.5.1", 1, 10, 1)));    // not turned on yet

        ClinicalNoiseStore.SetMonitored(unit.id!.Value, true, "Admin");
        monitor.UnitsChanged();
        for (var i = 1; i <= 5; i++) Assert.True(monitor.Receive(Slice("1.5.2", i, 8, i)));
        monitor.Flush();

        var row = Assert.Single(ClinicalNoiseStore.ForUnits(new[] { unit.id!.Value }));
        Assert.InRange(row.NoiseHu, 7.4, 8.6);
        using var connection = db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM ClinicalNoiseSeries";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var text = reader.IsDBNull(i) ? string.Empty : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture)!;
                Assert.DoesNotContain(SyntheticDicom.PatientName, text);
                Assert.DoesNotContain(SyntheticDicom.PatientId, text);
                Assert.NotEqual("1.5.2", text);
            }
    }

    private static List<ClinicalNoiseSeries> Days(params double[] noise) =>
        noise.Select((n, i) => new ClinicalNoiseSeries
        {
            Id = i + 1, UnitId = 1, SeriesDate = new DateTime(2026, 11, 1).AddDays(i), Protocol = "Head", Kernel = "H30s", SliceThicknessMm = 5,
            NoiseHu = n, Kvp = 120, CtdivolMgy = 50, SeriesUidHash = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }).ToList();

    [Fact]
    public void A_protocol_whose_noise_climbs_for_five_days_is_drifting()
    {
        var rows = ClinicalNoiseTrends.Rows(Days(4, 4.1, 3.9, 4, 4.05, 4.2, 4.3, 4.4, 4.5, 4.6), _ => "CT 1");
        var row = Assert.Single(rows);
        Assert.Equal("Drifting up", row.DriftState);
        Assert.Contains("5 days rising", row.DriftText);
        Assert.Equal("Warning", row.DriftClass);
        var chart = ClinicalNoiseTrends.Chart(row)!;
        Assert.Equal(10, chart.Series[0].Points.Count);
        Assert.Equal("CT 1 · Head · H30s · 5 mm", chart.Title);

        Assert.Equal("Steady", ClinicalNoiseTrends.Rows(Days(4, 4.1, 3.9, 4, 4.05, 3.95, 4.1, 3.9, 4, 4.02), _ => "CT 1")[0].DriftState);
        Assert.Equal("Too few days", ClinicalNoiseTrends.Rows(Days(4, 5, 6), _ => "CT 1")[0].DriftState);

        // Kernels are compared apart.
        var mixed = Days(4, 4.1).Concat(Days(9).Select(s => s with { Kernel = "B70f", SeriesUidHash = "x" })).ToList();
        Assert.Equal(2, ClinicalNoiseTrends.Rows(mixed, _ => "CT 1").Count);
    }

    [Fact]
    public async Task The_view_turns_a_unit_on_and_shows_its_rows()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var (_, unit) = db.AddSiteAndUnit(serial: "CT-9");
        var id = unit.id!.Value;
        var units = new Dictionary<int, Units> { [id] = unit };
        var vm = new ClinicalNoiseViewModel(canEdit: true);

        await vm.Load(units, unit);
        Assert.False(vm.IsMeasured);
        Assert.Equal("This unit's clinical images are not measured", vm.Summary);

        vm.IsMeasured = true;
        Assert.Contains(id, ClinicalNoiseStore.MonitoredUnits());
        foreach (var s in Days(10, 11)) ClinicalNoiseStore.Add(s with { UnitId = id });
        await vm.Load(units, unit);
        Assert.True(vm.IsMeasured);
        Assert.True(vm.HasRows);
        Assert.Equal("2 series · 1 protocol", vm.Summary);

        await vm.Load(units, null);
        Assert.False(vm.CanSwitch);
        Assert.Equal("Choose a unit to turn measuring on or off.", vm.SwitchHint);
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static async Task<List<DicomStatus>> SendAsync(int port, string calledAe, IEnumerable<DicomDataset> slices)
    {
        var client = DicomClientFactory.Create("127.0.0.1", port, false, "TESTSCU", calledAe);
        var statuses = new List<DicomStatus>();
        foreach (var slice in slices)
            await client.AddRequestAsync(new DicomCStoreRequest(new DicomFile(slice)) { OnResponseReceived = (_, r) => { lock (statuses) statuses.Add(r.Status); } });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await client.SendAsync(timeout.Token);
        return statuses;
    }

    [Fact]
    public async Task Clinical_AE_writes_no_temporary_file()
    {
        Assert.NotNull(DicomListenerService.ReceiveStreamField);                 // fo-dicom still keeps its receive stream where we set it
        using var inbox = new TempFolder();
        using var temp = new TempFolder();
        var created = 0;
        using var watcher = new FileSystemWatcher(temp.Path) { IncludeSubdirectories = true, EnableRaisingEvents = true };
        watcher.Created += (_, _) => Interlocked.Increment(ref created);
        var previous = TemporaryFile.StoragePath;
        TemporaryFile.StoragePath = temp.Path;
        try
        {
            DicomSetup.EnsureInitialised();
            var (monitor, _) = Monitor();
            using var listener = new DicomListener { ClinicalMonitor = monitor };
            var port = FreePort();
            Assert.Equal(DicomListenerState.Listening,
                listener.Apply(new DicomListenerSettings(true, "OLYMPUS", port, inbox.Path) { ClinicalAeTitle = "OLY_NOISE" }));

            var uid = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
            var statuses = await SendAsync(port, "OLY_NOISE", Enumerable.Range(1, 5).Select(i => Slice(uid, i, 10, i)));
            Assert.Equal(5, statuses.Count(s => s == DicomStatus.Success));
            Assert.Equal(1, monitor.PendingSeries);                                   // measured in memory
            await Task.Delay(300, TestContext.Current.CancellationToken);
            Assert.Equal(0, Volatile.Read(ref created));
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Path, "*", SearchOption.AllDirectories));
            Assert.Empty(Directory.EnumerateFiles(inbox.Path, "*", SearchOption.AllDirectories));

            // The phantom AE title still receives through fo-dicom's temporary file (so the check above would have seen one).
            Assert.All(await SendAsync(port, "OLYMPUS", [Slice(DicomUIDGenerator.GenerateDerivedFromUUID().UID, 1, 10, 1)]),
                s => Assert.Equal(DicomStatus.Success, s));
            await Task.Delay(300, TestContext.Current.CancellationToken);
            Assert.True(Volatile.Read(ref created) > 0);
        }
        finally
        {
            TemporaryFile.StoragePath = previous ?? Path.GetTempPath();
        }
    }
}
