using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models;

/// <summary>The kinds of data problem Check Data finds (EQM.06).</summary>
public enum UnitDataProblemKind
{
    MissingSerial,
    DuplicateSerial,
    NoReferenceModel,
    RoomSpelledTwoWays,
    NeverTestedInstalledLong,
    NoPhysicist
}

/// <summary>
/// One data problem: what it is, the units it covers and, for a room spelled two ways, the spelling the Merge fix sets
/// (the one most units use).
/// </summary>
public sealed record UnitDataProblem(UnitDataProblemKind Kind, string Title, string Detail, IReadOnlyList<int> UnitIds, string? MergeTo = null)
{
    public int Count => UnitIds.Count;
}

/// <summary>
/// Check Data (EQM.06): finds the register's data problems among units in use: no serial number, a serial number on two units,
/// no reference model, a room spelled two ways at one site ("Room 4", "room 4", "Rm. 4"), installed over a year ago and never
/// tested, and no primary physicist. Retired units are left out. Pure.
/// </summary>
public static partial class UnitDataCheck
{
    /// <summary>Every problem found, in the order of <see cref="UnitDataProblemKind"/>; one per duplicated serial and per room.</summary>
    public static IReadOnlyList<UnitDataProblem> Find(IReadOnlyList<Units> units, IReadOnlyDictionary<int, string> siteNames, DateTime today)
    {
        var live = units.Where(u => u.id is not null && !u.IsRetired).ToList();
        var problems = new List<UnitDataProblem>();
        string Site(Units u) => u.SiteID is { } s && siteNames.TryGetValue(s, out var n) ? n : "(no site)";

        var noSerial = live.Where(u => string.IsNullOrWhiteSpace(u.SerialNumber)).ToList();
        if (noSerial.Count > 0)
            problems.Add(new(UnitDataProblemKind.MissingSerial, "No serial number", $"{noSerial.Count.Plural("unit")} without a serial number.", Ids(noSerial)));

        foreach (var g in live.Where(u => !string.IsNullOrWhiteSpace(u.SerialNumber))
                     .GroupBy(u => SerialKey(u.SerialNumber!), StringComparer.Ordinal).Where(g => g.Count() > 1))
            problems.Add(new(UnitDataProblemKind.DuplicateSerial, "Serial number on two units",
                $"Serial {g.First().SerialNumber!.Trim()} is on {g.Count().Plural("unit")}: " + string.Join(", ", g.Select(u => $"{Units.MakeModelLabel(u)} at {Site(u)}")) + ".",
                Ids(g)));

        var noModel = live.Where(u => u.ReferenceModelID is null).ToList();
        if (noModel.Count > 0)
            problems.Add(new(UnitDataProblemKind.NoReferenceModel, "No reference model",
                $"{noModel.Count.Plural("unit")} not linked to a reference model (no reference values or specifications).", Ids(noModel)));

        foreach (var site in live.Where(u => !string.IsNullOrWhiteSpace(u.Room)).GroupBy(u => u.SiteID))
            foreach (var room in site.GroupBy(u => RoomKey(u.Room!), StringComparer.Ordinal))
            {
                var spellings = room.GroupBy(u => u.Room!.Trim(), StringComparer.Ordinal).OrderByDescending(s => s.Count())
                    .ThenBy(s => s.Key, StringComparer.Ordinal).ToList();
                if (spellings.Count < 2) continue;
                problems.Add(new(UnitDataProblemKind.RoomSpelledTwoWays, "Room spelled two ways",
                    $"At {Site(room.First())}: " + string.Join(", ", spellings.Select(s => $"\"{s.Key}\" ({s.Count()})")) + $". Merge sets \"{spellings[0].Key}\".",
                    Ids(room), spellings[0].Key));
            }

        var never = live.Where(u => u.IsInService && u.LastTested is null && u.InstallDate is { } i && i.Date <= today.Date.AddYears(-1)).ToList();
        if (never.Count > 0)
            problems.Add(new(UnitDataProblemKind.NeverTestedInstalledLong, "Never tested, installed over a year ago",
                $"{never.Count.Plural("unit")} in service for over a year with no test recorded (a missing import, or a missed test).", Ids(never)));

        var noPhysicist = live.Where(u => string.IsNullOrWhiteSpace(u.Owner)).ToList();
        if (noPhysicist.Count > 0)
            problems.Add(new(UnitDataProblemKind.NoPhysicist, "No primary physicist", $"{noPhysicist.Count.Plural("unit")} without a primary physicist.", Ids(noPhysicist)));

        return problems;
    }

    /// <summary>A serial number as compared: letters and digits only, upper case.</summary>
    public static string SerialKey(string serial) => NotLetterOrDigit().Replace(serial, string.Empty).ToUpperInvariant();

    /// <summary>
    /// A room as compared: lower case, "rm" and "room" taken as the same, punctuation and spaces dropped ("Rm. 4" = "room 4" = "Room4").
    /// </summary>
    public static string RoomKey(string room)
    {
        var text = room.Trim().ToLowerInvariant();
        text = RoomWord().Replace(text, "room");
        return NotLetterOrDigit().Replace(text, string.Empty);
    }

    private static List<int> Ids(IEnumerable<Units> units) => units.Select(u => u.id!.Value).ToList();

    [GeneratedRegex("[^\\p{L}\\p{Nd}]")]
    private static partial Regex NotLetterOrDigit();

    [GeneratedRegex("^rm\\b\\.?")]
    private static partial Regex RoomWord();
}
