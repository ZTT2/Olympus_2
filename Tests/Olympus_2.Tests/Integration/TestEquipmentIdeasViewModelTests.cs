using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>The Test Equipment ideas' editors and dialogs (TEQ.01-06, 08-13, 15).</summary>
public class TestEquipmentIdeasViewModelTests
{
    private static TestInstrument Meter(string name, DateTime? due = null) => new()
    {
        Name = name, Category = TestInstrument.SurveyMeterCategory, SerialNumber = name + "-SN", CalibrationDate = DateTime.Today.AddYears(-1).AddDays(20),
        CalibrationDue = due ?? DateTime.Today.AddDays(200), CertificateNumber = "C-" + name
    };

    [AvaloniaFact]
    public void Instrument_editor_saves_lead_time_factors_range_and_pairing()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var electrometer = Meter("Electrometer");
        InstrumentManager.Save(electrometer);

        var vm = new InstrumentEditorViewModel(new DialogManager(), null, [electrometer]) { Name = "Chamber", Category = TestInstrument.SurveyMeterCategory };
        Assert.True(vm.ShowPairing);
        vm.LeadDaysText = "21";
        vm.Partner = electrometer.Label;
        vm.CoefficientText = "4.83e7";
        vm.CoefficientUnit = "Gy/C";
        vm.ReferenceTemperatureText = "20";
        vm.ReferencePressureText = "101.325";
        vm.QualityFactorsText = "70 kVp 1.012\n80 kVp 1.005";
        vm.KvpMinText = "70";
        vm.KvpMaxText = "120";
        vm.RateMinText = "0.1";
        vm.RateMaxText = "50";
        vm.RateUnit = "mGy/s";
        vm.ConstancyReferenceText = "100";
        vm.ConstancyUnit = "nC";
        vm.SaveCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);

        var saved = InstrumentManager.GetInstrument(vm.Result!.Id!.Value)!;
        Assert.Equal(21, saved.CalibrationLeadDays);
        Assert.Equal(4.83e7, saved.CalibrationCoefficient);
        Assert.Equal(2, InstrumentCorrections.ParseQualityFactors(saved.QualityFactors).Count);
        Assert.Equal(120, saved.CalibratedKvpMax);
        Assert.Equal("mGy/s", saved.CalibratedRateUnit);
        Assert.Equal(100, saved.ConstancyReference);
        Assert.Equal(electrometer.Id, saved.PairedInstrumentId);
        Assert.Equal(saved.Id, InstrumentManager.GetInstrument(electrometer.Id!.Value)!.PairedInstrumentId);
        Assert.Contains("140 kVp", string.Join(" ", InstrumentCorrections.RangeProblems(saved, 140, null, null)));

        var reopened = new InstrumentEditorViewModel(new DialogManager(), saved, [electrometer, saved]);
        Assert.True(reopened.ShowCorrections);
        Assert.Equal(electrometer.Label, reopened.Partner);
        reopened.CoefficientText = "lots";
        reopened.SaveCommand.Execute(null);
        Assert.Contains("calibration coefficient", reopened.ValidationMessage);
    }

    [AvaloniaFact]
    public void Record_calibration_stores_factor_and_cost_and_marks_returned()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var meter = Meter("RadEye");
        InstrumentManager.Save(meter);
        InstrumentManager.SendToLab(meter.Id!.Value, DateTime.Today.AddDays(-10), DateTime.Today.AddDays(5));
        var atLab = InstrumentManager.GetInstrument(meter.Id!.Value)!;

        var vm = new RecordCalibrationViewModel(new SideSheetState<RecordCalibrationViewModel>(), atLab);
        Assert.True(vm.IsAtLab);
        Assert.True(vm.MarkReturned);
        Assert.Equal("10", vm.TurnaroundText);
        vm.FactorText = "1.02";
        vm.CostText = "$450";
        vm.SaveCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);

        var after = InstrumentManager.GetInstrument(meter.Id!.Value)!;
        Assert.False(after.IsAtLab);
        Assert.Equal(1.02, after.CalibrationCoefficient);
        var stored = InstrumentCalibrations.Of(meter.Id!.Value).Single();
        Assert.Equal(450m, stored.Cost);
        Assert.Equal(10, stored.TurnaroundDays);
    }

    [AvaloniaFact]
    public void Log_entry_dialog_compares_a_cross_check()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var a = Meter("Meter A");
        var b = Meter("Meter B");
        InstrumentManager.Save(a);
        InstrumentManager.Save(b);

        var vm = new InstrumentLogEntryViewModel(new DialogManager(), a, [a, b], InstrumentLogEntry.CrossCheck);
        Assert.True(vm.IsCrossCheck);
        Assert.DoesNotContain(InstrumentLogEntry.Constancy, vm.KindOptions);   // no constancy reference
        vm.ReadingText = "10.2";
        vm.OtherReadingText = "10";
        Assert.Contains("Pass", vm.ComparisonText);
        vm.SaveCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);

        var entry = InstrumentLog.Of(b.Id!.Value).Single();
        Assert.Equal(a.Id, entry.InstrumentId);
        Assert.True(entry.Passed);
    }

    [AvaloniaFact]
    public void Shipment_list_ticks_instruments_due_soon_and_lists_their_certificates()
    {
        using var db = TestDatabase.Create();
        var due = Meter("Due", DateTime.Today.AddDays(10));
        var fine = Meter("Fine");
        InstrumentManager.Save(due);
        InstrumentManager.Save(fine);

        var vm = new ShipmentListViewModel(new DialogManager(), [due, fine], DateTime.Today);
        Assert.True(vm.Choices.Single(c => c.Instrument.Id == due.Id).IsSelected);
        Assert.False(vm.Choices.Single(c => c.Instrument.Id == fine.Id).IsSelected);
        var sheet = vm.Sheet(DateTime.Today);
        Assert.Single(sheet.Lines);
        Assert.Contains("Due-SN", CalibrationShipmentSheet.Csv(sheet));
        Assert.Contains("C-Due", CalibrationShipmentSheet.Csv(sheet));
        Assert.NotEmpty(CalibrationShipmentSheet.GeneratePdf(sheet));
    }

    [AvaloniaFact]
    public void Source_inventory_sets_a_licence_limit()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var source = new TestInstrument
        {
            Name = "Cs-137 rod", Category = TestInstrument.CheckSourceCategory, Nuclide = "Cs-137", Activity = 10,
            ActivityUnit = ActivityUnits.MicroCurie, ActivityReferenceDate = DateTime.Today
        };
        InstrumentManager.Save(source);

        var vm = new SourceInventoryViewModel(new DialogManager(), [source], canEdit: true, DateTime.Today);
        Assert.Equal("Cs-137", vm.LimitNuclide);
        Assert.Equal("No limit", vm.Totals.Single().ToneText);
        vm.LimitText = "10.5";
        vm.LimitUnit = ActivityUnits.MicroCurie;
        vm.SetLimitCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);
        Assert.Equal("Near limit", vm.Totals.Single().ToneText);
    }
}
