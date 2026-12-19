using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>The DICOM listener (DCM.19): a C-STORE SCP on a free local port, fed synthetic CT slices by fo-dicom's own client.</summary>
[Collection("DicomListener")]   // B4.06: ClinicalNoiseTests points fo-dicom's temporary folder elsewhere for a moment
public sealed class DicomListenerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private static bool CanBind(int port)
    {
        try
        {
            var probe = new TcpListener(IPAddress.Any, port);
            probe.Start();
            probe.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static DicomListener StartListener(TempFolder folder, int port, string aeTitle = "OLYMPUS")
    {
        DicomSetup.EnsureInitialised();
        var listener = new DicomListener { SettleDelay = TimeSpan.FromMilliseconds(300) };
        var state = listener.Apply(new DicomListenerSettings(true, aeTitle, port, folder.Path));
        Assert.Equal(DicomListenerState.Listening, state);
        return listener;
    }

    private static async Task SendAsync(int port, string calledAe, IEnumerable<DicomDataset> slices)
    {
        var client = DicomClientFactory.Create("127.0.0.1", port, false, "TESTSCU", calledAe);
        var failures = new ConcurrentBag<DicomStatus>();
        foreach (var slice in slices)
        {
            await client.AddRequestAsync(new DicomCStoreRequest(new DicomFile(slice))
            {
                OnResponseReceived = (_, response) =>
                {
                    if (response.Status != DicomStatus.Success) failures.Add(response.Status);
                },
            });
        }
        using var timeout = new CancellationTokenSource(Wait);
        await client.SendAsync(timeout.Token);
        Assert.Empty(failures);
    }

    [Fact]
    public async Task A_sent_ct_series_lands_in_one_folder_per_series_and_settles()
    {
        using var folder = new TempFolder();
        var port = FreePort();
        using var listener = StartListener(folder, port);
        var received = new ConcurrentBag<DicomInstanceReceived>();
        var settled = new ConcurrentDictionary<string, DicomSeriesSettled>();
        var bothSettled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        listener.InstanceReceived += received.Add;
        listener.SeriesSettled += s =>
        {
            settled[s.SeriesInstanceUid] = s;
            if (settled.Count == 2) bothSettled.TrySetResult();
        };

        var seriesA = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var seriesB = DicomUIDGenerator.GenerateDerivedFromUUID().UID;
        var slices = Enumerable.Range(1, 3).Select(i => SyntheticDicom.CtSlice(size: 16, z: i * 5, seriesUid: seriesA, instance: i))
            .Concat(Enumerable.Range(1, 2).Select(i => SyntheticDicom.CtSlice(size: 16, z: i * 5, seriesUid: seriesB, instance: i)))
            .ToList();
        await SendAsync(port, "OLYMPUS", slices);
        await bothSettled.Task.WaitAsync(Wait, TestContext.Current.CancellationToken);

        Assert.Equal(5, received.Count);
        Assert.Equal(5, listener.InstancesReceived);
        Assert.Equal(3, settled[seriesA].InstanceCount);
        Assert.Equal(2, settled[seriesB].InstanceCount);
        var folderA = Path.Combine(folder.Path, seriesA);
        Assert.Equal(folderA, settled[seriesA].SeriesFolder);
        var filesA = Directory.GetFiles(folderA, "*.dcm");
        Assert.Equal(3, filesA.Length);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(folder.Path, seriesB), "*.dcm").Length);
        // Each file is named by its SOP Instance UID and is a whole DICOM file of its series.
        foreach (var file in filesA)
        {
            var dataset = DicomFile.Open(file).Dataset;
            Assert.Equal(seriesA, dataset.GetString(DicomTag.SeriesInstanceUID));
            Assert.Equal(dataset.GetString(DicomTag.SOPInstanceUID) + ".dcm", Path.GetFileName(file));
        }
        // No temporary file is left behind.
        var incoming = Path.Combine(folder.Path, DicomListener.IncomingFolderName);
        Assert.True(!Directory.Exists(incoming) || Directory.GetFiles(incoming).Length == 0);
    }

    [Theory]
    [InlineData("OTHER")]
    [InlineData("olympus")]
    public async Task An_association_to_another_called_ae_title_is_rejected(string calledAe)
    {
        using var folder = new TempFolder();
        var port = FreePort();
        using var listener = StartListener(folder, port);

        await Assert.ThrowsAsync<DicomAssociationRejectedException>(() => SendAsync(port, calledAe, [SyntheticDicom.CtSlice(size: 16)]));

        Assert.Equal(1, listener.AssociationsRejected);
        Assert.Equal(0, listener.InstancesReceived);
        Assert.DoesNotContain(Directory.GetDirectories(folder.Path), d => Path.GetFileName(d) != DicomListener.IncomingFolderName);
    }

    [Fact]
    public async Task A_c_echo_to_the_configured_title_succeeds_and_padding_is_ignored()
    {
        using var folder = new TempFolder();
        var port = FreePort();
        using var listener = StartListener(folder, port, " OLYMPUS ");
        var client = DicomClientFactory.Create("127.0.0.1", port, false, "TESTSCU", "OLYMPUS");
        DicomStatus? status = null;
        await client.AddRequestAsync(new DicomCEchoRequest { OnResponseReceived = (_, r) => status = r.Status });
        using var timeout = new CancellationTokenSource(Wait);
        await client.SendAsync(timeout.Token);
        Assert.Equal(DicomStatus.Success, status);
        Assert.Equal("Listening on port " + port + " as OLYMPUS", listener.StatusText);
    }

    [Fact]
    public void Off_does_not_bind_the_port_and_stopping_frees_it()
    {
        using var folder = new TempFolder();
        var port = FreePort();
        using var listener = new DicomListener();
        Assert.Equal(DicomListenerState.Off, listener.Apply(new DicomListenerSettings(false, "OLYMPUS", port, folder.Path)));
        Assert.Equal("Off", listener.StatusText);
        Assert.True(CanBind(port));

        listener.Apply(new DicomListenerSettings(true, "OLYMPUS", port, folder.Path));
        Assert.Equal(DicomListenerState.Listening, listener.State);
        Assert.False(CanBind(port));

        listener.Apply(new DicomListenerSettings(false, "OLYMPUS", port, folder.Path));
        Assert.Equal(DicomListenerState.Off, listener.State);
        Assert.True(CanBind(port));
    }

    [Fact]
    public void A_port_in_use_is_reported_as_failed()
    {
        using var folder = new TempFolder();
        var blocker = new TcpListener(IPAddress.Any, 0);
        blocker.Start();
        try
        {
            var port = ((IPEndPoint)blocker.LocalEndpoint).Port;
            using var listener = new DicomListener();
            Assert.Equal(DicomListenerState.Failed, listener.Apply(new DicomListenerSettings(true, "OLYMPUS", port, folder.Path)));
            Assert.StartsWith($"Could not listen on port {port}: ", listener.StatusText);
        }
        finally
        {
            blocker.Stop();
        }
    }

    [Fact]
    public void Settings_round_trip_through_the_data_folder()
    {
        using var folder = new TempFolder();
        Assert.Equal(DicomListenerSettings.Default, DicomListenerSettings.Load(folder.Path));
        Assert.False(DicomListenerSettings.Default.Enabled);

        var settings = new DicomListenerSettings(true, "  CT_QA  ", 104, @"D:\Inbox");
        Assert.True(DicomListenerSettings.Save(settings, folder.Path));
        var read = DicomListenerSettings.Load(folder.Path);
        Assert.Equal(new DicomListenerSettings(true, "CT_QA", 104, @"D:\Inbox"), read);
        Assert.Equal(@"D:\Inbox", read.ImportFolderPath);

        // A blank folder means the data folder's DicomInbox.
        Assert.True(DicomListenerSettings.Save(settings with { ImportFolder = "  " }, folder.Path));
        Assert.Null(DicomListenerSettings.Load(folder.Path).ImportFolder);
        Assert.EndsWith(DicomListenerSettings.InboxFolderName, DicomListenerSettings.Load(folder.Path).ImportFolderPath);
    }

    [Fact]
    public void An_unreadable_or_out_of_range_file_reads_as_the_defaults()
    {
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, DicomListenerSettings.FileName), "{ not json");
        Assert.Equal(DicomListenerSettings.Default, DicomListenerSettings.Load(folder.Path));

        File.WriteAllText(Path.Combine(folder.Path, DicomListenerSettings.FileName),
            """{ "Enabled": true, "AeTitle": "A\\B", "Port": 70000, "ImportFolder": null }""");
        Assert.Equal(new DicomListenerSettings(true, "OLYMPUS", 11112, null), DicomListenerSettings.Load(folder.Path));
    }

    [Theory]
    [InlineData("OLYMPUS", true)]
    [InlineData(" CT 1 ", true)]
    [InlineData("ABCDEFGHIJKLMNOP", true)]
    [InlineData("ABCDEFGHIJKLMNOPQ", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("A\\B", false)]
    [InlineData("CT\u00c4", false)]
    [InlineData("CT\t1", false)]
    public void Ae_titles_are_checked(string aeTitle, bool valid) =>
        Assert.Equal(valid, DicomListenerSettings.AeTitleProblem(aeTitle) is null);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(11112, true)]
    [InlineData(65535, true)]
    [InlineData(65536, false)]
    public void Ports_are_checked(int port, bool valid) => Assert.Equal(valid, DicomListenerSettings.PortProblem(port) is null);

    [Fact]
    public void Saving_settings_with_a_problem_is_refused()
    {
        using var folder = new TempFolder();
        Assert.Throws<ArgumentException>(() => DicomListenerSettings.Save(new DicomListenerSettings(true, "", 11112, null), folder.Path));
        Assert.False(File.Exists(Path.Combine(folder.Path, DicomListenerSettings.FileName)));
    }

    [Theory]
    [InlineData("1.2.840.10008.1", "1.2.840.10008.1")]
    [InlineData("../evil", ".._evil")]
    [InlineData("a/b\\c:d", "a_b_c_d")]
    [InlineData("", "fallback")]
    [InlineData("..", "fallback")]
    [InlineData("CON", "fallback")]
    [InlineData(".incoming", "fallback")]
    public void Names_made_from_uids_are_safe(string uid, string expected) => Assert.Equal(expected, DicomListener.SafeName(uid, "fallback"));
}
