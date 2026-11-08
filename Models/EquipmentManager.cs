using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using System.Globalization;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>Reads and writes sites and units. Every write checks that the signed-in account may edit.</summary>
public class EquipmentManager
{
    /// <summary>
    /// The account created in a fresh database. It has to choose a new password at first sign-in,
    /// so this default only ever opens the "choose a new password" step.
    /// </summary>
    public const string DefaultAdminUsername = "Admin";
    internal const string DefaultAdminPassword = "Admin";

    private const string SiteColumns =
        "ID, FacilityName, SiteName, AddressLine1, AddressLine2, City, State, ZIP, Photopath, Shortcode, CurrentTestStatus, Owner";

    private const string UnitColumns =
        "ID, SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, " +
        "LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths";

    // ------------------------------------------------------------------ sites

    public List<Sites> GetSites() => Db.Query($"SELECT {SiteColumns} FROM Sites", ReadSite);

    public Sites? GetSite(int siteId) =>
        Db.Query($"SELECT {SiteColumns} FROM Sites WHERE ID = $id", ReadSite, ("$id", siteId)) is [var s, ..] ? s : null;

    private static Sites ReadSite(SqliteDataReader r) => new()
    {
        SiteID = r.Int(0), FacilityName = r.Str(1), Name = r.Str(2), AddressLine1 = r.Str(3), AddressLine2 = r.Str(4),
        City = r.Str(5), State = r.Str(6), ZIP = r.Str(7), PhotoPath = r.Str(8), Shortcode = r.Str(9),
        CurrentTestStatus = r.Str(10), Owner = r.Str(11)
    };

    private static (string, object?)[] SiteParameters(Sites s) =>
    [
        ("$FacilityName", s.FacilityName), ("$name", s.Name), ("$AL1", s.AddressLine1), ("$AL2", s.AddressLine2),
        ("$City", s.City), ("$State", s.State), ("$ZIP", s.ZIP), ("$Photopath", s.PhotoPath),
        ("$Shortcode", s.Shortcode), ("$CurrentTestStatus", s.CurrentTestStatus), ("$Owner", s.Owner),
        ("$sid", s.SiteID)
    ];

    /// <summary>Adds a site unless one with the same name exists. Returns false when it already did.</summary>
    public bool AddSite(Sites? site)
    {
        if (site == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var added = Db.Execute(connection, """
                                           INSERT INTO Sites (FacilityName, SiteName, AddressLine1, AddressLine2, City, State, ZIP, Photopath, CurrentTestStatus, Shortcode, Owner)
                                           SELECT $FacilityName, $name, $AL1, $AL2, $City, $State, $ZIP, $Photopath, $CurrentTestStatus, $Shortcode, $Owner
                                           WHERE NOT EXISTS (SELECT 1 FROM Sites WHERE SiteName = $name)
                                           """, SiteParameters(site)) > 0;
        if (added) site.SiteID = (int)Db.ScalarLong(connection, "SELECT last_insert_rowid()");
        return added;
    }

    public void EditSite(Sites? site)
    {
        if (site == null) return;
        ClientAccess.EnsureCanEdit();
        Db.Execute("""
                   UPDATE Sites
                   SET FacilityName = $FacilityName, SiteName = $name, AddressLine1 = $AL1, AddressLine2 = $AL2,
                       City = $City, State = $State, ZIP = $ZIP, Photopath = $Photopath, Shortcode = $Shortcode,
                       CurrentTestStatus = $CurrentTestStatus, Owner = $Owner
                   WHERE ID = $sid
                   """, SiteParameters(site));
    }

    public void DeleteSite(int? siteId)
    {
        if (siteId == null) return;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        Db.Execute(connection, "DELETE FROM Sites WHERE ID = $id", ("$id", siteId));
        ClientAccess.ForgetSite(connection, siteId);   // clients assigned to it no longer see it
    }

    // ------------------------------------------------------------------ units

    public List<Units> GetUnits() => Db.Query($"SELECT {UnitColumns} FROM Units", ReadUnit);

    public Units? GetUnit(int unitId) =>
        Db.Query($"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", unitId)) is [var u, ..] ? u : null;

    /// <summary>Every unit that is an instance of the reference model (at any site).</summary>
    public List<Units> GetUnitsOfModel(int referenceModelId) =>
        Db.Query($"SELECT {UnitColumns} FROM Units WHERE ReferenceModelID = $r", ReadUnit, ("$r", referenceModelId));

    private static Units ReadUnit(SqliteDataReader r) => new()
    {
        id = r.Int(0), SiteID = r.Int(1), Modality = r.Str(2), Make = r.Str(3), Model = r.Str(4),
        SerialNumber = r.Str(5), ModelNumber = r.Str(6), LocalID = r.Str(7), Department = r.Str(8),
        PhotoPath = r.Str(9), Room = r.Str(10), LastTested = r.Date(11), CurrentStatus = r.Str(12),
        Notes = r.Str(13), Owner = r.Str(14), ReferenceModelID = r.Int(15), TestIntervalMonths = r.Int(16)
    };

    private static (string, object?)[] UnitParameters(Units u) =>
    [
        ("$SiteID", u.SiteID), ("$Modality", u.Modality), ("$Make", u.Make), ("$Model", u.Model),
        ("$SerialNumber", u.SerialNumber), ("$ModelNumber", u.ModelNumber), ("$LocalID", u.LocalID),
        ("$Department", u.Department), ("$Photopath", u.PhotoPath), ("$Room", u.Room),
        ("$LastTested", u.LastTested), ("$CurrentStatus", u.CurrentStatus), ("$Notes", u.Notes),
        ("$Owner", u.Owner), ("$ReferenceModelID", u.ReferenceModelID), ("$TestIntervalMonths", u.TestIntervalMonths),
        ("$ID", u.id)
    ];

    /// <summary>
    /// Adds a unit unless one with the same serial number exists. Sets the unit's id and returns true
    /// when it was added.
    /// </summary>
    public bool AddUnit(Units? unit)
    {
        if (unit == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        var added = Db.Execute(connection, """
                                           INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths)
                                           SELECT $SiteID, $Modality, $Make, $Model, $SerialNumber, $ModelNumber, $LocalID, $Department, $Photopath, $Room, $LastTested, $CurrentStatus, $Notes, $Owner, $ReferenceModelID, $TestIntervalMonths
                                           WHERE NOT EXISTS (SELECT 1 FROM Units WHERE SerialNumber = $SerialNumber)
                                           """, UnitParameters(unit)) > 0;
        if (added) unit.id = (int)Db.ScalarLong(connection, "SELECT last_insert_rowid()");
        return added;
    }

    public void EditUnit(Units? unit)
    {
        if (unit == null) return;
        ClientAccess.EnsureCanEdit();
        var before = unit.id is { } id ? GetUnit(id) : null;
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        Db.Execute(transaction, """
                                UPDATE Units
                                SET SiteID = $SiteID, Modality = $Modality, Make = $Make, Model = $Model, SerialNumber = $SerialNumber,
                                    ModelNumber = $ModelNumber, LocalID = $LocalID, Department = $Department, Photopath = $Photopath,
                                    Room = $Room, Notes = $Notes, Owner = $Owner, ReferenceModelID = $ReferenceModelID,
                                    TestIntervalMonths = $TestIntervalMonths
                                WHERE ID = $ID
                                """, UnitParameters(unit));
        if (before is not null)
            AuditTrail.RecordChanges(transaction, "Unit", (unit.id ?? 0).ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("SiteID", before.SiteID?.ToString(CultureInfo.InvariantCulture), unit.SiteID?.ToString(CultureInfo.InvariantCulture)),
                ("Modality", before.Modality, unit.Modality),
                ("Make", before.Make, unit.Make),
                ("Model", before.Model, unit.Model),
                ("SerialNumber", before.SerialNumber, unit.SerialNumber),
                ("Room", before.Room, unit.Room),
                ("Owner", before.Owner, unit.Owner),
                ("ReferenceModelID", before.ReferenceModelID?.ToString(CultureInfo.InvariantCulture), unit.ReferenceModelID?.ToString(CultureInfo.InvariantCulture)),
                ("TestIntervalMonths", before.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture), unit.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture)),
            });
        transaction.Commit();
    }

    /// <summary>Deletes the unit with its reports, test sessions and results, shielding designs and verifications.</summary>
    public void DeleteUnit(int? unitId)
    {
        if (unitId == null) return;
        ClientAccess.EnsureCanEdit();
        new UnitReportManager().DeleteReportsForUnit(unitId);
        new ShieldingManager().DeleteDesignsForUnit(unitId);
        Imaging.ImageSeriesManager.DeleteForUnit(unitId.Value);
        using var connection = Db.Open();
        using var transaction = connection.BeginTransaction();
        var verificationIds = Shielding.ShieldingVerificationManager.DeleteForUnit(transaction, unitId.Value);
        Db.Execute(transaction, "DELETE FROM TestResults WHERE SessionID IN (SELECT ID FROM TestSessions WHERE UnitID = $id)", ("$id", unitId));
        Db.Execute(transaction, "DELETE FROM TestSessionInstruments WHERE SessionID IN (SELECT ID FROM TestSessions WHERE UnitID = $id)", ("$id", unitId));
        Db.Execute(transaction, "DELETE FROM TestSessions WHERE UnitID = $id", ("$id", unitId));
        Db.Execute(transaction, "DELETE FROM Units WHERE ID = $id", ("$id", unitId));
        AuditTrail.Record(transaction, "Unit", unitId.Value.ToString(CultureInfo.InvariantCulture), AuditTrail.Deleted);
        transaction.Commit();
        Services.VerificationPhotoStore.DeleteFolders(verificationIds);
    }

    /// <summary>Creates and upgrades every table (see <see cref="DatabaseSchema"/>).</summary>
    public void createTables() => DatabaseSchema.EnsureCreated();
}
