using System;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>The unit a site reports as added, or as the replacement of another (Q29): what staff put in the unit register when they accept.</summary>
public sealed record ReportedUnit(string Modality, string Make, string Model, string? SerialNumber, string? Room)
{
    /// <summary>"GE Optima (CT)".</summary>
    public string Label => $"{string.Join(" ", new[] { Make, Model }.Where(s => !string.IsNullOrWhiteSpace(s)))} ({Modality})";

    /// <summary>"Room 4 · S/N 123", empty without either.</summary>
    public string Detail => string.Join(" · ", new[]
        { Room.NullIfBlank() is { } room ? $"Room {room}" : null, SerialNumber.NullIfBlank() is { } serial ? $"S/N {serial}" : "Serial number not known yet" }.OfType<string>());
}

/// <summary>
/// Unit changes that a site reports (Q29): a unit added, removed or replaced, as a client request. The report changes nothing by itself: staff
/// accept it, and only then the unit register changes, in the same transaction as the request.
/// </summary>
public static partial class ClientRequests
{
    /// <summary>
    /// A client account reports a unit change of one of its sites: <paramref name="unitId"/> is the unit that is gone (removed or replaced),
    /// <paramref name="newUnit"/> the one that came (added, or the replacement). Returns the new request's ID.
    /// </summary>
    public static int ReportUnitChange(int siteId, string kind, int? unitId, ReportedUnit? newUnit, DateTime eventDate, string? note, DateTime now)
    {
        if (!SiteReportWrites.IsUnitChange(kind)) throw new ArgumentException("Choose what happened to the unit.", nameof(kind));
        if (kind == SiteReportWrites.UnitAdded ? unitId is not null : unitId is null) throw new ArgumentException("Choose the unit that is no longer there.", nameof(unitId));
        if (kind == SiteReportWrites.UnitRemoved ? newUnit is not null : newUnit is null) throw new ArgumentException("Enter the new unit.", nameof(newUnit));
        var unit = newUnit is null ? null : Checked(newUnit);
        if (note is { Length: > ClientWrites.MaxNoteLength }) throw new ArgumentException($"Keep the note under {ClientWrites.MaxNoteLength} characters.", nameof(note));

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var user = ClientAccess.EnsureClientOfSite(transaction, siteId);
        if (unitId is not null && ClientAccess.SiteOfUnit(transaction, unitId) != siteId) throw new UnauthorizedAccessException(ClientAccess.OtherSiteMessage);
        ClientAccess.EnsureInArea(transaction, user, unitId);
        if (unit is not null && !ClientAccess.InArea(user, unit.Modality)) throw new UnauthorizedAccessException(ClientAccess.OtherModalityMessage);
        var id = (int)Db.Insert(transaction, """
                                             INSERT INTO ClientRequests (SiteID, UnitID, Kind, Note, Status, CreatedByUserID, CreatedByName, CreatedDate,
                                                                         Modality, Make, Model, SerialNumber, Room, EventDate)
                                             VALUES ($site, $unit, $kind, $note, $status, $user, $name, $now, $modality, $make, $model, $serial, $room, $on)
                                             """,
            ("$site", siteId), ("$unit", unitId), ("$kind", kind), ("$note", note.NullIfBlank()), ("$status", ClientWrites.Open), ("$user", user.UserId),
            ("$name", user.DisplayName), ("$now", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)), ("$modality", unit?.Modality), ("$make", unit?.Make),
            ("$model", unit?.Model), ("$serial", unit?.SerialNumber), ("$room", unit?.Room), ("$on", Day(eventDate)));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Kind", null, unit is null ? kind : $"{kind}: {unit.Label}");
        transaction.Commit();
        return id;
    }

    /// <summary>The reported unit with its values trimmed; refuses one that the practice could not use.</summary>
    private static ReportedUnit Checked(ReportedUnit unit)
    {
        if (!ModalityNames.All.Contains(unit.Modality)) throw new ArgumentException("Choose the modality of the new unit.", nameof(unit));
        var clean = new ReportedUnit(unit.Modality, unit.Make.Trim(), unit.Model.Trim(), unit.SerialNumber.NullIfBlank()?.Trim(), unit.Room.NullIfBlank()?.Trim());
        if (clean.Make.Length == 0 || clean.Model.Length == 0) throw new ArgumentException("Enter the make and model of the new unit.", nameof(unit));
        if (new[] { clean.Make, clean.Model, clean.SerialNumber, clean.Room }.Any(v => v?.Length > SiteReportWrites.MaxUnitTextLength))
            throw new ArgumentException($"Keep each value of the unit under {SiteReportWrites.MaxUnitTextLength} characters.", nameof(unit));
        return clean;
    }

    /// <summary>What <see cref="AcceptUnitChange"/> did: the unit that is now in the register, and the one that was retired.</summary>
    public sealed record AcceptedUnitChange(int? NewUnitId, int? RetiredUnitId);

    /// <summary>
    /// Accept (administrators and physicists, one click): puts the reported unit in the unit register, or finds the one staff already added with the
    /// same serial number at the site, retires the unit that is gone, links the two for a replacement, and closes the request. All or nothing.
    /// The site sees the unit and "Accepted".
    /// </summary>
    public static AcceptedUnitChange AcceptUnitChange(int requestId, User actor, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ClientAccess.EnsureCanEdit(actor);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var request = Db.Query(transaction, $"SELECT {Columns} FROM ClientRequests WHERE ID = $id", Read, ("$id", requestId)).FirstOrDefault()
                      ?? throw new InvalidOperationException("That request no longer exists.");
        if (!request.IsUnitChange) throw new InvalidOperationException("Only a reported unit change can be accepted.");
        if (!request.IsOpen) throw new InvalidOperationException("The request was withdrawn or decided meanwhile.");
        var day = (request.EventDate ?? today).Date;
        int? added = null, retired = null;
        if (request.NewUnit is { } reported) added = AddReported(transaction, request, reported, actor, day);
        if (request.UnitId is { } goneId && EquipmentManager.UnitInUse(transaction, goneId) is { } gone)
        {
            if (added == goneId) throw new InvalidOperationException("The new unit has the serial number of the unit it replaces. Decline the report and ask the site to check it.");
            if (!gone.IsRetired)
            {
                EquipmentManager.RetireUnit(transaction, gone, day, $"{request.Kind}, reported by {request.CreatedByName ?? "the site"}", added);
                retired = goneId;
            }
        }

        Db.Execute(transaction, "UPDATE ClientRequests SET Status = $s, DecidedBy = $by, DecidedDate = $d WHERE ID = $id",
            ("$s", SiteReportWrites.Accepted), ("$by", actor.DisplayName), ("$d", Day(today)), ("$id", requestId));
        AuditTrail.Record(transaction, Entity, Key(requestId), AuditTrail.Changed, "Status", request.Status, SiteReportWrites.Accepted);
        transaction.Commit();
        return new AcceptedUnitChange(added, retired);
    }

    private static int AddReported(SqliteTransaction transaction, ClientRequest request, ReportedUnit reported, User actor, DateTime day)
    {
        // Units have one serial number each in the register; a unit without one yet gets a stand-in that says so and stays unique.
        var serial = reported.SerialNumber.NullIfBlank() ?? $"TBC-{request.Id}-{day:yyyyMMdd}";
        var there = Db.Query(transaction, "SELECT ID, CAST(SiteID AS INTEGER) FROM Units WHERE SerialNumber = $s", r => (Id: r.Int(0) ?? 0, Site: r.Int(1)), ("$s", serial));
        if (there.FirstOrDefault(u => u.Site == request.SiteId) is { Id: > 0 } known) return known.Id;
        if (there.Count > 0) throw new InvalidOperationException($"A unit with the serial number {serial} is in the register at another site. Move that unit, or decline the report.");
        var owner = Db.Query(transaction, "SELECT Owner FROM Sites WHERE ID = $s", r => r.Str(0), ("$s", request.SiteId)).FirstOrDefault();
        var unit = new Units
        {
            SiteID = request.SiteId, Modality = reported.Modality, Make = reported.Make, Model = reported.Model, SerialNumber = serial, Room = reported.Room,
            InstallDate = day, Owner = owner.NullIfBlank() ?? actor.DisplayName,
            Notes = $"Reported by {request.CreatedByName ?? "the site"} on {request.CreatedDate.ToIsoDay()}." + (request.Note.NullIfBlank() is { } note ? " " + note : "")
        };
        if (!EquipmentManager.AddUnit(transaction, unit)) throw new InvalidOperationException("The unit could not be added to the register.");
        return unit.id!.Value;
    }
}
