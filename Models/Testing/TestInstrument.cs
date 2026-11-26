using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

    public CalibrationState StateOn(DateTime day) => StateOf(CalibrationDue, day);
    public bool IsExpiredOn(DateTime day) => StateOn(day) == CalibrationState.Expired;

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

    public string StatusText => IsRetired ? "Retired" : StateText(StateOn(DateTime.Today), CalibrationDue, DateTime.Today);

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
