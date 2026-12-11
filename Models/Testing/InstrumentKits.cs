using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// An equipment kit: a named list of instruments taken together for one modality ("CT kit", "Mammo kit"). The testing dialog's
/// Use Kit ticks them all; the site visit plan warns about a kit instrument whose calibration lapses before the visit or that
/// someone else has booked.
/// </summary>
public sealed class InstrumentKit
{
    public int? Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>The modality the kit is for (a <see cref="Modalities"/> name); null = any modality.</summary>
    public string? Modality { get; set; }

    public string? Notes { get; set; }

    /// <summary>The instruments in the kit (<c>TestInstruments.ID</c>).</summary>
    public List<int> InstrumentIds { get; set; } = new();

    public DateTime? CreatedDate { get; set; }
    public DateTime? ModifiedDate { get; set; }

    /// <summary>True when the kit is for <paramref name="modality"/> (or for any modality).</summary>
    public bool IsFor(string? modality) =>
        Modality is null || (modality is not null && (Modalities.Is(modality, Modality) || Modalities.Is(Modality, modality)));

    public override string ToString() => Name;
}

/// <summary>
/// SQLite storage for equipment kits: <c>InstrumentKits</c> (synced like <c>TestInstruments</c>) and its aggregate child
/// <c>InstrumentKitItems</c> (one row per instrument, replaced whole on save).
/// </summary>
public static class InstrumentKits
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS InstrumentKits (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   Modality  TEXT,
                                   Notes  TEXT,
                                   CreatedDate  TEXT,
                                   ModifiedDate  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS InstrumentKitItems (
                                   KitID  INTEGER NOT NULL,
                                   InstrumentID  INTEGER NOT NULL,
                                   PRIMARY KEY (KitID, InstrumentID));
                               """);
    }

    /// <summary>Every kit in name order, with its instruments.</summary>
    public static List<InstrumentKit> GetAll()
    {
        using var connection = Db.Open();
        var kits = Db.Query(connection, "SELECT ID, Name, Modality, Notes, CreatedDate, ModifiedDate FROM InstrumentKits ORDER BY Name COLLATE NOCASE",
            r => new InstrumentKit
            {
                Id = r.Int(0), Name = r.Str(1) ?? string.Empty, Modality = r.Str(2), Notes = r.Str(3), CreatedDate = r.Date(4), ModifiedDate = r.Date(5)
            });
        var items = Db.Query(connection, "SELECT KitID, InstrumentID FROM InstrumentKitItems ORDER BY InstrumentID", r => (Kit: r.Int(0) ?? 0, Instrument: r.Int(1) ?? 0));
        foreach (var kit in kits)
            kit.InstrumentIds = items.Where(i => i.Kit == kit.Id).Select(i => i.Instrument).ToList();
        return kits;
    }

    /// <summary>Why the kit can't be saved, or null.</summary>
    public static string? Problem(InstrumentKit kit)
    {
        if (string.IsNullOrWhiteSpace(kit.Name)) return "Give the kit a name.";
        if (kit.InstrumentIds.Count == 0) return "Tick at least one instrument for the kit.";
        return null;
    }

    /// <summary>Adds or updates a kit and replaces its instrument list (sets the id of a new one).</summary>
    public static void Save(InstrumentKit kit)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(kit) is { } problem) throw new ArgumentException(problem);

        var now = DateTime.UtcNow;
        kit.CreatedDate ??= now;
        kit.ModifiedDate = now;
        (string, object?)[] p =
        [
            ("$id", kit.Id), ("$name", kit.Name.Trim()), ("$modality", kit.Modality.NullIfBlank()), ("$notes", kit.Notes.NullIfBlank()),
            ("$created", kit.CreatedDate), ("$modified", kit.ModifiedDate)
        ];
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (kit.Id is null)
            kit.Id = (int)Db.Insert(transaction, """
                                                 INSERT INTO InstrumentKits (Name, Modality, Notes, CreatedDate, ModifiedDate)
                                                 VALUES ($name, $modality, $notes, $created, $modified)
                                                 """, p);
        else if (Db.Execute(transaction, """
                                         UPDATE InstrumentKits SET Name = $name, Modality = $modality, Notes = $notes, ModifiedDate = $modified
                                         WHERE ID = $id
                                         """, p) == 0)
            throw new InvalidOperationException("This kit no longer exists (it may have been deleted on another computer), so the change was not saved.");

        Db.Execute(transaction, "DELETE FROM InstrumentKitItems WHERE KitID = $id", ("$id", kit.Id));
        foreach (var instrumentId in kit.InstrumentIds.Distinct())
            Db.Execute(transaction, "INSERT INTO InstrumentKitItems (KitID, InstrumentID) VALUES ($kit, $i)", ("$kit", kit.Id), ("$i", instrumentId));
        transaction.Commit();
    }

    public static void Delete(int kitId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM InstrumentKitItems WHERE KitID = $id", ("$id", kitId));
        Db.Execute(transaction, "DELETE FROM InstrumentKits WHERE ID = $id", ("$id", kitId));
        transaction.Commit();
    }

    /// <summary>Takes a deleted instrument out of every kit (inside the instrument's delete transaction).</summary>
    internal static void ForgetInstrument(SqliteTransaction transaction, int instrumentId) =>
        Db.Execute(transaction, "DELETE FROM InstrumentKitItems WHERE InstrumentID = $id", ("$id", instrumentId));

    /// <summary>The kits for a modality (and those for any modality), in name order.</summary>
    public static List<InstrumentKit> ForModality(IEnumerable<InstrumentKit> kits, string? modality) =>
        kits.Where(k => k.IsFor(modality)).ToList();

    /// <summary>
    /// The site visit plan's warnings for the kits of the visit's modalities: a kit instrument whose calibration runs out before
    /// <paramref name="visitDay"/>, one that is retired or no longer in the equipment list, and one booked or checked out by
    /// someone other than <paramref name="currentUserId"/> on that day.
    /// </summary>
    public static List<string> VisitWarnings(IEnumerable<InstrumentKit> kits, IEnumerable<TestInstrument> instruments,
        IEnumerable<InstrumentBooking> bookings, IEnumerable<string?> modalities, DateTime visitDay, int? currentUserId)
    {
        var day = visitDay.Date;
        var byId = instruments.Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value);
        var bookingList = bookings.ToList();
        var modalityList = modalities.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var warnings = new List<string>();
        foreach (var kit in kits.Where(k => modalityList.Any(k.IsFor)))
        {
            foreach (var id in kit.InstrumentIds)
            {
                if (!byId.TryGetValue(id, out var instrument))
                {
                    warnings.Add($"Kit '{kit.Name}': an instrument is no longer in the equipment list");
                    continue;
                }

                if (instrument.IsRetired)
                    warnings.Add($"Kit '{kit.Name}': {instrument.Name} is retired");
                else if (instrument.IsAtLabOn(day, DateTime.Today))
                    warnings.Add($"Kit '{kit.Name}': {instrument.Name} is at the calibration lab" +
                                 (instrument.LabReturnDue is { } back ? $" until {back.ToIsoDay()}" : string.Empty));
                else if (instrument.CalibrationDue is { } due && due.Date < day)
                    warnings.Add($"Kit '{kit.Name}': {instrument.Name} calibration due {due.ToIsoDay()}, before the visit");
                if (InstrumentBookings.HeldOn(bookingList, id, day, currentUserId) is { } held)
                    warnings.Add($"Kit '{kit.Name}': {instrument.Name} {held.Describe()}");
            }
        }

        return warnings;
    }

    /// <summary>
    /// Who is free (TEQ.12): each kit for <paramref name="modality"/> (every kit when null) on <paramref name="day"/>, ready kits
    /// first. The state is the first that applies: Not ready (an instrument retired, missing or out of calibration that day), At the lab, Booked (by someone other than
    /// <paramref name="currentUserId"/>), Due soon, or Ready.
    /// </summary>
    public static List<KitAvailability> AvailabilityOn(IEnumerable<InstrumentKit> kits, IEnumerable<TestInstrument> instruments,
        IEnumerable<InstrumentBooking> bookings, DateTime day, string? modality, DateTime today, int? currentUserId)
    {
        var byId = instruments.Where(i => i.Id is not null).ToDictionary(i => i.Id!.Value);
        var bookingList = bookings.ToList();
        var rows = new List<KitAvailability>();
        foreach (var kit in kits.Where(k => modality is null || k.IsFor(modality)))
        {
            var members = kit.InstrumentIds.Select(id => byId.GetValueOrDefault(id)).ToList();
            var notReady = members.Where(i => i is null || i.IsRetired || i.StateOn(day) == CalibrationState.Expired).ToList();
            var atLab = members.OfType<TestInstrument>().Where(i => i.IsAtLabOn(day, today)).ToList();
            var held = kit.InstrumentIds.Select(id => InstrumentBookings.HeldOn(bookingList, id, day, currentUserId)).OfType<InstrumentBooking>().ToList();
            var dueSoon = members.OfType<TestInstrument>().Where(i => i.StateOn(day) == CalibrationState.DueSoon).ToList();
            KitAvailability row;
            if (members.Count == 0) row = new(kit, KitAvailability.NotReady, "No instruments in the kit");
            else if (notReady.Count > 0)
                row = new(kit, KitAvailability.NotReady, "Out of calibration: " +
                                                         string.Join(", ", notReady.Select(i => i is null ? "a deleted instrument" : i.IsRetired ? $"{i.Name} (retired)" : i.Name)));
            else if (atLab.Count > 0) row = new(kit, KitAvailability.AtLab, "At the lab: " + string.Join(", ", atLab.Select(i => i.Name)));
            else if (held.Count > 0)
                row = new(kit, KitAvailability.Booked, $"Booked by {string.Join(", ", held.Select(b => b.HolderName).Distinct())}");
            else if (dueSoon.Count > 0)
                row = new(kit, KitAvailability.DueSoon, string.Join(", ", dueSoon.Select(i => $"{i.Name} due {i.CalibrationDue!.Value.ToIsoDay()}")));
            else row = new(kit, KitAvailability.Ready, "Every instrument is free and in calibration");
            rows.Add(row);
        }

        return rows.OrderBy(r => r.Rank).ThenBy(r => r.Kit.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}

/// <summary>A kit's state on a chosen day (the Kits view's "Who is free", TEQ.12).</summary>
public sealed record KitAvailability(InstrumentKit Kit, string State, string Detail)
{
    public const string Ready = "Ready";
    public const string DueSoon = "Due soon";
    public const string Booked = "Booked";
    public const string AtLab = "At the lab";
    public const string NotReady = "Not ready";

    public string Name => Kit.Name;

    /// <summary>Ready first.</summary>
    public int Rank => State switch { Ready => 0, DueSoon => 1, Booked => 2, AtLab => 3, _ => 4 };
}
