using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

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
/// A piece of test equipment (meter, ion chamber, phantom…) with its calibration. A test session records which
/// instruments were used; a session can't be completed with an instrument whose calibration had expired by the
/// test date.
/// </summary>
public sealed class TestInstrument
{
    public const int DueSoonDays = 30;

    public static readonly IReadOnlyList<string> Categories = new[]
    {
        "Multi-function meter (kVp, dose, time, HVL)", "Ion chamber", "Electrometer", "Survey meter", "Solid-state dosimeter",
        "Light meter / photometer", "Phantom", "Thermometer / barometer", "Other"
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

    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    private static CultureInfo C => CultureInfo.CurrentCulture;

    public string MakeModel => string.Join(" ", new[] { Make, Model }.Where(x => !string.IsNullOrWhiteSpace(x)));
    public string Label => string.IsNullOrWhiteSpace(SerialNumber) ? Name : $"{Name} (S/N {SerialNumber})";
    public string CalibrationDateDisplay => CalibrationDate?.ToString("d", C) ?? "—";
    public string CalibrationDueDisplay => CalibrationDue?.ToString("d", C) ?? "—";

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
