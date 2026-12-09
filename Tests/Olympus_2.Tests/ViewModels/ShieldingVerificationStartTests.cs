using System;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Start Verification (SHD-08): the date defaults to today and is required; the sheet lists the instruments with their calibration
/// on the survey date and refuses a meter that has lapsed by then.
/// </summary>
public class ShieldingVerificationStartTests
{
    [Fact]
    public void Date_defaults_to_today()
    {
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2);
        Assert.Equal(DateTime.Today, vm.Date);
    }

    [Fact]
    public void Validate_requires_a_date()
    {
        Assert.NotNull(ShieldingVerificationStartViewModel.Validate(null));
        Assert.Null(ShieldingVerificationStartViewModel.Validate(DateTime.Today));
    }

    [Theory]
    [InlineData(1, "1 barrier to survey")]
    [InlineData(3, "3 barriers to survey")]
    public void Barrier_summary_pluralises(int count, string expected)
    {
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", count);
        Assert.Equal(expected, vm.BarrierSummary);
    }

    private static TestInstrument Meter(int id, DateTime? due) =>
        new() { Id = id, Name = $"Meter {id}", Category = TestInstrument.ReadingCategories[0], CalibrationDue = due };

    private static TestInstrument Source(int id, DateTime? due) =>
        new() { Id = id, Name = $"Source {id}", Category = TestInstrument.CheckSourceCategory, CalibrationDue = due };

    private static ShieldingVerificationStartViewModel WithInventory(params TestInstrument[] inventory) =>
        new(new DialogManager(), "Site", "Unit", "Design", 2, inventory);

    [Fact]
    public void The_pills_are_for_the_survey_date()
    {
        var vm = WithInventory(Meter(1, DateTime.Today.AddDays(10)), Meter(2, DateTime.Today.AddYears(1)), Source(3, null));
        Assert.Equal("Warn", vm.Meters[0].Tone);
        Assert.Equal("Ok", vm.Meters[1].Tone);
        Assert.Equal("Neutral", Assert.Single(vm.CheckSources).Tone);

        vm.Date = DateTime.Today.AddDays(20);
        Assert.Equal("Bad", vm.Meters[0].Tone);
    }

    [Fact]
    public void The_only_usable_instrument_is_chosen_and_a_lapsed_one_is_not()
    {
        Assert.Equal(1, WithInventory(Meter(1, DateTime.Today.AddYears(1))).SelectedMeter?.Instrument.Id);
        Assert.Null(WithInventory(Meter(1, DateTime.Today.AddDays(-1))).SelectedMeter);
        Assert.Null(WithInventory(Meter(1, null), Meter(2, null)).SelectedMeter);
    }

    [Fact]
    public void A_meter_lapsed_by_the_survey_date_stops_Start()
    {
        var sheet = new SideSheetState<ShieldingVerificationStartViewModel>();
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2,
            [Meter(1, DateTime.Today.AddDays(-3))]) { Sheet = sheet };
        var started = false;
        sheet.Open(vm, (_, saved) => started = saved);
        vm.SelectedMeter = vm.Meters[0];

        vm.StartCommand.Execute(null);
        Assert.False(started);
        Assert.True(sheet.IsOpen);
        Assert.Contains("calibration expired", vm.ValidationMessage);
    }

    [Fact]
    public void Start_closes_the_sheet_with_the_choices()
    {
        var sheet = new SideSheetState<ShieldingVerificationStartViewModel>();
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2,
            [Meter(1, DateTime.Today.AddYears(1)), Source(2, DateTime.Today.AddYears(1))]) { Sheet = sheet };
        var started = false;
        sheet.Open(vm, (_, saved) => started = saved);
        vm.Surveyor = "  ";

        vm.StartCommand.Execute(null);
        Assert.True(started);
        Assert.False(sheet.IsOpen);
        Assert.Equal(DateTime.Today, vm.ChosenDate);
        Assert.Null(vm.ChosenSurveyor);
        Assert.Equal(1, vm.ChosenMeter?.Id);
        Assert.Equal(2, vm.ChosenCheckSource?.Id);

        vm.Method = VerificationMethods.XRayBeam;
        Assert.Null(vm.ChosenCheckSource);   // no check source for an x-ray survey
    }

    [Fact]
    public void Cancel_closes_the_sheet_without_starting()
    {
        var sheet = new SideSheetState<ShieldingVerificationStartViewModel>();
        var vm = new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2) { Sheet = sheet };
        bool? started = null;
        sheet.Open(vm, (_, saved) => started = saved);
        vm.CancelCommand.Execute(null);
        Assert.False(started);
        Assert.False(sheet.IsOpen);
    }
}
