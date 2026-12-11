using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Testing;

namespace Olympus_2.Models.Planning;

/// <summary>One instrument to pack for a visit: the kit it comes from, its state on the visit day, and a pill tone for that state.</summary>
public sealed record PackingLine(string KitName, int InstrumentId, string InstrumentName, string StateText, string Tone, bool IsProblem);

/// <summary>
/// The visit packing list (shared block #14; the Boards visit sheet is the first user, Test Equipment and the Dashboard reuse it):
/// the kits for the modalities of the units to test, each kit's instruments, and for each its calibration on the visit day and
/// whether someone else holds it (booked or checked out). Reuses <see cref="InstrumentKits"/> and <see cref="InstrumentBookings"/>.
/// </summary>
public static class VisitPackingList
{
    /// <summary>The packing list for <paramref name="modalities"/> on <paramref name="visitDay"/>, kit by kit, problems first in each kit.</summary>
    public static List<PackingLine> Build(IEnumerable<InstrumentKit> kits, IEnumerable<TestInstrument> instruments,
        IEnumerable<InstrumentBooking> bookings, IEnumerable<string?> modalities, DateTime visitDay, int? currentUserId)
    {
        var day = visitDay.Date;
        var byId = instruments.Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value);
        var bookingList = bookings.ToList();
        var modalityList = modalities.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var lines = new List<PackingLine>();
        foreach (var kit in kits.Where(k => modalityList.Any(k.IsFor)).OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var kitLines = new List<PackingLine>();
            foreach (var id in kit.InstrumentIds.Distinct())
            {
                if (!byId.TryGetValue(id, out var instrument))
                {
                    kitLines.Add(new PackingLine(kit.Name, id, "An instrument no longer in the equipment list", "Missing", "Bad", true));
                    continue;
                }

                if (instrument.IsRetired)
                {
                    kitLines.Add(new PackingLine(kit.Name, id, instrument.Name, "Retired", "Bad", true));
                    continue;
                }

                if (InstrumentBookings.HeldOn(bookingList, id, day, currentUserId) is { } held)
                {
                    kitLines.Add(new PackingLine(kit.Name, id, instrument.Name, Capital(held.Describe()), "Warn", true));
                    continue;
                }

                var state = instrument.StateOn(day);
                var (tone, problem) = state switch
                {
                    CalibrationState.Expired => ("Bad", true),
                    CalibrationState.NotRecorded or CalibrationState.DueSoon => ("Warn", false),
                    _ => ("Ok", false)
                };
                kitLines.Add(new PackingLine(kit.Name, id, instrument.Name, TestInstrument.StateText(state, instrument.CalibrationDue, day), tone, problem));
            }

            lines.AddRange(kitLines.OrderByDescending(l => l.IsProblem).ThenBy(l => l.InstrumentName, StringComparer.CurrentCultureIgnoreCase));
        }

        return lines;
    }

    /// <summary>Reads the kits, instruments and bookings and builds the list (any thread; throws on a database error).</summary>
    public static List<PackingLine> Read(IEnumerable<string?> modalities, DateTime visitDay, int? currentUserId) =>
        Build(InstrumentKits.GetAll(), InstrumentManager.GetInstruments(includeRetired: true), InstrumentBookings.GetActive(DateTime.Today),
            modalities, visitDay, currentUserId);

    /// <summary>"3 instruments from 2 kits, 1 needs attention".</summary>
    public static string Summary(IReadOnlyCollection<PackingLine> lines)
    {
        if (lines.Count == 0) return "No kit is set up for these units' modalities.";
        var kits = lines.Select(l => l.KitName).Distinct().Count();
        var problems = lines.Count(l => l.IsProblem);
        return $"{lines.Count.Plural("instrument")} from {kits.Plural("kit")}" + (problems > 0 ? $", {problems} need attention" : "");
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
