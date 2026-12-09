using Avalonia.Headless.XUnit;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Calculation;

/// <summary>Check-source constancy: measured against the certificate activity decay-corrected to the day, ± 5 % and ± 10 % limits.</summary>
public class CheckSourceConstancyTests
{
    private static readonly DateTime Reference = new(2020, 1, 1);

    private static TestInstrument Source() => new()
    {
        Id = 1, Name = "Cs-137 rod", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 10,
        ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = Reference
    };

    [Fact]
    public void Expected_activity_is_the_certificate_activity_decayed_to_the_day_in_the_readings_unit()
    {
        var source = Source();
        Assert.Equal(10, CheckSourceConstancy.ExpectedActivity(source, Reference, ActivityUnits.MicroCurie)!.Value, 9);
        Assert.Equal(0.37, CheckSourceConstancy.ExpectedActivity(source, Reference, ActivityUnits.MegaBecquerel)!.Value, 9);

        var halfLifeDays = RadionuclideDataService.Get("Cs-137")!.HalfLifeHours / 24;
        var oneHalfLife = Reference.AddDays(Math.Round(halfLifeDays));
        Assert.Equal(5, CheckSourceConstancy.ExpectedActivity(source, oneHalfLife, ActivityUnits.MicroCurie)!.Value, 2);
        // Same as the inventory's own decay correction.
        Assert.Equal(source.ActivityOn(oneHalfLife)!.Value, CheckSourceConstancy.ExpectedActivity(source, oneHalfLife, ActivityUnits.MicroCurie)!.Value, 9);

        Assert.Null(CheckSourceConstancy.ExpectedActivity(new TestInstrument { Activity = 10, ActivityUnit = ActivityUnits.MicroCurie, Nuclide = "Cs-137" },
            Reference, ActivityUnits.MicroCurie));
    }

    [Theory]
    [InlineData(10.0, 10.0, 0.0, ConstancyState.Within)]
    [InlineData(10.5, 10.0, 5.0, ConstancyState.Within)]
    [InlineData(10.6, 10.0, 6.0, ConstancyState.Warning)]
    [InlineData(9.0, 10.0, -10.0, ConstancyState.Warning)]
    [InlineData(8.9, 10.0, -11.0, ConstancyState.Action)]
    [InlineData(12.0, 10.0, 20.0, ConstancyState.Action)]
    public void The_difference_is_measured_over_expected_minus_one_and_judged_against_the_limits(double measured, double expected,
        double percent, ConstancyState state)
    {
        var difference = CheckSourceConstancy.PercentDifference(measured, expected)!.Value;
        Assert.Equal(percent, difference, 9);
        Assert.Equal(state, CheckSourceConstancy.StateOf(difference));
    }

    [Fact]
    public void No_expected_activity_gives_no_difference()
    {
        Assert.Null(CheckSourceConstancy.PercentDifference(10, null));
        Assert.Null(CheckSourceConstancy.PercentDifference(10, 0));
        Assert.Equal(ConstancyState.NoExpected, CheckSourceConstancy.StateOf(null));
    }

    [Fact]
    public void Points_compare_each_reading_in_its_own_unit_oldest_first()
    {
        using var culture = TestCulture.Use("en-US");
        var source = Source();
        var readings = new[]
        {
            new ConstancyReading { Id = 2, SourceId = 1, ReadingDate = Reference.AddDays(1), MeasuredActivity = 0.37 * 1.03, ActivityUnit = ActivityUnits.MegaBecquerel },
            new ConstancyReading { Id = 1, SourceId = 1, ReadingDate = Reference, MeasuredActivity = 10.0, ActivityUnit = ActivityUnits.MicroCurie }
        };

        var points = CheckSourceConstancy.Points(source, readings);

        Assert.Equal(new[] { 1, 2 }, points.Select(p => p.Reading.Id!.Value));
        Assert.Equal(0, points[0].PercentDifference!.Value, 9);
        Assert.Equal(3, points[1].PercentDifference!.Value, 1);
        Assert.Equal("+3.0 %", points[1].DifferenceText);
        Assert.Equal(ConstancyState.Within, points[1].State);
        Assert.Equal("−6.0 %", CheckSourceConstancy.FormatPercent(-6));
    }

    [AvaloniaFact]
    public void Readings_are_recorded_charted_and_go_with_their_source()
    {
        using var db = TestDatabase.Create();
        var source = Source();
        source.Id = null;
        InstrumentManager.Save(source);
        var meter = new TestInstrument { Name = "Capintec CRC-55t", Category = "Other" };
        InstrumentManager.Save(meter);

        var dialog = new ConstancyReadingViewModel(new DialogManager(), source, new[] { meter })
        {
            ReadingDate = Reference, MeasuredText = "10.7", Meter = meter.Label
        };
        Assert.StartsWith("Expected 10", dialog.ExpectedText);
        Assert.EndsWith("(+7.0 %)", dialog.ExpectedText);
        dialog.SaveCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);

        var reading = Assert.Single(CheckSourceConstancy.ReadingsOf(source.Id!.Value));
        Assert.Equal(10.7, reading.MeasuredActivity);
        Assert.Equal(meter.Id, reading.MeterId);
        Assert.Equal("Capintec CRC-55t", reading.MeterName);

        var page = new TestEquipmentViewModel();
        page.Selected = page.Items.Single(i => i.Id == source.Id);
        Assert.True(page.SelectedIsCheckSource);
        page.DetailTabIndex = TestEquipmentViewModel.ConstancyTab;   // the Constancy tab is read when it is opened
        var point = Assert.Single(page.ConstancyPoints);
        Assert.Equal(ConstancyState.Warning, point.State);
        Assert.Equal(5, page.ConstancySeries.Length);   // the readings and four limit lines

        // A deleted meter leaves its name; a deleted source takes its readings.
        InstrumentManager.Delete(meter.Id!.Value);
        Assert.Null(Assert.Single(CheckSourceConstancy.ReadingsOf(source.Id!.Value)).MeterId);
        InstrumentManager.Delete(source.Id!.Value);
        Assert.Empty(CheckSourceConstancy.ReadingsOf(source.Id!.Value));
    }
}
