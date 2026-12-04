using Olympus.Sync.Contracts;
using Olympus.Sync.Tests.Harness;
using Olympus.SyncService;
using Olympus_2.Models;
using Olympus_2.Services.Sync;
using static Olympus.Sync.Tests.Harness.Fixtures;

namespace Olympus.Sync.Tests;

/// <summary>
/// The sync check (pilot evidence, D236): two installations in step and the sync service list the same records with the same
/// hashes; an unsent edit shows as a difference; the file format reads back; the service's evidence command writes its files.
/// </summary>
public sealed class SyncCheckTests
{
    private static IReadOnlyList<SyncCheckEntry> CheckOf(Installation at) =>
        SyncCheckWriter.Collect(at.Context.ConnectionString, at.Context.AssetsRoot);

    private static IReadOnlyList<SyncCheckEntry> ServerCheck(SyncHarness h, out string folder)
    {
        folder = Path.Combine(h.Root, "evidence-" + Guid.NewGuid().ToString("N")[..8]);
        var output = new StringWriter();
        Assert.Equal(0, EvidenceExport.Run([EvidenceExport.CommandName, folder], h.ServiceFolder, output, DateTimeOffset.UtcNow));
        using var reader = new StreamReader(Path.Combine(folder, EvidenceExport.SyncCheckFile));
        var entries = SyncCheck.Read(reader, out var source);
        Assert.Equal("sync service", source);
        return entries;
    }

    [Fact]
    public async Task A_founder_a_joiner_and_the_service_list_the_same_records()
    {
        // The pilot's own path: a founding upload, then a computer that joins.
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a, "SN-1", "North Clinic");
        Assert.True((await SyncEngine.FoundingUploadAsync(a.Context, TestContext.Current.CancellationToken)).Succeeded);
        var b = await h.AddAsync("B", join: true);
        await h.SyncAsync(b);
        h.AddSiteAndUnit(b, "SN-2", "South Clinic");
        await h.SyncAllAsync();

        var onA = CheckOf(a);
        var onB = CheckOf(b);
        var onServer = ServerCheck(h, out _);

        Assert.Equal(2, onA.Count(e => e.Table == "Units"));
        Assert.True(SyncCheck.Compare(onA, onB).Same, Describe(SyncCheck.Compare(onA, onB)));
        Assert.True(SyncCheck.Compare(onA, onServer).Same, Describe(SyncCheck.Compare(onA, onServer)));
    }

    [Fact]
    public async Task An_edit_not_yet_synced_shows_as_a_different_record()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        var b = await h.AddAsync("B");
        h.AddSiteAndUnit(a);
        await h.SyncAllAsync();
        h.As(a, () =>
        {
            var unit = EquipmentManager.GetUnit(h.UnitId(a, "SN-1"))!;
            unit.Notes = "edited, not synced";
            Assert.True(EquipmentManager.EditUnit(unit));
        });

        var difference = SyncCheck.Compare(CheckOf(a), CheckOf(b));
        var changed = Assert.Single(difference.Different, d => d.First.Table == "Units");
        Assert.NotEqual(changed.First.Hash, changed.Second.Hash);
    }

    [Fact]
    public void The_file_reads_back_sorted_and_refuses_anything_else()
    {
        var entries = new[] { new SyncCheckEntry("Units", "u2", "h2"), new SyncCheckEntry("Sites", "s1", "h1"), new SyncCheckEntry("Units", "u1", "h3") };
        var text = new StringWriter();
        SyncCheck.Write(text, "Laptop\n1", new DateTimeOffset(2026, 12, 11, 17, 2, 11, TimeSpan.Zero), entries);

        Assert.StartsWith(SyncCheck.Header + "\n# source: Laptop 1\n# made: 2026-12-11T17:02:11Z\nSites\ts1\th1\nUnits\tu1\th3\nUnits\tu2\th2\n",
            text.ToString(), StringComparison.Ordinal);
        var back = SyncCheck.Read(new StringReader(text.ToString()), out var source);
        Assert.Equal("Laptop 1", source);
        Assert.Equal(entries.OrderBy(e => e.Table, StringComparer.Ordinal).ThenBy(e => e.Uid, StringComparer.Ordinal), back);

        Assert.Throws<FormatException>(() => SyncCheck.Read(new StringReader("Table,Uid\n"), out _));
        Assert.Throws<FormatException>(() => SyncCheck.Read(new StringReader(SyncCheck.Header + "\nUnits\tu1\n"), out _));
    }

    [Fact]
    public void Compare_names_records_on_one_side_only_and_those_that_differ()
    {
        SyncCheckEntry[] first = [new("Sites", "s1", "h1"), new("Units", "u1", "h2"), new("Units", "u2", "h3")];
        SyncCheckEntry[] second = [new("Sites", "s1", "h1"), new("Units", "u1", "hX"), new("Units", "u3", "h4")];

        var difference = SyncCheck.Compare(first, second);
        Assert.False(difference.Same);
        Assert.Equal("u2", Assert.Single(difference.OnlyInFirst).Uid);
        Assert.Equal("u3", Assert.Single(difference.OnlyInSecond).Uid);
        Assert.Equal("u1", Assert.Single(difference.Different).First.Uid);
        Assert.True(SyncCheck.Compare(first, first).Same);
    }

    [Fact]
    public async Task The_service_evidence_has_its_tables_and_keeps_spreadsheet_formulas_out()
    {
        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        h.AddSiteAndUnit(a);
        await h.SyncAsync(a);
        h.Service<Olympus.SyncService.Data.AccessLogStore>().Add(new Olympus.SyncService.Data.AccessLogEntry(DateTimeOffset.UtcNow, null, null,
            "GET", "=HYPERLINK(\"http://x\")", 404, null, null, false));

        ServerCheck(h, out var folder);
        foreach (var file in new[] { "conflicts.csv", "access-log.csv", "rows-by-table.csv" })
            Assert.True(File.Exists(Path.Combine(folder, file)), file);
        var log = File.ReadAllText(Path.Combine(folder, "access-log.csv"));
        Assert.StartsWith("Id,At,AccountUid,DeviceUid,Method,Path,Status,Tables,RowCount,PatientFieldsSent,Refused", log, StringComparison.Ordinal);
        Assert.Contains("\"'=HYPERLINK(\"\"http://x\"\")\"", log, StringComparison.Ordinal);
        Assert.Contains("Units,", File.ReadAllText(Path.Combine(folder, "rows-by-table.csv")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_evidence_command_needs_a_folder_of_its_own_and_a_row_store()
    {
        var output = new StringWriter();
        Assert.Equal(2, EvidenceExport.Run([EvidenceExport.CommandName], Path.GetTempPath(), output, DateTimeOffset.UtcNow));
        Assert.Equal(2, EvidenceExport.Run([EvidenceExport.CommandName, "x"], Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), output,
            DateTimeOffset.UtcNow));

        using var h = new SyncHarness();
        var a = await h.AddAsync("A");
        await h.SyncAsync(a);
        foreach (var owned in new[] { "", "access-log", "access-log/copied", "backups", "blobs" })
            Assert.Equal(2, EvidenceExport.Run([EvidenceExport.CommandName, Path.Combine(h.ServiceFolder, owned)], h.ServiceFolder, output, DateTimeOffset.UtcNow));
        Assert.False(File.Exists(Path.Combine(h.ServiceFolder, EvidenceExport.SyncCheckFile)));
    }

    private static string Describe(SyncCheckDifference d) =>
        $"only first: {string.Join(", ", d.OnlyInFirst.Take(5))}; only second: {string.Join(", ", d.OnlyInSecond.Take(5))}; different: {string.Join(", ", d.Different.Take(5))}";
}
