using System;
using System.Collections.Generic;
using System.Globalization;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the unit tabs' Details tab shows about the selected unit, built once per selection. The next-due text, the
/// test interval and the reference model's values are worked out afterwards (they are null or empty until then); the
/// unit photo is the page's own.
/// </summary>
public sealed record SelectedUnitDetails(string? Modality, string? Make, string? Model, string? SerialNumber, string? ModelNumber,
    string? LocalID, string? Department, string LastTestDate, string? CurrentTestStatus, string? NextDue, string? TestInterval,
    string? Notes, string? RoomNumber, string? Owner, string? Photopath)
{
    public string ServiceStatus { get; init; } = UnitServiceStatus.InService;
    public bool IsOutOfService => ServiceStatus != UnitServiceStatus.InService;
    public string? Location { get; init; }
    public string? SoftwareVersion { get; init; }
    public string? Manufactured { get; init; }
    public string? Installed { get; init; }
    public string? AcceptanceTest { get; init; }
    public string? ServiceContact { get; init; }
    public string? ServiceContract { get; init; }

    /// <summary>"Retired on … · Replaced by …" or "Replaces …" (<see cref="EquipmentManager.LineageText"/>); null for neither.</summary>
    public string? Lineage { get; init; }
    public bool HasLineage => !string.IsNullOrWhiteSpace(Lineage);
    public bool IsRetired { get; init; }

    /// <summary>The linked reference model's name and "n of m core fields filled"; null without one (or before it is read).</summary>
    public string? ReferenceModelName { get; init; }
    public string? ReferenceCompleteness { get; init; }

    /// <summary>The reference model's values by section (kV settings, focal spots…), read after the selection.</summary>
    public IReadOnlyList<WorkspaceSpecSection> ModelSpecs { get; init; } = Array.Empty<WorkspaceSpecSection>();
    public bool HasModelSpecs => ModelSpecs.Count > 0;

    /// <summary>
    /// The details of <paramref name="unit"/>, with no next-due text, test interval or model values yet. <paramref name="siteUnits"/>
    /// names the units its retirement line may name (the unit it was replaced by, the one it replaces).
    /// </summary>
    public static SelectedUnitDetails For(Units unit, IEnumerable<Units>? siteUnits = null) => new(
        unit.Modality, unit.Make, unit.Model, unit.SerialNumber, unit.ModelNumber, unit.LocalID, unit.Department,
        LastTestDateText(unit), unit.CurrentStatus, NextDue: null, TestInterval: null, unit.Notes, unit.Room, unit.Owner,
        unit.PhotoPath)
    {
        ServiceStatus = UnitServiceStatus.Normalize(unit.ServiceStatus),
        Location = unit.Location,
        SoftwareVersion = unit.SoftwareVersion,
        Manufactured = Day(unit.ManufactureDate),
        Installed = Day(unit.InstallDate),
        AcceptanceTest = Day(unit.AcceptanceTestDate),
        ServiceContact = unit.ServiceContact,
        ServiceContract = unit.ServiceContract,
        Lineage = EquipmentManager.LineageText(unit, siteUnits ?? Array.Empty<Units>()),
        IsRetired = unit.IsRetired
    };

    /// <summary>The unit's last test date as shown ("Never" for a unit never tested).</summary>
    public static string LastTestDateText(Units unit) => unit.LastTested?.ToString("d", CultureInfo.CurrentCulture) ?? "Never";

    private static string? Day(DateTime? date) => date?.ToString("d", CultureInfo.CurrentCulture);
}
