using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.ViewModels.Simulation.Workspaces;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Review finding 8 of 6B: the set-up's instant CTDIvol asks for a missing dose entry only once an edit settles (the set-up autosave's wait),
/// so typing a kV queues no Dose table job per keystroke, and the waiting jobs of grid voltages the settled set-up no longer needs are
/// dropped; a Pipeline node's replaced stage preview is disposed.
/// </summary>
public class StudyDoseEstimateTests
{
    /// <summary>The set-up autosave's wait and a few of its timer's ticks: the edit has settled.</summary>
    private static readonly TimeSpan Settled = DraftAutosave<string>.DefaultDelay + TimeSpan.FromMilliseconds(600);

    private static async Task Settle()
    {
        var until = DateTime.UtcNow + Settled;
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public async Task A_typed_kV_asks_for_its_dose_entries_once_it_settles_and_drops_the_waiting_jobs_it_no_longer_needs()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { AutoPreview = false, LayoutHintSeen = true });
        var asked = new List<(double Kv, IReadOnlyList<string> Keys)>();
        var dropped = new List<string>();
        var never = new TaskCompletionSource<bool>();   // the jobs never end here: every entry stays "being calculated"
        study.EnsureDose = (unit, kv, bowtie, _) =>
        {
            asked.Add((kv, SimulationDoseTables.GridKvs(unit, kv).Select(g => SimulationDoseTables.EntryKey(unit, g, bowtie)).ToList()));
            return never.Task;
        };
        study.DropDoseJobs = keys => dropped.AddRange(keys);
        await StudyPreviewTests.PumpUntil(() => study.HasSetup, "the set-up did not load");
        // the stored set-up is asked for at once (no edit to wait for); a test that ran before may have asked already
        study.Setup.Kv.Text = "120";
        Dispatcher.UIThread.RunJobs();
        await Settle();
        asked.Clear();
        dropped.Clear();

        var grid = SimulationDoseTables.KvsOf(BuiltInDefinitions.Units.Get("generic-ct-64@1"));   // 80, 100, 120, 140 kV
        // typing 105 then 110 (between grid voltages): nothing is asked for per keystroke
        foreach (var text in new[] { "1", "10", "105", "11", "110" })
        {
            study.Setup.Kv.Text = text;
            Dispatcher.UIThread.RunJobs();
        }
        Assert.Empty(asked);
        Assert.Equal(StudyScreenViewModel.CtdiCalculatingText, study.CtdiText);
        await Settle();
        var first = Assert.Single(asked);
        Assert.Equal(110, first.Kv);
        Assert.Equal(2, first.Keys.Count);   // 100 and 120 kV

        // the set-up settles on the lowest grid voltage: its entry is asked for and the two waiting ones are dropped
        study.Setup.Kv.Text = grid[0].ToString(System.Globalization.CultureInfo.InvariantCulture);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(asked);
        await Settle();
        Assert.Equal(2, asked.Count);
        Assert.Equal(grid[0], asked[1].Kv);
        Assert.Equal(first.Keys.Except(asked[1].Keys).OrderBy(k => k, StringComparer.Ordinal), dropped.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(2, dropped.Count);
    }

    [AvaloniaFact]
    public void A_replaced_stage_preview_is_disposed()
    {
        var node = PipelineNode.CreateAll()[0];
        var first = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        var second = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        node.ShowPreview(first);
        node.ShowPreview(first);   // the same picture again: kept
        first.Lock().Dispose();
        node.ShowPreview(second);
        Assert.Same(second, node.Preview);
        Assert.ThrowsAny<ObjectDisposedException>(() => first.Lock());
        node.ShowPreview(null);
        Assert.ThrowsAny<ObjectDisposedException>(() => second.Lock());
        Assert.False(node.HasPreview);
    }
}
