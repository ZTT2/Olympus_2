using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>What a column of an imported spreadsheet fills (Import Sites and Units…); <see cref="Ignore"/> fills nothing.</summary>
public enum ImportField
{
    Ignore,
    SiteId,
    SiteName,
    Facility,
    Shortcode,
    Address,
    City,
    State,
    Zip,
    ContactName,
    ContactEmail,
    ContactPhone,
    LocalId,
    Modality,
    Make,
    Model,
    SerialNumber,
    Room,
    InstallDate,
    TestInterval,
    LastTested
}

/// <summary>A field a column can be mapped to: its label in the Columns step and the header names that map to it on their own.</summary>
public sealed record ImportFieldInfo(ImportField Field, string Label, params string[] Headers)
{
    public override string ToString() => Label;
}

/// <summary>What importing a row does to its site or unit.</summary>
public enum ImportAction { Create, Update, NoChange }

/// <summary>A site's values from one row; blank cells are null (they never clear a stored value).</summary>
public sealed record ImportSiteValues(string? Name, string? Address, string? City, string? State, string? Zip)
{
    public string? Facility { get; init; }
    public string? Shortcode { get; init; }
}

/// <summary>A unit's values from one row; blank cells are null (they never clear a stored value).</summary>
public sealed record ImportUnitValues(
    string SerialNumber, string? LocalId, string? Modality, string? Make, string? Model, string? Room,
    DateTime? InstallDate, int? TestIntervalMonths, DateTime? LastTested);

/// <summary>A point of contact from one row (added to the site unless it already has a contact of that name).</summary>
public sealed record ImportContactValues(string Name, string? Email, string? Phone);

/// <summary>One data row of the file in the Preview step: what it will do, or why it is skipped.</summary>
public sealed class ImportRow
{
    /// <summary>The row's line in the spreadsheet (the header is line 1).</summary>
    public int RowNumber { get; init; }

    /// <summary>The existing site the row belongs to; null for a site the import creates (by <see cref="ImportSiteValues.Name"/>).</summary>
    public int? ExistingSiteId { get; init; }

    public ImportSiteValues Site { get; init; } = new(null, null, null, null, null);
    public ImportAction SiteAction { get; init; }

    /// <summary>The unit's values; null for a row with only site columns filled.</summary>
    public ImportUnitValues? Unit { get; init; }

    public int? ExistingUnitId { get; init; }
    public ImportAction UnitAction { get; init; }
    public ImportContactValues? Contact { get; init; }
    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    /// <summary>An updated unit's changes, field by field ("Room: Room 4 to Room 6", EQM.10); empty otherwise.</summary>
    public IReadOnlyList<string> UnitChanges { get; init; } = Array.Empty<string>();

    /// <summary>The changes in one line for the preview ("Room: Room 4 to Room 6 · Make: GE to Siemens").</summary>
    public string ChangesText => IsSkipped ? string.Empty : string.Join(" · ", UnitChanges);

    public bool HasChanges => ChangesText.Length > 0;

    public bool IsSkipped => Problems.Count > 0;
    public string SiteText { get; init; } = string.Empty;
    public string UnitText { get; init; } = string.Empty;
    public string ProblemsText => string.Join(" ", Problems);

    /// <summary>"Skip", "No change", or what it creates and updates ("New site, new unit", "Update unit").</summary>
    public string ActionText
    {
        get
        {
            if (IsSkipped) return "Skip";
            var parts = new List<string>();
            if (SiteAction == ImportAction.Create) parts.Add("New site");
            else if (SiteAction == ImportAction.Update) parts.Add("Update site");
            if (Unit is not null && UnitAction == ImportAction.Create) parts.Add(parts.Count == 0 ? "New unit" : "new unit");
            else if (Unit is not null && UnitAction == ImportAction.Update) parts.Add(parts.Count == 0 ? "Update unit" : "update unit");
            return parts.Count == 0 ? "No change" : string.Join(", ", parts);
        }
    }

    /// <summary>True when importing the row writes something.</summary>
    public bool Changes => !IsSkipped && (SiteAction != ImportAction.NoChange || (Unit is not null && UnitAction != ImportAction.NoChange));
}

/// <summary>The rows of a file checked against the database: what Import will do.</summary>
public sealed record ImportPlan(IReadOnlyList<ImportRow> Rows)
{
    public int NewSites => Rows.Count(r => !r.IsSkipped && r.SiteAction == ImportAction.Create);
    public int NewUnits => Rows.Count(r => !r.IsSkipped && r.Unit is not null && r.UnitAction == ImportAction.Create);
    public int UpdatedUnits => Rows.Count(r => !r.IsSkipped && r.Unit is not null && r.UnitAction == ImportAction.Update);
    public int UpdatedSites => Rows.Where(r => !r.IsSkipped && r.SiteAction == ImportAction.Update).Select(r => r.ExistingSiteId).Distinct().Count();
    public int Skipped => Rows.Count(r => r.IsSkipped);
    public int Unchanged => Rows.Count(r => !r.IsSkipped && !r.Changes);
    public bool HasChanges => Rows.Any(r => r.Changes);

    /// <summary>"2 new sites · 5 new units · 1 unit updated · 3 skipped".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (NewSites > 0) parts.Add($"{NewSites.Plural("new site")}");
            if (UpdatedSites > 0) parts.Add($"{UpdatedSites.Plural("site")} updated");
            if (NewUnits > 0) parts.Add($"{NewUnits.Plural("new unit")}");
            if (UpdatedUnits > 0) parts.Add($"{UpdatedUnits.Plural("unit")} updated");
            if (Unchanged > 0) parts.Add($"{Unchanged} unchanged");
            if (Skipped > 0) parts.Add($"{Skipped} skipped");
            return parts.Count == 0 ? "Nothing to import" : string.Join(" · ", parts);
        }
    }
}

/// <summary>What the database holds that an import is checked against (<see cref="EquipmentImport.Plan"/>).</summary>
public sealed record ImportExisting(IReadOnlyList<Sites> Sites, IReadOnlyList<Units> Units, Func<int, IReadOnlyCollection<string>> ContactNames);

/// <summary>
/// Import Sites and Units…: maps a spreadsheet's columns to site and unit fields (<see cref="GuessMapping"/>) and checks each
/// row against the database (<see cref="Plan"/>). Sites are matched by Site ID, then by name; units by serial number. Blank
/// cells never clear a stored value. <see cref="EquipmentManager.Import"/> writes the plan in one transaction. The layout of
/// the units export (<see cref="CsvWriter.UnitList"/>) maps on its own and imports back unchanged. Pure apart from nothing:
/// the database is read by the caller into <see cref="ImportExisting"/>.
/// </summary>
public static class EquipmentImport
{
    public static readonly IReadOnlyList<ImportFieldInfo> Fields = new ImportFieldInfo[]
    {
        new(ImportField.Ignore, "(don't import)"),
        new(ImportField.SiteId, "Site ID", "siteid"),
        new(ImportField.SiteName, "Site name", "site", "sitename", "hospital", "clinic"),
        new(ImportField.Facility, "Parent facility", "facility", "facilityname", "parentfacility", "organization", "healthsystem"),
        new(ImportField.Shortcode, "Shortcode", "shortcode", "sitecode", "code"),
        new(ImportField.Address, "Address", "address", "addressline1", "address1", "street", "streetaddress"),
        new(ImportField.City, "City", "city", "town"),
        new(ImportField.State, "State", "state", "province", "region"),
        new(ImportField.Zip, "ZIP", "zip", "zipcode", "postcode", "postalcode"),
        new(ImportField.ContactName, "Contact name", "contact", "contactname", "pointofcontact", "primarycontact"),
        new(ImportField.ContactEmail, "Contact email", "email", "contactemail", "emailaddress"),
        new(ImportField.ContactPhone, "Contact phone", "phone", "contactphone", "telephone", "phonenumber"),
        new(ImportField.LocalId, "Local ID (unit name)", "localid", "unit", "unitname", "name", "assettag", "asset", "assetnumber"),
        new(ImportField.Modality, "Modality", "modality", "unittype", "equipmenttype", "type"),
        new(ImportField.Make, "Make", "make", "manufacturer", "vendor", "mfr"),
        new(ImportField.Model, "Model", "model", "modelname"),
        new(ImportField.SerialNumber, "Serial number", "serialnumber", "serial", "serialno", "sn"),
        new(ImportField.Room, "Room", "room", "roomnumber", "roomno"),
        new(ImportField.InstallDate, "Install date", "installdate", "installed", "installationdate", "dateinstalled"),
        new(ImportField.TestInterval, "Test interval (months)", "testinterval", "testintervalmonths", "interval", "intervalmonths",
            "nextdueintervalmonths"),
        new(ImportField.LastTested, "Last tested", "lasttested", "lasttestdate", "lasttesteddate", "datelasttested"),
    };

    public static ImportFieldInfo Info(ImportField field) => Fields.First(f => f.Field == field);

    /// <summary>The field each column maps to by its header name; each field goes to the first column that names it.</summary>
    public static List<ImportField> GuessMapping(IReadOnlyList<string> headers)
    {
        var used = new HashSet<ImportField>();
        var mapping = new List<ImportField>();
        foreach (var header in headers)
        {
            var key = Key(header);
            var match = Fields.FirstOrDefault(f => f.Field != ImportField.Ignore && !used.Contains(f.Field) && f.Headers.Contains(key));
            var field = match?.Field ?? ImportField.Ignore;
            if (field != ImportField.Ignore) used.Add(field);
            mapping.Add(field);
        }
        return mapping;
    }

    /// <summary>Why a mapping can't be previewed (no site column, a field chosen twice), or null.</summary>
    public static string? MappingProblem(IReadOnlyList<ImportField> mapping)
    {
        if (!mapping.Contains(ImportField.SiteName) && !mapping.Contains(ImportField.SiteId))
            return "Choose the column with the site name (or the Site ID).";
        var twice = mapping.Where(f => f != ImportField.Ignore).GroupBy(f => f).FirstOrDefault(g => g.Count() > 1);
        return twice is null ? null : $"{Info(twice.Key).Label} is chosen for more than one column.";
    }

    /// <summary>Header text as compared with <see cref="ImportFieldInfo.Headers"/>: lower case letters and digits only.</summary>
    internal static string Key(string header) =>
        new string(header.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Checks every row of <paramref name="table"/> against <paramref name="existing"/>: what it will create or update, or why it is skipped.</summary>
    public static ImportPlan Plan(CsvTable table, IReadOnlyList<ImportField> mapping, ImportExisting existing)
    {
        var sitesById = existing.Sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        var sitesByName = existing.Sites.Where(s => !string.IsNullOrWhiteSpace(s.Name)).GroupBy(s => s.Name.Norm())
            .ToDictionary(g => g.Key, g => g.First());
        var unitsBySerial = existing.Units.Where(u => !string.IsNullOrWhiteSpace(u.SerialNumber)).GroupBy(u => u.SerialNumber.Norm())
            .ToDictionary(g => g.Key, g => g.First());
        var newSites = new HashSet<string>();                 // names of sites an earlier row creates
        var serialRows = new Dictionary<string, int>();      // serial number → the row that imports it
        var contactsAdded = new HashSet<(string Site, string Name)>();
        var rows = new List<ImportRow>();

        for (var index = 0; index < table.Rows.Count; index++)
        {
            var cells = table.Rows[index];
            string? Get(ImportField field)
            {
                var column = -1;
                for (var i = 0; i < mapping.Count; i++)
                    if (mapping[i] == field) { column = i; break; }
                return column < 0 ? null : CsvTable.Cell(cells, column).NullIfBlank();
            }

            var rowNumber = index + 2;
            var problems = new List<string>();
            var siteValues = new ImportSiteValues(Get(ImportField.SiteName), Get(ImportField.Address), Get(ImportField.City),
                Get(ImportField.State), Get(ImportField.Zip)) { Facility = Get(ImportField.Facility), Shortcode = Get(ImportField.Shortcode) };

            // ---- the site: by Site ID, then by name, else a new site of that name
            Sites? site = null;
            var siteIdText = Get(ImportField.SiteId);
            if (siteIdText is not null && int.TryParse(siteIdText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var siteId))
                sitesById.TryGetValue(siteId, out site);
            if (site is null && siteValues.Name is { } name) sitesByName.TryGetValue(name.Norm(), out site);
            if (site is null && siteValues.Name is null)
                problems.Add(siteIdText is null
                    ? "No site name."
                    : $"Site ID {siteIdText} is not a site here, and the row has no site name.");
            var siteKey = site?.Name.Norm() ?? siteValues.Name.Norm();
            var siteAction = site is null
                ? newSites.Contains(siteKey) ? ImportAction.NoChange : ImportAction.Create
                : SiteChanges(site, siteValues) ? ImportAction.Update : ImportAction.NoChange;

            // ---- the point of contact
            ImportContactValues? contact = null;
            if (Get(ImportField.ContactName) is { } contactName)
            {
                contact = new ImportContactValues(contactName, Get(ImportField.ContactEmail), Get(ImportField.ContactPhone));
                if (SiteContacts.Problem(new SiteContact { Name = contact.Name, Email = contact.Email, Phone = contact.Phone }) is { } problem)
                    problems.Add(problem);
                var known = site?.SiteID is { } sid && existing.ContactNames(sid).Any(n => n.Norm() == contactName.Norm());
                if (known || contactsAdded.Contains((siteKey, contactName.Norm()))) contact = null;
                else if (site is not null && siteAction == ImportAction.NoChange) siteAction = ImportAction.Update;
            }

            // ---- the unit, by serial number
            ImportUnitValues? unit = null;
            Units? existingUnit = null;
            var unitAction = ImportAction.NoChange;
            IReadOnlyList<string> unitChanges = [];
            var unitFields = new[]
            {
                ImportField.SerialNumber, ImportField.LocalId, ImportField.Modality, ImportField.Make, ImportField.Model, ImportField.Room,
                ImportField.InstallDate, ImportField.TestInterval, ImportField.LastTested
            };
            if (unitFields.Any(f => Get(f) is not null))
            {
                var serial = Get(ImportField.SerialNumber);
                var modality = Get(ImportField.Modality);
                var canonical = modality is null ? null : Modalities.All.FirstOrDefault(m => Modalities.Is(modality, m));
                if (modality is not null && canonical is null) problems.Add($"Unknown modality \"{modality}\".");
                var install = ParseDate(Get(ImportField.InstallDate), "Install date", problems);
                var lastTested = ParseDate(Get(ImportField.LastTested), "Last tested", problems);
                var interval = ParseInterval(Get(ImportField.TestInterval), problems);

                if (serial is null) problems.Add("No serial number (units are matched by serial number).");
                else
                {
                    if (serialRows.TryGetValue(serial.Norm(), out var other)) problems.Add($"Serial number {serial} is also on row {other}.");
                    unitsBySerial.TryGetValue(serial.Norm(), out existingUnit);
                    if (existingUnit is not null && (site is null || existingUnit.SiteID != site.SiteID))
                    {
                        var at = existingUnit.SiteID is { } s && sitesById.TryGetValue(s, out var owner) ? owner.Name : "another site";
                        problems.Add($"Serial number {serial} belongs to a unit at {at}.");
                    }
                    if (existingUnit is null)
                    {
                        // A new unit needs what the unit editor needs.
                        if (modality is null) problems.Add("No modality.");
                        if (Get(ImportField.Make) is null) problems.Add("No make.");
                        if (Get(ImportField.Model) is null) problems.Add("No model.");
                    }
                    unit = new ImportUnitValues(serial, Get(ImportField.LocalId), canonical, Get(ImportField.Make), Get(ImportField.Model),
                        Get(ImportField.Room), install, interval, lastTested);
                    unitAction = existingUnit is null ? ImportAction.Create
                        : UnitChanges(existingUnit, unit) ? ImportAction.Update : ImportAction.NoChange;
                    if (existingUnit is not null) unitChanges = UnitChangeList(existingUnit, unit);
                }
            }

            if (problems.Count == 0)
            {
                if (site is null) newSites.Add(siteKey);
                if (unit is not null) serialRows[unit.SerialNumber.Norm()] = rowNumber;
                if (contact is not null) contactsAdded.Add((siteKey, contact.Name.Norm()));
            }

            rows.Add(new ImportRow
            {
                RowNumber = rowNumber, ExistingSiteId = site?.SiteID, Site = siteValues with { Name = site?.Name ?? siteValues.Name },
                SiteAction = siteAction, Unit = unit, ExistingUnitId = existingUnit?.id, UnitAction = unitAction, Contact = contact,
                Problems = problems, UnitChanges = unitChanges,
                SiteText = site?.Name ?? siteValues.Name ?? "—",
                UnitText = unit is null ? "—" : UnitText(unit, existingUnit),
            });
        }

        return new ImportPlan(rows);
    }

    /// <summary>True when a filled cell differs from the stored site.</summary>
    private static bool SiteChanges(Sites site, ImportSiteValues v) =>
        Differs(site.AddressLine1, v.Address) || Differs(site.City, v.City) || Differs(site.State, v.State) || Differs(site.ZIP, v.Zip)
        || Differs(site.FacilityName, v.Facility) || Differs(site.Shortcode, v.Shortcode);

    /// <summary>A new site's shortcode when the file has none: the initials of its name, at most four ("North Clinic" → "NC").</summary>
    public static string ShortcodeFor(string name)
    {
        var initials = new string(name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.FirstOrDefault(char.IsLetterOrDigit)).Where(c => c != default).Take(4).Select(char.ToUpperInvariant).ToArray());
        return initials.Length == 0 ? "SITE" : initials;
    }

    /// <summary>True when a filled cell differs from the stored unit (Last tested only fills a unit that has none).</summary>
    internal static bool UnitChanges(Units unit, ImportUnitValues v) =>
        (v.Modality is not null && !Modalities.Is(unit.Modality, v.Modality))
        || Differs(unit.Make, v.Make) || Differs(unit.Model, v.Model) || Differs(unit.Room, v.Room) || Differs(unit.LocalID, v.LocalId)
        || (v.InstallDate is { } install && unit.InstallDate?.Date != install.Date)
        || (v.TestIntervalMonths is { } months && unit.TestIntervalMonths != months)
        || (v.LastTested is not null && unit.LastTested is null);

    private static bool Differs(string? stored, string? imported) => imported is not null && stored.Norm() != imported.Norm();

    /// <summary>
    /// What an update changes on the stored unit, field by field (EQM.10): "Room: Room 4 to Room 6", "Make: (none) to GE". The same
    /// fields <see cref="UnitChanges"/> compares; empty when nothing changes.
    /// </summary>
    public static IReadOnlyList<string> UnitChangeList(Units unit, ImportUnitValues v)
    {
        var list = new List<string>();
        static string Show(string? s) => string.IsNullOrWhiteSpace(s) ? "(none)" : s.Trim();
        static string Day(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "(none)";
        void Text(string label, string? stored, string? imported)
        {
            if (Differs(stored, imported)) list.Add($"{label}: {Show(stored)} to {Show(imported)}");
        }

        if (v.Modality is not null && !Modalities.Is(unit.Modality, v.Modality)) list.Add($"Modality: {Show(unit.Modality)} to {v.Modality}");
        Text("Make", unit.Make, v.Make);
        Text("Model", unit.Model, v.Model);
        Text("Room", unit.Room, v.Room);
        Text("Local ID", unit.LocalID, v.LocalId);
        if (v.InstallDate is { } install && unit.InstallDate?.Date != install.Date) list.Add($"Installed: {Day(unit.InstallDate)} to {Day(install)}");
        if (v.TestIntervalMonths is { } months && unit.TestIntervalMonths != months)
            list.Add($"Test interval: {(unit.TestIntervalMonths is { } m ? m.Plural("month") : "standard")} to {months.Plural("month")}");
        if (v.LastTested is not null && unit.LastTested is null) list.Add($"Last tested: (none) to {Day(v.LastTested)}");
        return list;
    }

    private static string UnitText(ImportUnitValues unit, Units? existing)
    {
        var device = string.Join(" ", new[] { unit.Make ?? existing?.Make, unit.Model ?? existing?.Model }.Where(t => !string.IsNullOrWhiteSpace(t)));
        var modality = unit.Modality ?? existing?.Modality;
        var text = string.Join(" · ", new[] { modality, device.NullIfBlank() }.Where(t => t is not null));
        return string.IsNullOrEmpty(text) ? $"S/N {unit.SerialNumber}" : $"{text} (S/N {unit.SerialNumber})";
    }

    private static readonly string[] DateFormats = { "yyyy-MM-dd", "yyyy/MM/dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm" };

    /// <summary>A date written as 2026-03-31 (the export's form) or as this computer writes dates; a problem when it is neither.</summary>
    internal static DateTime? ParseDate(string? text, string label, List<string> problems)
    {
        if (text is null) return null;
        if (DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact)) return exact.Date;
        if (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var local)) return local.Date;
        problems.Add($"{label} \"{text}\" is not a date.");
        return null;
    }

    /// <summary>Whole months from 1 to 120 ("12", "12 months"); a problem otherwise.</summary>
    internal static int? ParseInterval(string? text, List<string> problems)
    {
        if (text is null) return null;
        var match = Regex.Match(text, @"^\s*(\d{1,3})(\s*(months?|mo))?\s*$", RegexOptions.IgnoreCase);
        if (match.Success && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var months) && months is >= 1 and <= 120)
            return months;
        problems.Add($"Test interval \"{text}\" is not a number of months (1 to 120).");
        return null;
    }
}
