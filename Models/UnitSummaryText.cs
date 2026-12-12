using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models;

/// <summary>
/// Copy Summary on a unit's header (SWS.04): the unit as plain text for an email or a service ticket. Pure: one line per fact
/// that is set (make and model, serial number, site and room, last test, next due).
/// </summary>
public static class UnitSummaryText
{
    public static string Build(Units unit, string? siteName, DueItem? due)
    {
        var lines = new (string Label, string? Value)[]
        {
            ("Unit", Units.MakeModelLabel(unit)),
            ("Modality", Modalities.Normalize(unit.Modality) ?? unit.Modality),
            ("Model number", unit.ModelNumber),
            ("Serial number", unit.SerialNumber),
            ("Local ID", unit.LocalID),
            ("Site", siteName),
            ("Room", unit.Room),
            ("Last tested", unit.LastTested?.ToIsoDay() ?? "Never"),
            ("Next due", due is null ? null : due.NextDue?.ToIsoDay() ?? due.StateText),
            ("Test interval", due?.IntervalText)
        };
        return string.Join(Environment.NewLine, lines.Where(l => !string.IsNullOrWhiteSpace(l.Value)).Select(l => $"{l.Label}: {l.Value!.Trim()}"));
    }
}
