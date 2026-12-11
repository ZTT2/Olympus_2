using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The Test Equipment ideas of wave 2: lab lead time and at-the-lab status (TEQ.01, TEQ.02), factors and range stored (TEQ.03, TEQ.09),
/// factor history (TEQ.04), the instrument log (TEQ.05, TEQ.06, TEQ.10), pairing (TEQ.08), cost (TEQ.11), who is free (TEQ.12) and the
/// source inventory (TEQ.13).
/// </summary>
public class TestEquipmentIdeasTests
{
    private static readonly DateTime Today = new(2026, 12, 11);

    private static TestInstrument Save(string name, DateTime? due, string category = "Ion chamber", Action<TestInstrument>? set = null)
    {
        var instrument = new TestInstrument { Name = name, Category = category, CalibrationDue = due };
        set?.Invoke(instrument);
        InstrumentManager.Save(instrument);
        return instrument;
    }

    [Fact]
    public void The_lab_lead_time_moves_the_warning_to_the_send_out_day()
    {
        var instrument = new TestInstrument { Name = "FC65", CalibrationDue = Today.AddDays(45) };
        Assert.Equal(CalibrationState.Current, instrument.StateOn(Today));
        instrument.CalibrationLeadDays = 21;
        Assert.Equal(Today.AddDays(24), instrument.SendOutBy);
        Assert.Equal(CalibrationState.DueSoon, instrument.StateOn(Today));
        Assert.Equal($"Send out by {Today.AddDays(24).ToIsoDay()}", instrument.StatusTextOn(Today));
        Assert.Equal($"Send out now, due {Today.AddDays(45).ToIsoDay()}", instrument.StatusTextOn(Today.AddDays(30)));
        Assert.Equal(CalibrationState.Expired, instrument.StateOn(Today.AddDays(46)));
    }

    [Fact]
    public void New_columns_round_trip_and_are_audited()
    {
        using var db = TestDatabase.Create();
        var chamber = Save("FC65", Today.AddYears(1), set: i =>
        {
            i.CalibrationLeadDays = 21;
            i.CalibrationCoefficient = 4.83e7;
            i.CoefficientUnit = "Gy/C";
            i.ReferenceTemperature = 20;
            i.ReferencePressure = 101.325;
            i.QualityFactors = "70=1.01;120=0.994";
            i.CalibratedKvpMin = 70;
            i.CalibratedKvpMax = 120;
            i.CalibratedRateMin = 0.1;
            i.CalibratedRateMax = 5;
            i.CalibratedRateUnit = "mGy/s";
            i.BeamQualities = "RQR 5 to RQR 9";
            i.ConstancyReference = 100;
            i.ConstancyUnit = "nC";
            i.ConstancyTolerance = 2;
        });

        var loaded = InstrumentManager.GetInstrument(chamber.Id!.Value)!;
        Assert.Equal(21, loaded.CalibrationLeadDays);
        Assert.Equal(4.83e7, loaded.CalibrationCoefficient);
        Assert.Equal(2, InstrumentCorrectionFactors.Of(loaded).QualityFactors.Count);
        Assert.Equal("70 to 120 kVp", CalibratedRange.Of(loaded).KvpText);
        Assert.Equal(2, loaded.ConstancyTolerance);

        loaded.CalibrationLeadDays = 30;
        InstrumentManager.Save(loaded);
        Assert.Contains(Db.Query("SELECT Field FROM AuditLog WHERE Entity = 'TestInstrument' AND EntityID = $id", r => r.Str(0), ("$id", chamber.Id!.Value.ToString())),
            f => f == "CalibrationLeadDays");

        loaded.CalibratedKvpMax = 50;
        Assert.Equal("The highest calibrated voltage is below the lowest.", InstrumentManager.FieldProblem(loaded));
    }

    [Fact]
    public void An_instrument_at_the_lab_cannot_be_booked_or_checked_out_and_leaves_its_kits_unready()
    {
        using var db = TestDatabase.Create();
        var meter = Save("RadEye", DateTime.Today.AddYears(1), TestInstrument.SurveyMeterCategory);
        var kit = new InstrumentKit { Name = "Survey kit", InstrumentIds = { meter.Id!.Value } };
        InstrumentKits.Save(kit);

        InstrumentManager.SendToLab(meter.Id!.Value, DateTime.Today, DateTime.Today.AddDays(14));
        var atLab = InstrumentManager.GetInstrument(meter.Id!.Value)!;
        Assert.True(atLab.IsAtLab);
        Assert.StartsWith("At the lab, back", atLab.StatusText);
        Assert.Throws<InvalidOperationException>(() => InstrumentBookings.Book(meter.Id!.Value, DateTime.Today.AddDays(3), DateTime.Today.AddDays(4), 1, "Ann", null));
        Assert.Throws<InvalidOperationException>(() => InstrumentBookings.CheckOut(meter.Id!.Value, DateTime.Today, 1, "Ann"));
        // After the expected return the instrument can be booked.
        InstrumentBookings.Book(meter.Id!.Value, DateTime.Today.AddDays(20), DateTime.Today.AddDays(21), 1, "Ann", null);

        var rows = InstrumentKits.AvailabilityOn(InstrumentKits.GetAll(), InstrumentManager.GetInstruments(), InstrumentBookings.GetActive(DateTime.Today),
            DateTime.Today.AddDays(2), null, DateTime.Today, currentUserId: 9);
        Assert.Equal(KitAvailability.AtLab, Assert.Single(rows).State);
        Assert.Contains(InstrumentKits.VisitWarnings(InstrumentKits.GetAll(), InstrumentManager.GetInstruments(), [], [Modalities.CT], DateTime.Today.AddDays(2), 9),
            w => w.Contains("calibration lab"));

        var later = InstrumentKits.AvailabilityOn(InstrumentKits.GetAll(), InstrumentManager.GetInstruments(), InstrumentBookings.GetActive(DateTime.Today),
            DateTime.Today.AddDays(20), null, DateTime.Today, currentUserId: 9);
        Assert.Equal(KitAvailability.Booked, Assert.Single(later).State);

        InstrumentManager.MarkReturned(meter.Id!.Value);
        Assert.False(InstrumentManager.GetInstrument(meter.Id!.Value)!.IsAtLab);
        Assert.Throws<InvalidOperationException>(() => InstrumentManager.MarkReturned(meter.Id!.Value));
    }

    [Fact]
    public void Pairing_links_both_instruments_and_warns_when_used_apart()
    {
        using var db = TestDatabase.Create();
        var chamber = Save("FC65", Today.AddYears(1));
        var electrometer = Save("Dose 1", Today.AddYears(1), "Electrometer");
        var spare = Save("Dose 2", Today.AddYears(1), "Electrometer");
        InstrumentManager.Pair(chamber.Id!.Value, electrometer.Id!.Value);
        var all = InstrumentManager.GetInstruments();
        var c = all.Single(i => i.Name == "FC65");
        var e = all.Single(i => i.Name == "Dose 1");
        var s = all.Single(i => i.Name == "Dose 2");
        Assert.Equal(e.Id, c.PairedInstrumentId);
        Assert.Equal(c.Id, e.PairedInstrumentId);

        Assert.Empty(InstrumentPairing.Problems([c, e], all));
        Assert.Contains("but this test uses Dose 2", Assert.Single(InstrumentPairing.Problems([c, s], all)));
        Assert.Contains("which is not ticked", Assert.Single(InstrumentPairing.Problems([c], all)));

        // Pairing the chamber with the spare unpairs the first electrometer.
        InstrumentManager.Pair(chamber.Id!.Value, spare.Id!.Value);
        Assert.Null(InstrumentManager.GetInstrument(electrometer.Id!.Value)!.PairedInstrumentId);
        InstrumentManager.Delete(spare.Id!.Value);
        Assert.Null(InstrumentManager.GetInstrument(chamber.Id!.Value)!.PairedInstrumentId);
    }

    [Fact]
    public void Calibration_factor_cost_and_return_are_recorded_with_the_calibration()
    {
        using var db = TestDatabase.Create();
        var chamber = Save("FC65", Today);
        InstrumentManager.SendToLab(chamber.Id!.Value, Today.AddDays(-20), Today);
        InstrumentCalibrations.Record(new InstrumentCalibration { InstrumentId = chamber.Id!.Value, CalibrationDate = Today.AddYears(-2), CalibrationFactor = 1.000 }, null);
        InstrumentCalibrations.Record(new InstrumentCalibration { InstrumentId = chamber.Id!.Value, CalibrationDate = Today.AddYears(-1), CalibrationFactor = 1.004 }, null);
        InstrumentCalibrations.Record(new InstrumentCalibration
        {
            InstrumentId = chamber.Id!.Value, CalibrationDate = Today, CalibrationDue = Today.AddYears(1), CalibrationFactor = 1.028,
            CalibratedBy = "ADCL", Cost = 450m, TurnaroundDays = 20
        }, null, markReturned: true);

        var loaded = InstrumentManager.GetInstrument(chamber.Id!.Value)!;
        Assert.False(loaded.IsAtLab);
        Assert.Equal(1.028, loaded.CalibrationCoefficient);

        var trend = InstrumentCalibrations.FactorTrend(InstrumentCalibrations.Of(chamber.Id!.Value));
        Assert.True(trend.HasTrend);
        Assert.True(trend.IsFlagged);
        Assert.Equal(3, trend.Values.Count);

        var csv = InstrumentCalibrations.CostCsv(InstrumentCalibrations.All(), new Dictionary<int, TestInstrument> { [loaded.Id!.Value] = loaded }, Today.Year);
        Assert.Contains("ADCL", csv);
        Assert.Contains("450.00", csv);
        Assert.DoesNotContain(Today.AddYears(-1).ToIsoDay(), csv);
        Assert.Equal("The cost can't be negative.", InstrumentCalibrations.Problem(new InstrumentCalibration { CalibrationDate = Today, Cost = -1 }));
    }

    [Fact]
    public void The_log_records_maintenance_cross_checks_and_constancy()
    {
        using var db = TestDatabase.Create();
        var a = Save("RadEye A", Today.AddYears(1), TestInstrument.SurveyMeterCategory);
        var b = Save("RadEye B", Today.AddYears(1), TestInstrument.SurveyMeterCategory);

        InstrumentLog.Record(new InstrumentLogEntry
        {
            InstrumentId = a.Id!.Value, Kind = InstrumentLogEntry.LeakTest, EntryDate = Today.AddMonths(-7), Passed = true, NextDue = Today.AddMonths(-1)
        });
        InstrumentLog.Record(new InstrumentLogEntry
        {
            InstrumentId = a.Id!.Value, Kind = InstrumentLogEntry.BatteryChange, EntryDate = Today, NextDue = Today.AddYears(1)
        });
        var cross = InstrumentLog.Record(new InstrumentLogEntry
        {
            InstrumentId = a.Id!.Value, Kind = InstrumentLogEntry.CrossCheck, EntryDate = Today, Reading = 10.6, ReferenceReading = 10.0, Unit = "µSv/h",
            OtherInstrumentId = b.Id, OtherInstrumentName = b.Label
        });
        Assert.False(cross.Passed);   // +6 % against the default ± 5 %
        Assert.Equal(InstrumentLog.DefaultTolerancePercent, cross.TolerancePercent);

        var log = InstrumentLog.Of(a.Id!.Value);
        Assert.Equal(3, log.Count);
        var dues = InstrumentLog.DueDates(log, a.Id!.Value, Today);
        Assert.Equal(2, dues.Count);
        Assert.True(dues[0].IsOverdue);
        Assert.Equal(InstrumentLogEntry.LeakTest, dues[0].Kind);

        // The second meter sees the cross-check too, from its side.
        var seen = Assert.Single(InstrumentLog.Of(b.Id!.Value));
        Assert.Contains("10 vs 10.6", seen.SummaryFor(b.Id!.Value));

        Assert.Throws<ArgumentException>(() => InstrumentLog.Record(new InstrumentLogEntry
        {
            InstrumentId = a.Id!.Value, Kind = InstrumentLogEntry.CrossCheck, EntryDate = Today, Reading = 1, ReferenceReading = 1, OtherInstrumentId = a.Id
        }));

        InstrumentLog.Record(new InstrumentLogEntry
        {
            InstrumentId = a.Id!.Value, Kind = InstrumentLogEntry.Constancy, EntryDate = Today, Reading = 101, ReferenceReading = 100, TolerancePercent = 2
        });
        Assert.Equal(new[] { 1.0 }, InstrumentLog.ConstancyTrend(InstrumentLog.Of(a.Id!.Value), a.Id!.Value).Select(d => Math.Round(d, 6)));

        InstrumentManager.Delete(b.Id!.Value);
        Assert.Null(InstrumentLog.Of(a.Id!.Value).Single(e => e.Kind == InstrumentLogEntry.CrossCheck).OtherInstrumentId);
    }

    [Fact]
    public void The_source_inventory_totals_per_nuclide_and_finds_the_exempt_day()
    {
        using var db = TestDatabase.Create();
        var reference = new DateTime(2020, 1, 1);
        var cs1 = Save("Cs-137 rod", Today.AddYears(1), TestInstrument.CheckSourceCategory, i =>
        {
            i.Nuclide = "Cs-137";
            i.Activity = 10;
            i.ActivityUnit = ActivityUnits.MicroCurie;
            i.ActivityReferenceDate = reference;
            i.ExemptActivity = 5;
        });
        Save("Cs-137 disc", Today.AddYears(1), TestInstrument.CheckSourceCategory, i =>
        {
            i.Nuclide = "Cs-137";
            i.Activity = 10;
            i.ActivityUnit = ActivityUnits.MicroCurie;
            i.ActivityReferenceDate = reference;
        });
        SourceLicenceLimits.Set("Cs-137", 25, ActivityUnits.MicroCurie);

        var row = Assert.Single(SourceInventory.Totals(InstrumentManager.GetCheckSources(), SourceLicenceLimits.GetAll(), Today));
        Assert.Equal(2, row.Sources);
        Assert.InRange(row.PercentOfLimit!.Value, 60, 80);   // two sources, decayed from 20 µCi in 2020
        Assert.False(row.IsOverLimit);

        // One half-life (about 30 years) to fall from 10 to 5 µCi.
        var exempt = SourceInventory.ExemptDate(InstrumentManager.GetInstrument(cs1.Id!.Value)!)!.Value;
        Assert.InRange(exempt.Year, 2049, 2050);
        var disposal = SourceInventory.Disposal(InstrumentManager.GetCheckSources(), Today);
        Assert.Equal("No exempt activity recorded", disposal[^1].ExemptText);

        SourceLicenceLimits.Set("Cs-137", null, null);
        Assert.Empty(SourceLicenceLimits.GetAll());
    }
}
