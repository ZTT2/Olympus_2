using Olympus.Simulation.Physics.Ct;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using static Olympus_2.Tests.Simulation.JobFixtures;

namespace Olympus_2.Tests.Simulation;

/// <summary>SRD-09: Acquire a Series: the values typed, the Drafts made as one sweep group, and the dialog's checks.</summary>
public class AcquireSeriesTests
{
    [Fact]
    public void Values_are_read_in_order_without_repeats_and_checked_against_the_limits()
    {
        Assert.Equal(new double[] { 80, 100, 120, 140 }, AcquisitionSeries.Parse("80, 100; 120 140, 80", SeriesParameter.Kv, 70, 140, out var none));
        Assert.Null(none);
        Assert.Null(AcquisitionSeries.Parse("80, 150", SeriesParameter.Kv, 70, 140, out var range));
        Assert.Contains("from 70 to 140", range);
        Assert.Null(AcquisitionSeries.Parse("80", SeriesParameter.Kv, 70, 140, out var few));
        Assert.Contains("at least 2", few);
        Assert.Null(AcquisitionSeries.Parse("1, 2.5", SeriesParameter.IrStrength, 1, 5, out var whole));
        Assert.Contains("whole number", whole);
        Assert.Null(AcquisitionSeries.Parse("80, abc", SeriesParameter.Kv, 70, 140, out var word));
        Assert.Contains("abc", word);
    }

    [Fact]
    public void Each_study_is_named_by_its_value()
    {
        Assert.Equal("ACR · 80 kV", AcquisitionSeries.StudyName("ACR", SeriesParameter.Kv, 80, 100));
        Assert.Equal("strength 3", AcquisitionSeries.Label(SeriesParameter.IrStrength, 3));
        Assert.Equal("Makes 2 Drafts: 50 mAs, 100 mAs.", AcquisitionSeries.PreviewText(SeriesParameter.MAs, [50, 100]));
        Assert.True(AcquisitionSeries.StudyName(new string('x', 100), SeriesParameter.Kv, 80, 100).Length <= 100);
    }

    [Fact]
    public void Strength_needs_an_iterative_method()
    {
        using var db = TestDatabase.Create();
        var settings = SimulationRequestMapper.Settings(NewStudy("FBP"));
        Assert.Equal(AcquisitionSeries.NeedsIterativeMessage, AcquisitionSeries.Problem(SeriesParameter.IrStrength, settings with { Method = ReconstructionMethod.Fbp }));
        Assert.Null(AcquisitionSeries.Problem(SeriesParameter.IrStrength, settings with { Method = ReconstructionMethod.SafireStyle }));

        var dialog = new AcquireSeriesViewModel(settings with { Method = ReconstructionMethod.Fbp }, 70, 140);
        dialog.SelectedParameter = dialog.Parameters.Single(p => p.Parameter == SeriesParameter.IrStrength);
        Assert.False(dialog.AcquireSeriesCommand.CanExecute(null));
    }

    [Fact]
    public void A_series_makes_one_Draft_per_value_in_one_sweep_group_with_the_source_seed()
    {
        using var db = TestDatabase.Create();
        var source = NewStudy("ACR");
        var settings = SimulationRequestMapper.Settings(source);

        var ids = SimulationManager.CreateSeries(source.Id, settings, SeriesParameter.Kv, [80, 120]);

        Assert.Equal(2, ids.Count);
        var studies = ids.Select(id => SimulationManager.Get(id)!).ToList();
        Assert.Equal(new[] { "ACR · 80 kV", "ACR · 120 kV" }, studies.Select(s => s.Name));
        Assert.All(studies, s => Assert.Equal(SimulatedStudyState.Draft, s.State));
        Assert.All(studies, s => Assert.Equal(StudyGroupKind.Sweep, s.GroupKind));
        Assert.Single(studies.Select(s => s.GroupUid).Distinct());
        Assert.All(studies, s => Assert.Equal(source.Seed, s.Seed));
        Assert.Equal(new double[] { 80, 120 }, studies.Select(s => SimulationRequestMapper.Settings(s).Kv));
        Assert.Equal("Series · 80 kV", StudyRow.From(studies[0]).SeriesLabel);
        Assert.Null(StudyRow.From(SimulationManager.Get(source.Id)!).SeriesLabel);
    }

    [Fact]
    public void The_dialog_starts_with_example_values_within_the_unit()
    {
        using var db = TestDatabase.Create();
        var settings = SimulationRequestMapper.Settings(NewStudy("ACR"));
        var dialog = new AcquireSeriesViewModel(settings, 80, 120);
        Assert.Equal("80, 100, 120", dialog.ValuesText);
        Assert.True(dialog.AcquireSeriesCommand.CanExecute(null));
        dialog.AcquireSeriesCommand.Execute(null);
        Assert.Equal(SeriesParameter.Kv, dialog.Result!.Parameter);
        Assert.Equal(3, dialog.Result.Values.Count);
    }
}
