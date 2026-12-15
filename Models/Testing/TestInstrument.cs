using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing;

/// <summary>Where an instrument's calibration stands on a given day.</summary>
public enum CalibrationState
{
    /// <summary>No calibration due date recorded.</summary>
    NotRecorded,
    Expired,

    /// <summary>Calibration due within <see cref="TestInstrument.DueSoonDays"/> days.</summary>
    DueSoon,
    Current
}

/// <summary>
/// A piece of test equipment (meter, ion chamber, phantom, check source…) with its calibration. A test session or
/// shielding verification records which instruments were used; neither can be completed with an instrument whose
/// calibration had expired by its date. Check sources also record their nuclide and activity on a reference date;
/// survey meters their maximum reading.
/// </summary>
public sealed class TestInstrument
{
    public const int DueSoonDays = 30;

    /// <summary>A sealed radioactive source used to measure barrier transmission in shielding verifications.</summary>
    public const string CheckSourceCategory = "Check source";

    public const string SurveyMeterCategory = "Survey meter";

    public static readonly IReadOnlyList<string> Categories = new[]
    {
        "Multi-function meter (kVp, dose, time, HVL)", "Ion chamber", "Electrometer", SurveyMeterCategory, "Solid-state dosimeter",
        "Light meter / photometer", "Phantom", CheckSourceCategory, "Thermometer / barometer", "Other"
    };

    /// <summary>Categories that read radiation and so may have a maximum reading (shown in the editor).</summary>
    public static readonly IReadOnlyList<string> ReadingCategories = new[]
    {
        "Multi-function meter (kVp, dose, time, HVL)", "Ion chamber", "Electrometer", SurveyMeterCategory, "Solid-state dosimeter", "Other"
    };

    public int? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? Make { get; set; }
    public string? Model { get; set; }
    public string? SerialNumber { get; set; }
    public DateTime? CalibrationDate { get; set; }
    public DateTime? CalibrationDue { get; set; }
    public string? CalibratedBy { get; set; }
    public string? CertificateNumber { get; set; }
    public string? Notes { get; set; }

    /// <summary>No longer in use: hidden from the testing dialog but kept for the history of past sessions.</summary>
    public bool IsRetired { get; set; }

    // ---- Check sources (null for other instruments)
    /// <summary>The check source's radionuclide (a name from the radionuclide data, e.g. "Cs-137").</summary>
    public string? Nuclide { get; set; }

    /// <summary>Activity on <see cref="ActivityReferenceDate"/>, in <see cref="ActivityUnit"/>.</summary>
    public double? Activity { get; set; }

    /// <summary>See <see cref="ActivityUnits"/>.</summary>
    public string? ActivityUnit { get; set; }

    /// <summary>The date the source certificate gives the activity for (decay is corrected from it).</summary>
    public DateTime? ActivityReferenceDate { get; set; }

    /// <summary>The local time of day the certificate gives the activity for; null = not recorded (decay is then corrected from the start of the day).</summary>
    public TimeSpan? ActivityReferenceTime { get; set; }

    /// <summary><see cref="ActivityReferenceDate"/> with <see cref="ActivityReferenceTime"/>; null without a date.</summary>
    public DateTime? ActivityReferenceMoment => ActivityReferenceDate is { } d ? ReferenceTimes.Combine(d, ActivityReferenceTime) : null;

    // ---- Meters (null when not recorded)
    /// <summary>Full-scale reading in <see cref="ReadingUnit"/>; readings expected above it are flagged.</summary>
    public double? MaxReading { get; set; }

    /// <summary>See <see cref="ReadingUnits"/>.</summary>
    public string? ReadingUnit { get; set; }

    // ---- Calibration lead time and the calibration lab (TEQ.01, TEQ.02)
    /// <summary>The calibration lab's turnaround in days: the instrument must be sent out this many days before its due date.</summary>
    public int? CalibrationLeadDays { get; set; }

    /// <summary>The day the instrument was sent to the calibration lab; null when it is not at the lab.</summary>
    public DateTime? LabSentDate { get; set; }

    /// <summary>The day it is expected back from the lab (while <see cref="LabSentDate"/> is set).</summary>
    public DateTime? LabReturnDue { get; set; }

    /// <summary>The chamber or electrometer this instrument is calibrated together with (TEQ.08); null when not paired.</summary>
    public int? PairedInstrumentId { get; set; }

    // ---- Correction factors and calibrated range (TEQ.03, TEQ.09; shared block 21, see InstrumentCorrections)
    /// <summary>The calibration coefficient (N<sub>cal</sub> or N<sub>K</sub>) from the certificate, in <see cref="CoefficientUnit"/>.</summary>
    public double? CalibrationCoefficient { get; set; }

    /// <summary>"Gy/C", "mGy/nC", or empty for a factor without unit.</summary>
    public string? CoefficientUnit { get; set; }

    /// <summary>The certificate's reference temperature in °C (air-density correction of a vented chamber).</summary>
    public double? ReferenceTemperature { get; set; }

    /// <summary>The certificate's reference pressure in kPa.</summary>
    public double? ReferencePressure { get; set; }

    /// <summary>Beam-quality factors by tube voltage, stored as text ("70=1.012;80=1.005"); see <see cref="QualityFactor"/>.</summary>
    public string? QualityFactors { get; set; }

    public double? CalibratedKvpMin { get; set; }
    public double? CalibratedKvpMax { get; set; }

    /// <summary>The lowest dose rate (air kerma rate) the calibration covers, in <see cref="CalibratedRateUnit"/>.</summary>
    public double? CalibratedRateMin { get; set; }

    public double? CalibratedRateMax { get; set; }

    /// <summary>A <see cref="ReadingUnits"/> rate unit.</summary>
    public string? CalibratedRateUnit { get; set; }

    /// <summary>The beam qualities the certificate names ("RQR 5 to RQR 9").</summary>
    public string? BeamQualities { get; set; }

    // ---- Calibration uncertainty (Q40)
    /// <summary>The certificate's uncertainty by quantity, as stored ("kVp=1.5%;mGy=5%"); see <see cref="Testing.CalibrationUncertainty"/>.</summary>
    public string? CalibrationUncertainty { get; set; }

    /// <summary>The coverage factor k the certificate states it for (null = 2).</summary>
    public double? UncertaintyCoverage { get; set; }

    // ---- Check-source disposal (TEQ.13)
    /// <summary>The activity below which the check source is exempt (may be disposed of), in <see cref="ActivityUnit"/>.</summary>
    public double? ExemptActivity { get; set; }

    // ---- Constancy of chambers and meters (TEQ.06)
    /// <summary>The reference reading with the constancy source or LED; later readings are compared with it.</summary>
    public double? ConstancyReference { get; set; }

    public string? ConstancyUnit { get; set; }

    /// <summary>The allowed difference from <see cref="ConstancyReference"/> in percent (null = <see cref="InstrumentLog.DefaultTolerancePercent"/>).</summary>
    public double? ConstancyTolerance { get; set; }

    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    /// <summary>A new object with every property copied: an editor works on this and writes it back with <see cref="CopyFrom"/> only after the save succeeded.</summary>
    public TestInstrument Clone()
    {
        var copy = new TestInstrument();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Copies every property of <paramref name="other"/> into this instrument.</summary>
    public void CopyFrom(TestInstrument other)
    {
        Id = other.Id;
        Name = other.Name;
        Category = other.Category;
        Make = other.Make;
        Model = other.Model;
        SerialNumber = other.SerialNumber;
        CalibrationDate = other.CalibrationDate;
        CalibrationDue = other.CalibrationDue;
        CalibratedBy = other.CalibratedBy;
        CertificateNumber = other.CertificateNumber;
        Notes = other.Notes;
        IsRetired = other.IsRetired;
        Nuclide = other.Nuclide;
        Activity = other.Activity;
        ActivityUnit = other.ActivityUnit;
        ActivityReferenceDate = other.ActivityReferenceDate;
        ActivityReferenceTime = other.ActivityReferenceTime;
        MaxReading = other.MaxReading;
        ReadingUnit = other.ReadingUnit;
        CalibrationLeadDays = other.CalibrationLeadDays;
        LabSentDate = other.LabSentDate;
        LabReturnDue = other.LabReturnDue;
        PairedInstrumentId = other.PairedInstrumentId;
        CalibrationCoefficient = other.CalibrationCoefficient;
        CoefficientUnit = other.CoefficientUnit;
        ReferenceTemperature = other.ReferenceTemperature;
        ReferencePressure = other.ReferencePressure;
        QualityFactors = other.QualityFactors;
        CalibratedKvpMin = other.CalibratedKvpMin;
        CalibratedKvpMax = other.CalibratedKvpMax;
        CalibratedRateMin = other.CalibratedRateMin;
        CalibratedRateMax = other.CalibratedRateMax;
        CalibratedRateUnit = other.CalibratedRateUnit;
        BeamQualities = other.BeamQualities;
        CalibrationUncertainty = other.CalibrationUncertainty;
        UncertaintyCoverage = other.UncertaintyCoverage;
        ExemptActivity = other.ExemptActivity;
        ConstancyReference = other.ConstancyReference;
        ConstancyUnit = other.ConstancyUnit;
        ConstancyTolerance = other.ConstancyTolerance;
        CreatedDate = other.CreatedDate;
        ModifiedDate = other.ModifiedDate;
    }

    private static CultureInfo C => CultureInfo.CurrentCulture;

    public string MakeModel => string.Join(" ", new[] { Make, Model }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string Label => string.IsNullOrWhiteSpace(SerialNumber) ? Name : $"{Name} (S/N {SerialNumber})";
    public string CalibrationDateDisplay => CalibrationDate?.ToString("d", C) ?? "—";
    public string CalibrationDueDisplay => CalibrationDue?.ToString("d", C) ?? "—";

    public bool IsCheckSource => Category == CheckSourceCategory;

    /// <summary>Activity on the reference date in MBq, or null.</summary>
    public double? ActivityMBq => ActivityUnits.ToMegaBecquerel(Activity, ActivityUnit);

    /// <summary>
    /// Activity at <paramref name="at"/> (local time; pass <see cref="DateTime.Now"/> for "now") in the source's own unit,
    /// decay-corrected from <see cref="ActivityReferenceMoment"/> (no correction without a reference date); null without an
    /// activity or when the nuclide isn't in the radionuclide data.
    /// </summary>
    public double? ActivityOn(DateTime at)
    {
        if (Activity is not { } a) return null;
        if (ActivityReferenceMoment is not { } reference || ActivityReferenceDate is not { } day) return a;
        if (RadionuclideDataService.Get(Nuclide) is not { } n) return null;
        return ActivityReferenceTime is null ? n.ActivityAtDay(a, day, at.Date) : n.ActivityAt(a, reference, at);
    }

    /// <summary>Decay-corrected activity at <paramref name="at"/> in MBq.</summary>
    public double? ActivityMBqOn(DateTime at) => ActivityUnits.ToMegaBecquerel(ActivityOn(at), ActivityUnit);

    /// <summary>"10 µCi on 2020-01-01" (or "—").</summary>
    public string ActivityDisplay =>
        Activity is not { } a
            ? "—"
            : FormatActivity(a, ActivityUnit) + (ActivityReferenceDate is { } d ? " on " + d.ToString("d", C) : "");

    /// <summary>The Test Equipment grid's check-source or meter column: "Cs-137 · 9.62 µCi today", "Max 1000 µSv/h".</summary>
    public string InventoryDetail
    {
        get
        {
            if (IsCheckSource || !string.IsNullOrWhiteSpace(Nuclide))
            {
                var today = ActivityOn(DateTime.Now);
                var activity = today is { } t ? FormatActivity(t, ActivityUnit) + " today" : null;
                return string.Join(" · ", new[] { Nuclide, activity }.Where(x => !string.IsNullOrWhiteSpace(x)));
            }

            return MaxReading is { } max ? $"Max {FormatNumber(max)} {ReadingUnit}".TrimEnd() : string.Empty;
        }
    }

    /// <summary>Activity with three significant figures and its unit, e.g. "9.62 µCi".</summary>
    public static string FormatActivity(double activity, string? unit) => $"{FormatNumber(activity)} {unit}".TrimEnd();

    internal static string FormatNumber(double d) =>
        d == 0 ? "0" : Math.Abs(d) >= 100 ? d.ToString("#,0", C) : d.ToString("G3", C);

    public static CalibrationState StateOf(DateTime? due, DateTime day)
    {
        if (due is not { } d) return CalibrationState.NotRecorded;
        if (d.Date < day.Date) return CalibrationState.Expired;
        return d.Date <= day.Date.AddDays(DueSoonDays) ? CalibrationState.DueSoon : CalibrationState.Current;
    }

    /// <summary>
    /// The state on <paramref name="day"/>. With a lab lead time (TEQ.01) the warning starts <see cref="DueSoonDays"/> days before
    /// the send-out day, not before the due date; Expired still means past the due date.
    /// </summary>
    public CalibrationState StateOn(DateTime day)
    {
        var state = StateOf(CalibrationDue, day);
        if (state == CalibrationState.Current && SendOutBy is { } send && send.Date <= day.Date.AddDays(DueSoonDays))
            return CalibrationState.DueSoon;
        return state;
    }

    public bool IsExpiredOn(DateTime day) => StateOn(day) == CalibrationState.Expired;

    /// <summary>The last day to send the instrument to the lab so it is back by its due date (due date − lead time); null without both.</summary>
    public DateTime? SendOutBy => CalibrationDue is { } due && CalibrationLeadDays is > 0 and var lead ? due.Date.AddDays(-lead) : null;

    /// <summary>"Due 2027-01-20. Send out by 2026-12-30." (the detail pane), or null without a lead time.</summary>
    public string? SendOutText => SendOutBy is { } send ? $"Due {CalibrationDue!.Value.ToIsoDay()}. Send out by {send.ToIsoDay()}." : null;

    /// <summary>At the calibration lab now (sent, not yet marked returned; TEQ.02).</summary>
    public bool IsAtLab => LabSentDate is not null;

    /// <summary>
    /// At the lab on <paramref name="day"/>: on or before <paramref name="today"/> while it is at the lab; on a later day while that
    /// day is before the expected return.
    /// </summary>
    public bool IsAtLabOn(DateTime day, DateTime today)
    {
        if (LabSentDate is not { } sent || day.Date < sent.Date) return false;
        if (day.Date <= today.Date) return true;
        return LabReturnDue is not { } back || day.Date <= back.Date;
    }

    /// <summary>"At the lab, back 2026-12-15".</summary>
    public string LabText => LabReturnDue is { } back ? $"At the lab, back {back.ToIsoDay()}" : "At the lab";

    /// <summary>"Sent 2026-12-01, back 2026-12-15" (the detail pane).</summary>
    public string? LabDetailText => LabSentDate is { } sent
        ? $"Sent {sent.ToIsoDay()}" + (LabReturnDue is { } back ? $", back {back.ToIsoDay()}" : string.Empty)
        : null;

    public static string StateText(CalibrationState state, DateTime? due, DateTime day) => state switch
    {
        CalibrationState.NotRecorded => "Calibration not recorded",
        CalibrationState.Expired => $"Calibration expired {due!.Value.ToString("d", C)}",
        CalibrationState.DueSoon => ((int)(due!.Value.Date - day.Date).TotalDays) switch
        {
            0 => "Calibration due today",
            1 => "Calibration due tomorrow",
            var n => $"Calibration due in {n.ToString(C)} days"
        },
        _ => $"Calibrated until {due!.Value.ToString("d", C)}"
    };

    public string StatusText => StatusTextOn(DateTime.Today);

    /// <summary>The status pill's words on <paramref name="day"/>: Retired, At the lab, Send out by …, or the calibration state.</summary>
    public string StatusTextOn(DateTime day)
    {
        if (IsRetired) return "Retired";
        if (IsAtLab) return LabText;
        var state = StateOn(day);
        if (state == CalibrationState.DueSoon && SendOutBy is { } send)
            return send.Date < day.Date ? $"Send out now, due {CalibrationDue!.Value.ToIsoDay()}" : $"Send out by {send.ToIsoDay()}";
        return StateText(state, CalibrationDue, day);
    }

    /// <summary>What a session stores about the instrument as it was when used.</summary>
    public SessionInstrument ToSessionInstrument() =>
        new(Id ?? 0, Name, string.IsNullOrWhiteSpace(MakeModel) ? null : MakeModel, SerialNumber, CalibrationDue);
}

/// <summary>
/// An instrument used in a test session, as it was then (name, serial number and calibration due date are kept,
/// so the record doesn't change when the instrument is recalibrated or edited later).
/// </summary>
public sealed record SessionInstrument(int InstrumentId, string Name, string? MakeModel, string? SerialNumber, DateTime? CalibrationDue)
{
    public string CalibrationDueDisplay => CalibrationDue?.ToString("d", CultureInfo.CurrentCulture) ?? "Not recorded";
}

/// <summary>An instrument whose calibration is expired or due soon (for the Dashboard).</summary>
public sealed record CalibrationDueItem(TestInstrument Instrument, CalibrationState State, DateTime Today)
{
    public string Label => Instrument.Label;
    public string Detail => string.Join(" · ", new[] { Instrument.Category, Instrument.MakeModel }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string StateText => TestInstrument.StateText(State, Instrument.CalibrationDue, Today);
    public bool IsExpired => State == CalibrationState.Expired;
}
