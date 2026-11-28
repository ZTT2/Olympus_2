using Avalonia.Headless.XUnit;
using Olympus.Simulation.Criteria;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct;
using Olympus.Simulation.Pipeline;
using Olympus.Simulation.Truth;
using Olympus_2.Services.Simulation;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.StudyPreviewTests;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Steps 6.7b and 6.7c in the app: the Ground truth tab measures the reconstruction, shows the spectrum estimate until the noise-free
/// reference is made, judges against the selected criteria table and family, applies the window preset of a selected row, draws the
/// ROIs, and exports CSV. The volumes are flat (0 HU water) so the verdicts are known.
/// </summary>
public class GroundTruthTabTests
{
    private static readonly PhantomDefinition Acr = BuiltInDefinitions.Phantoms.Get("acr-ct-464@1");

    private static CtImageVolume Flat(float hu = 0)
    {
        const int n = 128;
        const double fov = 250, spacing = fov / n, first = -fov / 2 + spacing / 2;
        double[] zs = [0.0, 40.0, 80.0];
        return new CtImageVolume
        {
            Columns = n, Rows = n, PixelSpacingMm = spacing, SliceThicknessMm = 5, FirstPixelCentreMm = (first, first), SliceCentresZMm = zs,
            Hu = Enumerable.Repeat(hu, zs.Length * n * n).ToArray(), Method = "FBP", Kernel = "Standard",
        };
    }

    private static GroundTruthSource Source() => new("folder", new CtAcquisitionRequest
    {
        Phantom = Acr, Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1"), Kv = 120, MAs = 200, Recipe = SimulationRecipe.Realistic,
        SliceZMm = [0.0, 40.0, 80.0], SliceThicknessMm = 5,
    }, Acr, "Adult Head");

    [AvaloniaFact]
    public async Task The_tab_shows_estimates_then_true_values_and_judges_them_by_the_selected_table()
    {
        using var reference = new SemaphoreSlim(0);
        CtAcquisitionRequest? asked = null;
        using var tab = new GroundTruthTabViewModel
        {
            ReadVolume = (_, _) => Flat(),
            RunReference = (request, _, token) =>
            {
                asked = request;
                reference.Wait(token);
                return Flat();
            },
        };
        AcrWindow? window = null;
        string? shownRoi = null;
        var drawn = 0;
        tab.ApplyWindow = w => window = w;
        tab.ShowRois = (rois, selected) => { drawn = rois.Count; shownRoi = selected; };

        var work = tab.Load(Source());
        Assert.Equal("The true values are worked out when this tab is shown.", tab.StatusText);
        tab.IsActive = true;
        await PumpUntil(() => tab.HasResults, "the first measurement did not arrive");
        Assert.Equal(ProtocolFamily.AdultHead, tab.SelectedFamily.Family);   // from the scan preset
        Assert.Equal(GroundTruthTabViewModel.ReferenceText, tab.StatusText);
        Assert.Contains(tab.Lines, l => l.TrueText.EndsWith("(estimate)", StringComparison.Ordinal));
        Assert.True(drawn > 0);

        reference.Release();
        await tab.WorkTask;
        Assert.False(asked!.Recipe.QuantumNoise);
        Assert.Equal(Olympus.Simulation.Compute.ScatterModel.Off, asked.Recipe.Scatter);
        Assert.DoesNotContain(tab.Lines, l => l.TrueText.EndsWith("(estimate)", StringComparison.Ordinal));
        Assert.Equal(string.Empty, tab.StatusText);

        GroundTruthLine Line(string label) => tab.Lines.Single(l => l.Label == label);
        Assert.Equal("Pass", Line(AcrCtMetrics.WaterCentreLabel).Verdict!.Label);
        Assert.Equal("Fail", Line("CT number: Bone").Verdict!.Label);          // 0 HU is not bone
        Assert.Equal("Not measured", Line("Limiting resolution").Verdict!.Label);   // no slice at z 120
        Assert.Equal("No limit", Line("Noise SD").Verdict!.Label);
        Assert.Equal("Pass", Line("Uniformity (largest edge − centre)").Verdict!.Label);
        Assert.Contains(tab.Groups, g => g.Name == "Low contrast");
        Assert.StartsWith("Criteria: ACR CT 2017", tab.CriteriaText);

        // the 2004 table judges slice width; 2017 has no slice-width test
        Assert.Equal("No limit", Line("Slice width (wire count)").Verdict!.Label);
        tab.SelectedTable = CriteriaTables.Get(CriteriaTables.AcrCt2004);
        Assert.NotEqual("No limit", Line("Slice width (wire count)").Verdict!.Label);
        Assert.StartsWith("Criteria: ACR CT 2004", tab.CriteriaText);

        // a row applies its test's window and selects its ROI
        tab.SelectedLine = Line("CT number: Bone");
        Assert.Equal(AcrWindows.CtNumber, window);
        Assert.Equal("bone", shownRoi);
        tab.ApplyWindowPresetCommand.Execute(AcrWindows.Resolution);
        Assert.Equal(AcrWindows.Resolution, window);

        // the 70 % preset measures again with smaller insert ROIs
        tab.SelectedPreset = RoiPresetChoice.All[1];
        await tab.WorkTask;
        Assert.Contains("70 % of diameter", tab.Csv());

        var file = Path.Combine(Path.GetTempPath(), $"olympus-gt-{Guid.NewGuid():N}.csv");
        tab.ChooseCsvFile = _ => Task.FromResult<string?>(file);
        try
        {
            await tab.ExportCsvCommand.ExecuteAsync(null);
            var csv = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
            Assert.Contains("\"CT number: Bone\"", csv);
            Assert.Contains("noise-free reconstruction", csv);
            Assert.Contains("acr-ct-2004@1", csv);
        }
        finally { File.Delete(file); }
        await work;
    }

    /// <summary>A11-05: the Realistic recipe leaves SliceProfileSamples null (= the rows a 5 mm slice covers), so the slice profile is modelled and the "central row" note must not appear.</summary>
    [AvaloniaFact]
    public async Task The_slice_width_row_has_no_central_row_note_when_the_slice_profile_is_modelled()
    {
        using var tab = new GroundTruthTabViewModel
        {
            ReadVolume = (_, _) => Flat(),
            RunReference = (_, _, _) => Flat(),
            IsActive = true,
        };
        _ = tab.Load(Source());
        await PumpUntil(() => tab.HasResults, "the first measurement did not arrive");
        var line = tab.Lines.Single(l => l.Label == "Slice width (wire count)");
        Assert.DoesNotContain("central row", line.Detail, StringComparison.Ordinal);
        await tab.WorkTask;
    }

    [AvaloniaFact]
    public async Task The_reference_image_is_a_cancellable_simulation_job_and_Retry_makes_it_again()
    {
        using var gate = new SemaphoreSlim(0);
        var runs = 0;
        using var tab = new GroundTruthTabViewModel
        {
            ReadVolume = (_, _) => Flat(),
            RunReference = (_, _, token) =>
            {
                runs++;
                gate.Wait(token);
                return Flat();
            },
            IsActive = true,
        };
        _ = tab.Load(Source() with { StudyUid = "study-gt", StudyName = "ACR study" });
        await PumpUntil(() => SimulationJobs.Jobs.Any(j => j.Kind == SimulationJobKind.ReferenceImage && j.StudyUid == "study-gt"),
            "the reference image did not become a simulation job");
        Assert.True(tab.IsWorkingOutTruth);
        Assert.Equal("ACR study", SimulationJobs.Jobs.Single(j => j.Kind == SimulationJobKind.ReferenceImage).StudyName);

        // Cancel: the job stops, the tab says so and offers Retry (no endless "working out")
        tab.CancelReferenceCommand.Execute(null);
        await tab.WorkTask;
        Assert.False(tab.IsWorkingOutTruth);
        Assert.Equal(GroundTruthTabViewModel.CancelledText, tab.ErrorText);
        Assert.True(tab.RetryCommand.CanExecute(null));
        Assert.True(SimulationJobs.WaitForIdle(TimeSpan.FromSeconds(10)));

        // Retry: the job runs again and the true values arrive
        gate.Release();
        tab.RetryCommand.Execute(null);
        await tab.WorkTask;
        Assert.Null(tab.ErrorText);
        Assert.Equal(2, runs);
        Assert.DoesNotContain(tab.Lines, l => l.TrueText.EndsWith("(estimate)", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_failing_reference_image_shows_the_error_with_Retry_not_an_endless_spinner()
    {
        var fail = true;
        using var tab = new GroundTruthTabViewModel
        {
            ReadVolume = (_, _) => Flat(),
            RunReference = (_, _, _) => fail ? throw new NotSupportedException("no GPU adapter") : Flat(),
            IsActive = true,
        };
        await tab.Load(Source());
        await tab.WorkTask;
        Assert.False(tab.IsWorkingOutTruth);
        Assert.StartsWith(GroundTruthTabViewModel.FailedPrefix, tab.ErrorText);
        Assert.Equal(string.Empty, tab.StatusText);
        Assert.True(tab.HasResults);   // the measured values and the estimates stay

        fail = false;
        tab.RetryCommand.Execute(null);
        await tab.WorkTask;
        Assert.Null(tab.ErrorText);
        Assert.DoesNotContain(tab.Lines, l => l.TrueText.EndsWith("(estimate)", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_failing_read_is_shown_with_Retry()
    {
        using var tab = new GroundTruthTabViewModel { ReadVolume = (_, _) => throw new NullReferenceException("bad file"), IsActive = true };
        await tab.Load(Source());
        Assert.StartsWith(GroundTruthTabViewModel.FailedPrefix, tab.ErrorText);
        Assert.True(tab.RetryCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Only_the_latest_ROI_preset_measurement_lands()
    {
        using var tab = new GroundTruthTabViewModel { ReadVolume = (_, _) => Flat(), RunReference = (_, _, _) => Flat(), IsActive = true };
        await tab.Load(Source());
        var older = new TaskCompletionSource();
        tab.BeforeMeasurementShown = preset => preset == RoiPreset.SeventyPercentOfDiameter ? older.Task : Task.CompletedTask;
        tab.SelectedPreset = RoiPresetChoice.All[1];   // 70 %: held back
        var first = tab.WorkTask;
        tab.SelectedPreset = RoiPresetChoice.All[0];   // ACR 2017: lands first
        await tab.WorkTask;
        older.SetResult();
        await first;                                    // the older one finishes last and must not land
        Assert.Contains("\"ROI preset\",\"ACR 2017\"", tab.Csv());
        Assert.Contains(tab.Lines, l => l.Label == "CT number: Bone" && l.Detail == "ROI 314 mm²");   // 80 % of 25 mm
    }

    [AvaloniaFact]
    public async Task Retry_after_a_failed_ROI_preset_measurement_measures_again()
    {
        // A24-04: both volumes were known, so Retry ran neither step and only hid the error
        using var tab = new GroundTruthTabViewModel { ReadVolume = (_, _) => Flat(), RunReference = (_, _, _) => Flat(), IsActive = true };
        await tab.Load(Source());
        tab.BeforeMeasurementShown = _ => throw new InvalidOperationException("measure failed");
        tab.SelectedPreset = RoiPresetChoice.All[1];
        await tab.WorkTask;
        Assert.StartsWith(GroundTruthTabViewModel.FailedPrefix, tab.ErrorText);

        var measured = new List<RoiPreset>();
        tab.BeforeMeasurementShown = preset =>
        {
            measured.Add(preset);
            return Task.CompletedTask;
        };
        tab.RetryCommand.Execute(null);
        await tab.WorkTask;
        Assert.Null(tab.ErrorText);
        Assert.Equal([RoiPresetChoice.All[1].Preset], measured);
    }

    [AvaloniaFact]
    public void A_phantom_without_the_ACR_modules_says_so()
    {
        using var tab = new GroundTruthTabViewModel { IsActive = true };
        var water = BuiltInDefinitions.Phantoms.Get("water-200@1");
        tab.Load(Source() with { Phantom = water });
        Assert.False(tab.HasResults);
        Assert.Equal(GroundTruthTabViewModel.NotAcrText, tab.EmptyText);
        Assert.False(tab.ExportCsvCommand.CanExecute(null));
    }
}
