using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models;

/// <summary>What Import Sites and Units… wrote.</summary>
public sealed record ImportResult(int SitesCreated, int SitesUpdated, int UnitsCreated, int UnitsUpdated, int ContactsAdded, int RowsSkipped)
{
    /// <summary>"Imported 2 sites and 14 units (3 units updated)".</summary>
    public string Text
    {
        get
        {
            var parts = new List<string>();
            if (SitesCreated > 0) parts.Add($"{SitesCreated.Plural("new site")}");
            if (UnitsCreated > 0) parts.Add($"{UnitsCreated.Plural("new unit")}");
            if (SitesUpdated > 0) parts.Add($"{SitesUpdated.Plural("site")} updated");
            if (UnitsUpdated > 0) parts.Add($"{UnitsUpdated.Plural("unit")} updated");
            if (ContactsAdded > 0) parts.Add($"{ContactsAdded.Plural("contact")} added");
            var text = parts.Count == 0 ? "Nothing changed" : "Imported: " + string.Join(", ", parts);
            return RowsSkipped > 0 ? $"{text}. {RowsSkipped.Plural("row")} skipped." : text + ".";
        }
    }
}

public static partial class EquipmentManager
{
    /// <summary>
    /// Writes an import plan (<see cref="EquipmentImport.Plan"/>) in one transaction: new sites, site changes, points of contact,
    /// new units and unit changes, each audited as the same edit made by hand. Skipped and unchanged rows write nothing. Blank
    /// cells never clear a value; Last tested is written only on a unit that has none. Units are then linked to their reference
    /// models (<see cref="DatabaseSchema.LinkUnitsToReferenceModels"/>).
    /// </summary>
    public static ImportResult Import(ImportPlan plan)
    {
        ClientAccess.EnsureCanEdit();
        int sitesCreated = 0, unitsCreated = 0, unitsUpdated = 0, contactsAdded = 0;
        var sitesUpdated = new HashSet<int>();
        using (var connection = Db.Open())
        using (var transaction = Db.BeginWrite(connection))
        {
            var created = new Dictionary<string, int>();
            foreach (var row in plan.Rows.Where(r => r.Changes || (!r.IsSkipped && r.Contact is not null)))
            {
                int siteId;
                if (row.ExistingSiteId is { } existing) siteId = existing;
                else if (created.TryGetValue(row.Site.Name.Norm(), out var made)) siteId = made;
                else
                {
                    // The site editor asks for every address part; a file without them gives empty text (filled in later by hand).
                    var name = row.Site.Name!.Trim();
                    var site = new Sites
                    {
                        Name = name, FacilityName = row.Site.Facility ?? name, Shortcode = row.Site.Shortcode ?? EquipmentImport.ShortcodeFor(name),
                        AddressLine1 = row.Site.Address ?? "", City = row.Site.City ?? "", State = row.Site.State ?? "", ZIP = row.Site.Zip ?? ""
                    };
                    if (AddSite(transaction, site)) sitesCreated++;
                    else site.SiteID = Db.Query(transaction, "SELECT ID FROM Sites WHERE SiteName = $n ORDER BY MergedIntoID IS NOT NULL", r => r.Int(0), ("$n", site.Name)).First();
                    siteId = site.SiteID!.Value;
                    created[row.Site.Name.Norm()] = siteId;
                }

                if (row.ExistingSiteId is not null && row.SiteAction == ImportAction.Update && SiteOf(transaction, siteId) is { } stored)
                {
                    var before = stored.Clone();
                    stored.AddressLine1 = row.Site.Address ?? stored.AddressLine1;
                    stored.City = row.Site.City ?? stored.City;
                    stored.State = row.Site.State ?? stored.State;
                    stored.ZIP = row.Site.Zip ?? stored.ZIP;
                    stored.FacilityName = row.Site.Facility ?? stored.FacilityName;
                    stored.Shortcode = row.Site.Shortcode ?? stored.Shortcode;
                    if ((before.AddressLine1, before.City, before.State, before.ZIP, before.FacilityName, before.Shortcode)
                        != (stored.AddressLine1, stored.City, stored.State, stored.ZIP, stored.FacilityName, stored.Shortcode)
                        && EditSite(transaction, stored))
                        sitesUpdated.Add(siteId);
                }

                if (row.Contact is { } contact)
                {
                    var first = Db.ScalarLong(transaction, "SELECT COUNT(*) FROM SiteContacts WHERE SiteID = $s", ("$s", siteId)) == 0;
                    SiteContacts.Save(transaction, new SiteContact
                    {
                        SiteId = siteId, Name = contact.Name.Trim(), Email = contact.Email, Phone = contact.Phone, IsPrimary = first
                    });
                    contactsAdded++;
                }

                if (row.Unit is not { } values) continue;
                if (row.ExistingUnitId is { } unitId)
                {
                    if (row.UnitAction != ImportAction.Update || UnitOf(transaction, unitId) is not { } unit) continue;
                    if (values.Modality is not null && !Modalities.Is(unit.Modality, values.Modality)) unit.Modality = values.Modality;
                    unit.Make = values.Make ?? unit.Make;
                    unit.Model = values.Model ?? unit.Model;
                    unit.Room = values.Room ?? unit.Room;
                    unit.LocalID = values.LocalId ?? unit.LocalID;
                    unit.InstallDate = values.InstallDate ?? unit.InstallDate;
                    unit.TestIntervalMonths = values.TestIntervalMonths ?? unit.TestIntervalMonths;
                    if (!EditUnit(transaction, unit)) continue;
                    if (unit.LastTested is null && values.LastTested is { } tested)
                    {
                        Db.Execute(transaction, "UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", tested), ("$id", unitId));
                        AuditTrail.RecordChanges(transaction, UnitEntity, Text(unitId), new (string, string?, string?)[]
                        {
                            ("LastTested", null, Day(tested)),
                        });
                    }
                    unitsUpdated++;
                }
                else if (AddUnit(transaction, new Units
                         {
                             SiteID = siteId, SerialNumber = values.SerialNumber.Trim(), Modality = values.Modality, Make = values.Make,
                             Model = values.Model, Room = values.Room, LocalID = values.LocalId, InstallDate = values.InstallDate,
                             TestIntervalMonths = values.TestIntervalMonths, LastTested = values.LastTested
                         }))
                    unitsCreated++;
            }

            transaction.Commit();
        }

        if (unitsCreated + unitsUpdated > 0) DatabaseSchema.LinkUnitsToReferenceModels();
        return new ImportResult(sitesCreated, sitesUpdated.Count, unitsCreated, unitsUpdated, contactsAdded, plan.Skipped);
    }

    private static Sites? SiteOf(SqliteTransaction transaction, int siteId) =>
        Db.Query(transaction, $"SELECT {SiteColumns} FROM Sites WHERE ID = $id", ReadSite, ("$id", siteId)).FirstOrDefault();

    private static Units? UnitOf(SqliteTransaction transaction, int unitId) =>
        Db.Query(transaction, $"SELECT {UnitColumns} FROM Units WHERE ID = $id", ReadUnit, ("$id", unitId)).FirstOrDefault();
}
