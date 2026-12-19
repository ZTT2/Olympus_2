using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using System.Globalization;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>Reads and writes sites and units. Every write checks that the signed-in account may edit.</summary>
public static partial class EquipmentManager
{
    /// <summary>
    /// The account created in a fresh database. It has to choose a new password at first sign-in,
    /// so this default only ever opens the "choose a new password" step.
    /// </summary>
    public const string DefaultAdminUsername = "Admin";
    internal const string DefaultAdminPassword = "Admin";

    private const string SiteColumns =
        "ID, FacilityName, SiteName, AddressLine1, AddressLine2, City, State, ZIP, Photopath, Shortcode, CurrentTestStatus, Owner, Latitude, Longitude, " +
        "MergedIntoID, MergedDate, ArchivedDate, ArchivedBy, ArchivedReason, HealthSystemID";

    private const string UnitColumns =
        "ID, SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, " +
        "LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths, ManufactureDate, " +
        "ServiceStatus, InstallDate, AcceptanceTestDate, SoftwareVersion, Location, ServiceContact, ServiceContract, " +
        "RetiredDate, RetiredReason, ReplacedByUnitID, WarrantyEndDate, ServiceContractEndDate, Features, DetectorSerial, TubeSerial, MergedIntoID, MergedDate";

    private static string? Day(System.DateTime? date) => date?.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ sites

    /// <summary>The sites in use: not archived (Q75) and not merged into another (Q72). Every list, count and picker reads these.</summary>
    public static List<Sites> GetSites() => Db.Query($"SELECT {SiteColumns} FROM Sites WHERE {LiveRecords.Site("Sites")}", ReadSite);

    /// <summary>The sites in use and the archived ones (never a merged duplicate): for search, restore and what checks every name.</summary>
    public static List<Sites> GetAllSites() => Db.Query($"SELECT {SiteColumns} FROM Sites WHERE MergedIntoID IS NULL", ReadSite);

    public static Sites? GetSite(int siteId) =>
        Db.Query($"SELECT {SiteColumns} FROM Sites WHERE ID = $id", ReadSite, ("$id", siteId)) is [var s, ..] ? s : null;

    private static Sites ReadSite(SqliteDataReader r) => new()
    {
        SiteID = r.Int(0), FacilityName = r.Str(1), Name = r.Str(2), AddressLine1 = r.Str(3), AddressLine2 = r.Str(4),
        City = r.Str(5), State = r.Str(6), ZIP = r.Str(7), PhotoPath = r.Str(8), Shortcode = r.Str(9),
        CurrentTestStatus = r.Str(10), Owner = r.Str(11), Latitude = r.Real(12), Longitude = r.Real(13),
        MergedIntoID = r.Int(14), MergedDate = r.Date(15), ArchivedDate = r.Date(16), ArchivedBy = r.Str(17), ArchivedReason = r.Str(18),
        HealthSystemID = r.Int(19)
    };

    private static (string, object?)[] SiteParameters(Sites s) =>
    [
        ("$FacilityName", s.FacilityName), ("$name", s.Name), ("$AL1", s.AddressLine1), ("$AL2", s.AddressLine2),
        ("$City", s.City), ("$State", s.State), ("$ZIP", s.ZIP), ("$Photopath", s.PhotoPath),
        ("$Shortcode", s.Shortcode), ("$CurrentTestStatus", s.CurrentTestStatus), ("$Owner", s.Owner),
        ("$Latitude", s.Latitude), ("$Longitude", s.Longitude),
        ("$sid", s.SiteID)
    ];

    /// <summary>Adds a site unless one with the same name exists. Returns false when it already did.</summary>
    public static bool AddSite(Sites? site)
    {
        if (site == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = AddSite(transaction, site);
        transaction.Commit();
        return added;
    }

    /// <summary><see cref="AddSite(Sites?)"/> inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static bool AddSite(SqliteTransaction transaction, Sites site)
    {
        var id = Db.Insert(transaction, """
                                           INSERT INTO Sites (FacilityName, SiteName, AddressLine1, AddressLine2, City, State, ZIP, Photopath, CurrentTestStatus, Shortcode, Owner, Latitude, Longitude)
                                           SELECT $FacilityName, $name, $AL1, $AL2, $City, $State, $ZIP, $Photopath, $CurrentTestStatus, $Shortcode, $Owner, $Latitude, $Longitude
                                           WHERE NOT EXISTS (SELECT 1 FROM Sites WHERE SiteName = $name AND MergedIntoID IS NULL)
                                           """, SiteParameters(site));
        var added = id > 0;   // 0: a row of that name was already there, nothing inserted
        if (added)
        {
            site.SiteID = (int)id;
            AuditTrail.Record(transaction, SiteEntity, Text(site.SiteID), AuditTrail.Created, null, null,
                $"{site.Name}{(string.IsNullOrWhiteSpace(site.City) ? "" : ", " + site.City)}");
        }

        return added;
    }

    /// <summary><see cref="EditSite(Sites?)"/> inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static bool EditSite(SqliteTransaction transaction, Sites site)
    {
        var before = site.SiteID is { } sid
            ? Db.Query(transaction, $"SELECT {SiteColumns} FROM Sites WHERE ID = $id", ReadSite, ("$id", sid)).FirstOrDefault()
            : null;
        var parameters = SiteParameters(site);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE ID = $sid AND SiteName IS NOT $name", parameters) > 0
            && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Sites WHERE SiteName = $name AND ID <> $sid AND MergedIntoID IS NULL", parameters) > 0)
            return false;
        Db.Execute(transaction, """
                                UPDATE Sites
                                SET FacilityName = $FacilityName, SiteName = $name, AddressLine1 = $AL1, AddressLine2 = $AL2,
                                    City = $City, State = $State, ZIP = $ZIP, Photopath = $Photopath, Shortcode = $Shortcode,
                                    CurrentTestStatus = $CurrentTestStatus, Owner = $Owner, Latitude = $Latitude, Longitude = $Longitude
                                WHERE ID = $sid
                                """, parameters);
        if (before is not null)
            AuditTrail.RecordChanges(transaction, SiteEntity, Text(site.SiteID), new (string, string?, string?)[]
            {
                ("FacilityName", before.FacilityName, site.FacilityName),
                ("SiteName", before.Name, site.Name),
                ("AddressLine1", before.AddressLine1, site.AddressLine1),
                ("AddressLine2", before.AddressLine2, site.AddressLine2),
                ("City", before.City, site.City),
                ("State", before.State, site.State),
                ("ZIP", before.ZIP, site.ZIP),
                ("Photopath", before.PhotoPath, site.PhotoPath),
                ("Shortcode", before.Shortcode, site.Shortcode),
                ("CurrentTestStatus", before.CurrentTestStatus, site.CurrentTestStatus),
                ("Owner", before.Owner, site.Owner),
                ("Latitude", SiteLocation.Text(before.Latitude), SiteLocation.Text(site.Latitude)),
                ("Longitude", SiteLocation.Text(before.Longitude), SiteLocation.Text(site.Longitude)),
            });
        return true;
    }

    /// <summary>
    /// Saves a site's changes. Returns false, and changes nothing, when the name CHANGES to one another site uses (compared
    /// as <see cref="AddSite"/> compares it). Sites that already share a name stay editable.
    /// </summary>
    public static bool EditSite(Sites? site)
    {
        if (site == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!EditSite(transaction, site)) return false;
        transaction.Commit();
        return true;
    }

    /// <summary>
    /// Deletes a site with its contacts and client access, in one transaction. Refused while the site still has
    /// units, dose reports or site documents: those are deleted on purpose, one by one, so no record is lost with the site.
    /// </summary>
    public static void DeleteSite(int? siteId)
    {
        if (siteId == null) return;
        ClientAccess.EnsureCanEdit();
        var id = siteId.Value;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var name = EnsureSiteDeletable(transaction, id);

        foreach (var contact in Db.Query(transaction, "SELECT ID, Name FROM SiteContacts WHERE SiteID = $id", r => (Id: r.GetInt32(0), Name: r.Str(1)), ("$id", id)))
            AuditTrail.Record(transaction, "SiteContact", Text(contact.Id), AuditTrail.Deleted, "Name", contact.Name, null);
        Db.Execute(transaction, "DELETE FROM SiteContacts WHERE SiteID = $id", ("$id", id));
        ClinicalProtocols.DeleteForSite(transaction, id);   // the site's protocol library (its units are gone)
        VisitTravel.DeleteForSite(transaction, id);   // the travel log of its visits
        Money.OutsideWork.DeleteForSite(transaction, id);   // its marks for work outside an agreement (Q30)
        SiteAccess.DeleteForSite(transaction, id);   // its access and rules card (SWS.02)
        SiteKeys.DeleteForSite(transaction, id);   // its keys and badges (B3.01)
        Testing.SiteTestRules.DeleteForSite(transaction, id);   // its own test rules (SWS.07)
        var floorMapFiles = new List<Action>();
        FloorMaps.FloorMapManager.DeleteForSite(transaction, id, floorMapFiles);   // its floor maps with their markers and notes
        Messages.Conversations.DeleteForSite(transaction, id);   // its conversations with the practice (D309)
        Dosimetry.DoseNotificationLevels.DeleteForSite(transaction, id);   // its own dose notification levels (DOS.11)
        Documents.DocumentLibraryTables.DeleteForSite(transaction, id);   // the documents shared with it (RES.14)
        VisitRatings.DeleteForSite(transaction, id);   // the ratings of its visits (Q48)
        TimeEntries.DeleteFor(transaction, "Sites", "ID = $id", ("$id", id));   // the header timer's time on it (SHL.13)
        Records.RecordTags.DeleteAll(transaction, Records.SiteUnitTags.SiteEntity, id);   // its tags (Q70)
        Db.Execute(transaction, "DELETE FROM Sites WHERE ID = $id", ("$id", id));
        ClientAccess.ForgetSite(transaction, id);   // clients assigned to it no longer see it
        CalendarTaskRepository.ClearDanglingLinks(transaction);   // tasks linked to the site stay, without the link
        if (name is not null) AuditTrail.Record(transaction, SiteEntity, Text(id), AuditTrail.Deleted, "SiteName", name, null);
        transaction.Commit();
        foreach (var action in floorMapFiles) action();
    }

    // ------------------------------------------------------------------ units

    /// <summary>
    /// The units in use: of a site that is not archived (Q75), and not merged into another (Q72); retired units are among them. For a
    /// signed-in client account that is limited to some modalities (Q77), its units only, here and below.
    /// </summary>
    public static List<Units> GetUnits() => InArea(Db.Query($"SELECT {UnitColumns} FROM Units WHERE {LiveRecords.Unit("Units")}", ReadUnit));

    /// <summary><see cref="GetUnits"/> and the units of archived sites (never a merged duplicate).</summary>
    public static List<Units> GetAllUnits() => InArea(Db.Query($"SELECT {UnitColumns} FROM Units WHERE MergedIntoID IS NULL", ReadUnit));

    /// <summary>The units of one site, an archived one too (the QC page's site read asks the database for them, QC-09).</summary>
    public static List<Units> GetUnitsOfSite(int siteId) =>
        InArea(Db.Query($"SELECT {UnitColumns} FROM Units WHERE CAST(SiteID AS INTEGER) = $s AND MergedIntoID IS NULL", ReadUnit, ("$s", siteId)));

    public static Units? GetUnit(int unitId) =>
        InArea(Db.Query($"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", unitId))) is [var u, ..] ? u : null;

    private static List<Units> InArea(List<Units> units) =>
        ClientAccess.AreaOf(GlobalConfig.currentUser) is { } area ? units.Where(u => area.Includes(u.Modality)).ToList() : units;

    private static Units ReadUnit(SqliteDataReader r) => new()
    {
        id = r.Int(0), SiteID = r.Int(1), Modality = r.Str(2), Make = r.Str(3), Model = r.Str(4),
        SerialNumber = r.Str(5), ModelNumber = r.Str(6), LocalID = r.Str(7), Department = r.Str(8),
        PhotoPath = r.Str(9), Room = r.Str(10), LastTested = r.Date(11), CurrentStatus = r.Str(12),
        Notes = r.Str(13), Owner = r.Str(14), ReferenceModelID = r.Int(15), TestIntervalMonths = r.Int(16),
        ManufactureDate = r.Date(17), ServiceStatus = r.Str(18), StatusRead = (true, r.Str(18)), InstallDate = r.Date(19), AcceptanceTestDate = r.Date(20),
        SoftwareVersion = r.Str(21), Location = r.Str(22), ServiceContact = r.Str(23), ServiceContract = r.Str(24),
        RetiredDate = r.Date(25), RetiredReason = r.Str(26), ReplacedByUnitID = r.Int(27),
        WarrantyEndDate = r.Date(28), ServiceContractEndDate = r.Date(29), Features = r.Str(30),
        DetectorSerial = r.Str(31), TubeSerial = r.Str(32), MergedIntoID = r.Int(33), MergedDate = r.Date(34)
    };

    private static (string, object?)[] UnitParameters(Units u) =>
    [
        ("$SiteID", u.SiteID), ("$Modality", u.Modality), ("$Make", u.Make), ("$Model", u.Model),
        ("$SerialNumber", u.SerialNumber), ("$ModelNumber", u.ModelNumber), ("$LocalID", u.LocalID),
        ("$Department", u.Department), ("$Photopath", u.PhotoPath), ("$Room", u.Room),
        ("$LastTested", u.LastTested), ("$CurrentStatus", u.CurrentStatus), ("$Notes", u.Notes),
        ("$Owner", u.Owner), ("$ReferenceModelID", u.ReferenceModelID), ("$TestIntervalMonths", u.TestIntervalMonths),
        ("$ManufactureDate", Day(u.ManufactureDate)),
        ("$ServiceStatus", UnitServiceStatus.ToStored(u.ServiceStatus)), ("$InstallDate", Day(u.InstallDate)),
        ("$AcceptanceTestDate", Day(u.AcceptanceTestDate)), ("$SoftwareVersion", u.SoftwareVersion), ("$Location", u.Location),
        ("$ServiceContact", u.ServiceContact), ("$ServiceContract", u.ServiceContract),
        ("$WarrantyEndDate", Day(u.WarrantyEndDate)), ("$ServiceContractEndDate", Day(u.ServiceContractEndDate)), ("$Features", u.Features),
        ("$DetectorSerial", u.DetectorSerial), ("$TubeSerial", u.TubeSerial),
        ("$ID", u.id)
    ];

    /// <summary>
    /// Adds a unit unless one with the same serial number exists. Sets the unit's id and returns true
    /// when it was added.
    /// </summary>
    public static bool AddUnit(Units? unit)
    {
        if (unit == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = AddUnit(transaction, unit);
        transaction.Commit();
        return added;
    }

    /// <summary><see cref="AddUnit(Units?)"/> inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static bool AddUnit(SqliteTransaction transaction, Units unit)
    {
        var id = Db.Insert(transaction, """
                                           INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, ModelNumber, LocalID, Department, Photopath, Room, LastTested, CurrentStatus, Notes, Owner, ReferenceModelID, TestIntervalMonths, ManufactureDate, ServiceStatus, InstallDate, AcceptanceTestDate, SoftwareVersion, Location, ServiceContact, ServiceContract, WarrantyEndDate, ServiceContractEndDate, Features, DetectorSerial, TubeSerial)
                                           SELECT $SiteID, $Modality, $Make, $Model, $SerialNumber, $ModelNumber, $LocalID, $Department, $Photopath, $Room, $LastTested, $CurrentStatus, $Notes, $Owner, $ReferenceModelID, $TestIntervalMonths, $ManufactureDate, $ServiceStatus, $InstallDate, $AcceptanceTestDate, $SoftwareVersion, $Location, $ServiceContact, $ServiceContract, $WarrantyEndDate, $ServiceContractEndDate, $Features, $DetectorSerial, $TubeSerial
                                           WHERE NOT EXISTS (SELECT 1 FROM Units WHERE SerialNumber = $SerialNumber AND MergedIntoID IS NULL)
                                           """, UnitParameters(unit));
        var added = id > 0;   // 0: a unit with that serial number was already there, nothing inserted
        if (added)
        {
            unit.id = (int)id;
            AuditTrail.Record(transaction, UnitEntity, Text(unit.id), AuditTrail.Created, null, null,
                $"{UnitName(unit)}, {AuditTrail.UnitLabel(transaction, unit.id.Value)}, site {SiteName(transaction, unit.SiteID)}");
        }

        return added;
    }

    /// <summary><see cref="EditUnit(Units?)"/> inside the caller's transaction (the caller has checked the account may edit).</summary>
    internal static bool EditUnit(SqliteTransaction transaction, Units unit)
    {
        var before = unit.id is { } id
            ? Db.Query(transaction, $"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", id)).FirstOrDefault()
            : null;
        if (before is not null && unit.StatusRead is { Known: true } read && UnitServiceStatus.ToStored(read.Value) == UnitServiceStatus.ToStored(unit.ServiceStatus))
            unit.ServiceStatus = before.ServiceStatus;   // the save did not change it: what staff answered meanwhile stays (Q76)
        var parameters = UnitParameters(unit);
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE ID = $ID AND SerialNumber IS NOT $SerialNumber", parameters) > 0
            && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM Units WHERE SerialNumber = $SerialNumber AND ID <> $ID AND MergedIntoID IS NULL", parameters) > 0)
            return false;
        Db.Execute(transaction, """
                                UPDATE Units
                                SET SiteID = $SiteID, Modality = $Modality, Make = $Make, Model = $Model, SerialNumber = $SerialNumber,
                                    ModelNumber = $ModelNumber, LocalID = $LocalID, Department = $Department, Photopath = $Photopath,
                                    Room = $Room, Notes = $Notes, Owner = $Owner, ReferenceModelID = $ReferenceModelID,
                                    TestIntervalMonths = $TestIntervalMonths, ManufactureDate = $ManufactureDate,
                                    ServiceStatus = $ServiceStatus, InstallDate = $InstallDate, AcceptanceTestDate = $AcceptanceTestDate,
                                    SoftwareVersion = $SoftwareVersion, Location = $Location, ServiceContact = $ServiceContact,
                                    ServiceContract = $ServiceContract, WarrantyEndDate = $WarrantyEndDate,
                                    ServiceContractEndDate = $ServiceContractEndDate, Features = $Features,
                                    DetectorSerial = $DetectorSerial, TubeSerial = $TubeSerial
                                WHERE ID = $ID
                                """, parameters);
        // A unit moved to another site takes its clinical protocols along, off the old site's library.
        if (before is not null && unit.id is { } movedId && unit.SiteID is { } newSite && before.SiteID != newSite)
        {
            ClinicalProtocols.MoveUnitToSite(transaction, movedId, newSite);
            FloorMaps.FloorMapManager.DeleteForUnit(transaction, movedId);   // the old site's floor map no longer holds it
            if (MergedLinks.UidOf(transaction, "Units", movedId) is { } movedUid) MergedLinks.Forget(transaction, "Units", movedUid, ["SiteID"]);
            RecordMerges.MoveMergedUnits(transaction);   // the duplicates merged into it go along (D361)
        }
        if (before is not null)
            AuditTrail.RecordChanges(transaction, UnitEntity, (unit.id ?? 0).ToString(CultureInfo.InvariantCulture), new (string, string?, string?)[]
            {
                ("Site", SiteName(transaction, before.SiteID), SiteName(transaction, unit.SiteID)),
                ("Modality", before.Modality, unit.Modality),
                ("Make", before.Make, unit.Make),
                ("Model", before.Model, unit.Model),
                ("SerialNumber", before.SerialNumber, unit.SerialNumber),
                ("ModelNumber", before.ModelNumber, unit.ModelNumber),
                ("LocalID", before.LocalID, unit.LocalID),
                ("Department", before.Department, unit.Department),
                ("Photopath", before.PhotoPath, unit.PhotoPath),
                ("Room", before.Room, unit.Room),
                ("Notes", before.Notes, unit.Notes),
                ("Owner", before.Owner, unit.Owner),
                ("ReferenceModel", ReferenceModelName(transaction, before.ReferenceModelID), ReferenceModelName(transaction, unit.ReferenceModelID)),
                ("TestIntervalMonths", before.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture), unit.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture)),
                ("ManufactureDate", before.ManufactureDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), unit.ManufactureDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("ServiceStatus", UnitServiceStatus.ToStored(before.ServiceStatus), UnitServiceStatus.ToStored(unit.ServiceStatus)),
                ("InstallDate", Day(before.InstallDate), Day(unit.InstallDate)),
                ("AcceptanceTestDate", Day(before.AcceptanceTestDate), Day(unit.AcceptanceTestDate)),
                ("SoftwareVersion", before.SoftwareVersion, unit.SoftwareVersion),
                ("DetectorSerial", before.DetectorSerial, unit.DetectorSerial),
                ("TubeSerial", before.TubeSerial, unit.TubeSerial),
                ("Location", before.Location, unit.Location),
                ("ServiceContact", before.ServiceContact, unit.ServiceContact),
                ("ServiceContract", before.ServiceContract, unit.ServiceContract),
                ("WarrantyEndDate", Day(before.WarrantyEndDate), Day(unit.WarrantyEndDate)),
                ("ServiceContractEndDate", Day(before.ServiceContractEndDate), Day(unit.ServiceContractEndDate)),
                ("Features", Testing.UnitFeatures.Text(before.Features, before.Modality), Testing.UnitFeatures.Text(unit.Features, unit.Modality)),
            });
        return true;
    }

    /// <summary>
    /// Saves a unit's changes. Returns false, and changes nothing, when the serial number CHANGES to one another unit
    /// uses (compared as <see cref="AddUnit"/> compares it). Units that already share a serial number stay editable.
    /// </summary>
    public static bool EditUnit(Units? unit)
    {
        if (unit == null) return false;
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        if (!EditUnit(transaction, unit)) return false;
        transaction.Commit();
        unit.StatusRead = (true, unit.ServiceStatus);
        return true;
    }

    /// <summary>
    /// Deletes the unit with its reports, unsigned test sessions and results, follow-ups, QC checks and records, image
    /// series, shielding designs and unsigned verifications, and removes it from dose reports, all in one transaction.
    /// Refused while the unit has signed test sessions or signed shielding verifications (board decision D-6): they are
    /// the permanent record of what was measured. Every record removed with the unit gets the same Deleted audit row its
    /// own delete writes (WP-03d, M03-1).
    /// </summary>
    public static void DeleteUnit(int? unitId)
    {
        if (unitId == null) return;
        ClientAccess.EnsureCanEdit();
        var id = unitId.Value;
        var afterCommit = new List<Action>();   // file and folder clean-up, only once the delete is committed
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);

        var rows = Db.Query(transaction, "SELECT Make, Model, SerialNumber FROM Units WHERE ID = $id",
            r => (Make: r.Str(0), Model: r.Str(1), Serial: r.Str(2)), ("$id", id));
        var label = AuditTrail.UnitLabel(transaction, id);
        EnsureUnitDeletable(transaction, id, label);
        // ADM.16: a unit's delete takes its tests along, so it needs Delete Tests when it has any.
        if (!Permissions.Allows(Permission.DeleteTests) && Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id", ("$id", id)) > 0)
            throw new UnauthorizedAccessException(Permissions.DeleteRefusal);
        UnitReportManager.DeleteReportsForUnit(transaction, id, afterCommit);
        ServiceCalls.DeleteForUnit(transaction, id);
        ClinicalProtocols.DeleteForUnit(transaction, id);
        ProtocolReviews.DeleteForUnit(transaction, id);
        ReferenceComponents.DeleteForUnit(transaction, id);
        ShieldingManager.DeleteDesignsForUnit(transaction, id, afterCommit);
        Imaging.ImageSeriesManager.DeleteForUnit(transaction, id, afterCommit);
        var verificationIds = Shielding.ShieldingVerificationManager.DeleteForUnit(transaction, id);
        afterCommit.Add(() => Services.VerificationPhotoStore.DeleteFolders(verificationIds));

        foreach (var sessionId in Db.Query(transaction, "SELECT ID FROM TestSessions WHERE UnitID = $id", r => r.GetInt32(0), ("$id", id)))
            Testing.TestManager.DeleteSession(transaction, sessionId);
        Qc.QualityControl.DeleteForUnit(transaction, id);
        Testing.TestIssues.DeleteForUnit(transaction, id);   // follow-ups raised on the unit itself (Q21)
        foreach (var reportId in Db.Query(transaction, "SELECT ReportID FROM DoseReportUnits WHERE UnitID = $id", r => r.GetInt32(0), ("$id", id)))
            AuditTrail.Record(transaction, "DoseReport", Text(reportId), AuditTrail.Changed, "Unit removed", label, null);
        Db.Execute(transaction, "DELETE FROM DoseReportUnits WHERE UnitID = $id", ("$id", id));
        Dosimetry.DoseMonitoringStudies.DeleteForUnit(transaction, id);
        Dosimetry.MammoExams.DeleteForUnit(transaction, id);   // B5.17
        MrProtocolLibrary.DeleteForUnit(transaction, id);   // B5.19
        Dosimetry.CenteringAudit.DeleteForUnit(transaction, id);   // B5.21
        Testing.ContractSpecs.DeleteForUnit(transaction, id);   // B5.27
        Dosimetry.DisplayFactors.DeleteForUnit(transaction, id);   // its KAP and Ka,r display factors (B3.07)
        Dosimetry.DoseExplainers.DeleteForUnit(transaction, id);   // its patient dose page (B3.09)
        Simulation.SimulatedUnitManager.ForgetUnit(transaction, id);   // a simulated unit based on it keeps its SourceLabel
        FloorMaps.FloorMapManager.DeleteForUnit(transaction, id);   // its marker on a floor map
        Money.ReplacementPlans.DeleteForUnit(transaction, id);   // its end of support and replace-by year (Q94)
        UnitNotes.DeleteFor(transaction, id);   // its pinned notes and comments (SWS.03)
        UnitDownMarks.DeleteForUnit(transaction, id);   // the site's down marks (Q76)
        UnitDowntime.DeleteForUnit(transaction, id);   // its downtime periods (B3.06)
        Records.RecordTags.DeleteAll(transaction, Records.SiteUnitTags.UnitEntity, id);   // its tags (Q70)
        Db.Execute(transaction, "DELETE FROM Units WHERE ID = $id", ("$id", id));
        CalendarTaskRepository.ClearDanglingLinks(transaction);   // tasks linked to the unit or its follow-ups stay, without the link
        var name = rows.Count == 0 ? label : $"{string.Join(" ", new[] { rows[0].Make, rows[0].Model }.Where(t => !string.IsNullOrWhiteSpace(t)))}, {label}";
        AuditTrail.Record(transaction, UnitEntity, Text(id), AuditTrail.Deleted, "Unit", name, null);
        transaction.Commit();
        foreach (var action in afterCommit) action();
    }

    private const string SiteEntity = "Site";
    private const string UnitEntity = "Unit";

    private static string Text(int? id) => (id ?? 0).ToString(CultureInfo.InvariantCulture);

    private static string UnitName(Units unit) =>
        string.Join(" ", new[] { unit.Make, unit.Model }.Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>A site's name for audit text (never its row ID).</summary>
    private static string? SiteName(SqliteTransaction transaction, int? siteId) =>
        siteId is { } id && Db.Query(transaction, "SELECT SiteName FROM Sites WHERE ID = $id", r => r.Str(0), ("$id", id)) is [var name, ..]
            ? name
            : null;

    /// <summary>A reference model's make and model for audit text (never its row ID).</summary>
    private static string? ReferenceModelName(SqliteTransaction transaction, int? modelId) =>
        modelId is { } id && Db.Query(transaction, "SELECT Make || ' ' || Model FROM ReferenceUnitModels WHERE ID = $id", r => r.Str(0), ("$id", id)) is [var name, ..]
            ? name
            : null;

    /// <summary>Creates and upgrades every table (see <see cref="DatabaseSchema"/>).</summary>
    public static void createTables() => DatabaseSchema.EnsureCreated();
}
