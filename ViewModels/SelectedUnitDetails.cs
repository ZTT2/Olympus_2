using System.Globalization;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the unit tabs' Details tab shows about the selected unit, built once per selection. The next-due text and
/// the test interval are worked out afterwards (they are null until then); the unit photo is the page's own.
/// </summary>
public sealed record SelectedUnitDetails(string? Modality, string? Make, string? Model, string? SerialNumber, string? ModelNumber,
    string? LocalID, string? Department, string LastTestDate, string? CurrentTestStatus, string? NextDue, string? TestInterval,
    string? Notes, string? RoomNumber, string? Owner, string? Photopath)
{
    /// <summary>The details of <paramref name="unit"/>, with no next-due text or test interval yet.</summary>
    public static SelectedUnitDetails For(Units unit) => new(
        unit.Modality, unit.Make, unit.Model, unit.SerialNumber, unit.ModelNumber, unit.LocalID, unit.Department,
        LastTestDateText(unit), unit.CurrentStatus, NextDue: null, TestInterval: null, unit.Notes, unit.Room, unit.Owner,
        unit.PhotoPath);

    /// <summary>The unit's last test date as shown ("Never" for a unit never tested).</summary>
    public static string LastTestDateText(Units unit) => unit.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";
}
