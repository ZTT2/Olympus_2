using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Planning;

/// <summary>A public holiday of the practice (Q14). <see cref="IsLoaded"/>: it came from the holiday service; else an administrator typed it.</summary>
public sealed record PublicHoliday(int Id, DateTime Day, string Name, string Region, bool IsLoaded, bool IsOff);

/// <summary>One holiday as the holiday service gives it; <see cref="Counties"/> null means the whole country.</summary>
public sealed record LoadedHoliday(DateTime Day, string Name, IReadOnlyList<string>? Counties, bool IsPublic);

/// <summary>
/// The practice's public holidays (table <c>PublicHolidays</c>, synced, staff only, written by administrators only): loaded for the
/// practice's region by <c>HolidayService</c> and kept here, so they work offline, or typed by hand. Region, day and name are the natural
/// key: of two computers that load the same year, the second one's rows go when they sync. A loaded holiday that an administrator
/// removes is kept with IsOff, so the next load does not bring it back; one that is edited is kept the same way, and the edit is a row
/// of its own.
/// </summary>
public static partial class PublicHolidays
{
    public const string Entity = "PublicHoliday", Table = "PublicHolidays";
    public const string EnabledKey = "PublicHolidaysEnabled", RegionKey = "PublicHolidayRegion";
    public const int MaxNameLength = 100;
    private const string Nager = "Nager", Manual = "Manual";
    private const string AdminMessage = "Only administrators can change the public holidays.";

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS PublicHolidays (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Day  TEXT NOT NULL,
                                   Name  TEXT NOT NULL,
                                   Region  TEXT NOT NULL DEFAULT '',
                                   Source  TEXT NOT NULL,
                                   IsOff  INTEGER NOT NULL DEFAULT 0);
                               CREATE INDEX IF NOT EXISTS IX_PublicHolidays_Day ON PublicHolidays(Day);
                               """);
    }

    // ------------------------------------------------------------------ the setting

    /// <summary>Whether holidays load from the internet for the practice's region. Off until an administrator turns it on.</summary>
    public static bool LoadsFromInternet => AppSettings.Get(EnabledKey) == "1";

    /// <summary>The region: a country ("US") or a country and state or province ("US-CO"); empty until chosen.</summary>
    public static string Region => AppSettings.Get(RegionKey) ?? string.Empty;

    [GeneratedRegex("^[A-Z]{2}(-[A-Z0-9]{1,3})?$")]
    private static partial Regex RegionPattern();

    /// <summary>"US-CO" for a typed " us-co "; null when it is not a country, or a country and a state code.</summary>
    public static string? CleanRegion(string? text)
    {
        var region = text?.Trim().ToUpperInvariant().Replace(' ', '-');
        return region is not null && RegionPattern().IsMatch(region) ? region : null;
    }

    public static string CountryOf(string region) => region.Length >= 2 ? region[..2] : region;

    public const string RegionProblem = "Enter a country code, such as US, or a country and state, such as US-CO.";

    /// <summary>Saves the switch and the region (administrators; audited).</summary>
    public static void SaveSettings(bool enabled, string region)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        var clean = region.Trim().Length == 0 ? string.Empty : CleanRegion(region) ?? throw new ArgumentException(RegionProblem);
        if (enabled && clean.Length == 0) throw new ArgumentException(RegionProblem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = (On: AppSettings.Get(transaction, EnabledKey) == "1" ? "On" : "Off", Region: AppSettings.Get(transaction, RegionKey));
        AppSettings.Set(transaction, EnabledKey, enabled ? "1" : "0");
        AppSettings.Set(transaction, RegionKey, clean);
        AuditTrail.RecordChanges(transaction, Entity, "Settings", new (string, string?, string?)[]
        {
            ("Load from the internet", before.On, enabled ? "On" : "Off"), ("Region", before.Region, clean)
        });
        transaction.Commit();
    }

    // ------------------------------------------------------------------ reading

    /// <summary>The holidays in force between two days (removed ones left out), by day: the names joined when a day has two.</summary>
    public static Dictionary<DateTime, string> Between(DateTime from, DateTime to) =>
        All(from, to).Where(h => !h.IsOff).GroupBy(h => h.Day.Date)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(h => h.Name).Distinct(StringComparer.CurrentCultureIgnoreCase)));

    /// <summary>The holidays between two days, the removed ones too (the administrators' list): those of the practice's region and the typed ones.</summary>
    public static List<PublicHoliday> All(DateTime from, DateTime to) =>
        Db.Query("""
                 SELECT ID, Day, Name, Region, Source, IsOff FROM PublicHolidays
                 WHERE Day >= $from AND Day <= $to AND (Region = '' OR Region = $region) ORDER BY Day, Name
                 """,
            r => new PublicHoliday(r.Int(0) ?? 0, r.Date(1) ?? DateTime.MinValue, r.Str(2) ?? "", r.Str(3) ?? "", r.Str(4) == Nager, r.Int(5) == 1),
            ("$from", from.ToIsoDay()), ("$to", to.ToIsoDay()), ("$region", Region));

    /// <summary>Whether the holidays of a year were loaded for a region.</summary>
    public static bool IsLoaded(int year, string region) =>
        Db.Query("SELECT 1 FROM PublicHolidays WHERE Source = $s AND Region = $r AND Day >= $from AND Day <= $to LIMIT 1", _ => true,
            ("$s", Nager), ("$r", region), ("$from", new DateTime(year, 1, 1).ToIsoDay()), ("$to", new DateTime(year, 12, 31).ToIsoDay())).Count > 0;

    // ------------------------------------------------------------------ writing (administrators)

    /// <summary>The holidays of <paramref name="loaded"/> that apply in <paramref name="region"/>: the country's, and its state's when the region names one.</summary>
    public static List<LoadedHoliday> ForRegion(IEnumerable<LoadedHoliday> loaded, string region) =>
        loaded.Where(h => h.IsPublic && (h.Counties is null || h.Counties.Contains(region, StringComparer.OrdinalIgnoreCase)))
            .DistinctBy(h => (h.Day.Date, h.Name.Trim().ToUpperInvariant())).ToList();


    /// <summary>Adds the loaded holidays this database does not know yet, in one transaction; nothing that is there changes. Returns how many were added.</summary>
    public static int Store(string region, IEnumerable<LoadedHoliday> loaded)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var added = 0;
        foreach (var h in ForRegion(loaded, region))
        {
            var name = h.Name.Trim();
            if (name.Length is 0 or > MaxNameLength) continue;
            added += Db.Execute(transaction, """
                                             INSERT INTO PublicHolidays (Day, Name, Region, Source, IsOff)
                                             SELECT $d, $n, $r, $s, 0
                                             WHERE NOT EXISTS (SELECT 1 FROM PublicHolidays WHERE Region = $r AND Day = $d AND Name = $n COLLATE NOCASE)
                                             """, ("$d", h.Day.ToIsoDay()), ("$n", name), ("$r", region), ("$s", Nager));
        }

        if (added > 0) AuditTrail.Record(transaction, Entity, "Settings", AuditTrail.Changed, "Loaded", null, $"{added.Plural("public holiday")} for {region}");
        transaction.Commit();
        return added;
    }

    public static string? Problem(DateTime? day, string? name) =>
        day is null ? "Choose the day."
        : string.IsNullOrWhiteSpace(name) ? "Enter the holiday's name."
        : name.Trim().Length > MaxNameLength ? $"Keep the name to {MaxNameLength} characters."
        : null;

    /// <summary>Adds (<paramref name="id"/> 0) or changes a holiday by hand.</summary>
    public static int Save(int id, DateTime day, string name)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        if (Problem(day, name) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var text = name.Trim();
        var old = Db.Query(transaction, "SELECT Day, Name, Region, Source FROM PublicHolidays WHERE ID = $id",
            r => (Day: r.Str(0), Name: r.Str(1), Region: r.Str(2), Source: r.Str(3)), ("$id", id));
        if (id != 0 && old.Count == 0) throw new InvalidOperationException("That holiday no longer exists.");
        var region = id == 0 ? string.Empty : old[0].Region ?? string.Empty;
        if (Db.ScalarLong(transaction, "SELECT COUNT(*) FROM PublicHolidays WHERE ID <> $id AND Region = $r AND Day = $d AND Name = $n COLLATE NOCASE",
                ("$id", id), ("$r", region), ("$d", day.ToIsoDay()), ("$n", text)) > 0)
            throw new InvalidOperationException("That holiday is in the list already.");
        if (id == 0)
        {
            id = (int)Db.Insert(transaction, "INSERT INTO PublicHolidays (Day, Name, Region, Source, IsOff) VALUES ($d, $n, '', $s, 0)",
                ("$d", day.ToIsoDay()), ("$n", text), ("$s", Manual));
            AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Holiday", null, $"{day.ToIsoDay()} {text}");
        }
        else
        {
            if (old[0].Source == Nager && (old[0].Day != day.ToIsoDay() || old[0].Name != text))
            {
                // The loaded day stays, switched off: the next load finds it and does not add it again.
                Db.Execute(transaction, "UPDATE PublicHolidays SET IsOff = 1 WHERE ID = $id", ("$id", id));
                id = (int)Db.Insert(transaction, "INSERT INTO PublicHolidays (Day, Name, Region, Source, IsOff) VALUES ($d, $n, $r, $s, 0)",
                    ("$d", day.ToIsoDay()), ("$n", text), ("$r", region), ("$s", Manual));
            }
            else Db.Execute(transaction, "UPDATE PublicHolidays SET Day = $d, Name = $n WHERE ID = $id", ("$d", day.ToIsoDay()), ("$n", text), ("$id", id));
            AuditTrail.RecordChanges(transaction, Entity, Key(id), new (string, string?, string?)[] { ("Holiday", $"{old[0].Day} {old[0].Name}", $"{day.ToIsoDay()} {text}") });
        }

        transaction.Commit();
        return id;
    }

    /// <summary>Takes a holiday out: a typed one is deleted, a loaded one is kept switched off so a load does not bring it back.</summary>
    public static void Remove(int id)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var old = Db.Query(transaction, "SELECT Day, Name, Source FROM PublicHolidays WHERE ID = $id", r => (Text: $"{r.Str(0)} {r.Str(1)}", Source: r.Str(2)), ("$id", id));
        if (old.Count == 0) return;
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Deleted, "Holiday", old[0].Text, null);
        Db.Execute(transaction, old[0].Source == Nager ? "UPDATE PublicHolidays SET IsOff = 1 WHERE ID = $id" : "DELETE FROM PublicHolidays WHERE ID = $id", ("$id", id));
        transaction.Commit();
    }

    /// <summary>Puts a removed loaded holiday back.</summary>
    public static void Restore(int id)
    {
        ClientAccess.EnsureAdministrator(AdminMessage);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var text = Db.Query(transaction, "SELECT Day, Name FROM PublicHolidays WHERE ID = $id AND IsOff = 1", r => $"{r.Str(0)} {r.Str(1)}", ("$id", id)).FirstOrDefault();
        if (text is null) return;
        Db.Execute(transaction, "UPDATE PublicHolidays SET IsOff = 0 WHERE ID = $id", ("$id", id));
        AuditTrail.Record(transaction, Entity, Key(id), AuditTrail.Created, "Holiday", null, text);
        transaction.Commit();
    }

    private static string Key(int id) => id.ToString(CultureInfo.InvariantCulture);
}
