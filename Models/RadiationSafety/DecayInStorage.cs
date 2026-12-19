using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.RadiationSafety;

/// <summary>Where a waste container stands: held for decay, ready to survey, surveyed and releasable, held back by its survey, or disposed of.</summary>
public enum DecayState { Holding, ReadyToSurvey, Releasable, AboveBackground, Disposed }

/// <summary>One container of radioactive waste held for decay at a client site (B3.16).</summary>
public sealed record DecayItem(int Id, int SiteId, string Label, string Nuclide, DateTime SealedDate, int HoldHalfLives, DateTime? SurveyDate, string? Instrument,
    double? Background, double? Surface, string ReadingUnit, string? SurveyedBy, DateTime? DisposedDate, bool LabelsRemoved, string? Notes);

/// <summary>
/// The decay-in-storage log of a client site (B3.16; table <c>DecayStorageItems</c>, synced, staff only), after 10 CFR 35.92 and the record of
/// 10 CFR 35.2092.
/// <para>
/// 10 CFR 35.92(a): byproduct material with a physical half-life of 120 days or less may be held for decay and disposed of without regard to its
/// radioactivity when (1) a survey at the container's surface, with a survey meter on its most sensitive scale and nothing shielding it, cannot tell it
/// from the background, and (2) the radiation labels are removed or obliterated (except on material that will be managed as biomedical waste in
/// containers). The record (35.2092, kept 3 years) holds the day of disposal, the survey instrument, the background, the surface reading of each
/// container and who surveyed.
/// </para>
/// <para>
/// The rule sets no holding time. The planning day here is <see cref="DefaultHoldHalfLives"/> half-lives after the container was sealed (the rule
/// before the 2002 revision of Part 35, still common practice); the person may change it per container. Releasable means the surface reading is not
/// above the background read on the same meter; the survey decides, not the date. Half-lives come from the radionuclide table (<see cref="RadionuclideDataService"/>).
/// </para>
/// </summary>
public static class DecayInStorage
{
    public const string Table = "DecayStorageItems", Entity = "DecayStorageItem";

    /// <summary>10 CFR 35.92(a): decay-in-storage is for a physical half-life of 120 days or less.</summary>
    public const double MaxHalfLifeDays = 120;

    /// <summary>The planning hold: 10 half-lives (the pre-2002 10 CFR 35.92 rule, kept as practice).</summary>
    public const int DefaultHoldHalfLives = 10;

    public static readonly IReadOnlyList<string> ReadingUnits = NmSurveys.AreaUnits.Concat([NmSurveys.CpmUnit]).ToList();

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DecayStorageItems (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   SiteID  INTEGER NOT NULL,
                                   Label  TEXT NOT NULL,
                                   Nuclide  TEXT NOT NULL,
                                   SealedDate  TEXT NOT NULL,
                                   HoldHalfLives  INTEGER NOT NULL DEFAULT 10,
                                   SurveyDate  TEXT,
                                   Instrument  TEXT,
                                   Background  REAL,
                                   SurfaceReading  REAL,
                                   ReadingUnit  TEXT,
                                   SurveyedBy  TEXT,
                                   DisposedDate  TEXT,
                                   LabelsRemoved  INTEGER NOT NULL DEFAULT 0,
                                   Notes  TEXT);
                               CREATE INDEX IF NOT EXISTS IX_DecayStorageItems_Site ON DecayStorageItems(SiteID, SealedDate);
                               """);
    }

    private const string Columns = "ID, SiteID, Label, Nuclide, SealedDate, HoldHalfLives, SurveyDate, Instrument, Background, SurfaceReading, ReadingUnit, SurveyedBy, DisposedDate, LabelsRemoved, Notes";

    private static DecayItem Read(SqliteDataReader r) => new(r.Int(0) ?? 0, r.Int(1) ?? 0, r.Str(2) ?? "", r.Str(3) ?? "", r.Date(4) ?? DateTime.MinValue, r.Int(5) ?? DefaultHoldHalfLives,
        r.Date(6), r.Str(7), r.Real(8), r.Real(9), r.Str(10) ?? ReadingUnits[0], r.Str(11), r.Date(12), (r.Int(13) ?? 0) != 0, r.Str(14));

    public static List<DecayItem> ForSites(IReadOnlySet<int>? sites)
    {
        ClientAccess.EnsureCanEdit();
        return Db.Query($"SELECT {Columns} FROM DecayStorageItems ORDER BY (DisposedDate IS NOT NULL), SealedDate, ID", Read).Where(i => sites is null || sites.Contains(i.SiteId)).ToList();
    }

    public static DecayItem? Get(int id) => Db.QueryFirst($"SELECT {Columns} FROM DecayStorageItems WHERE ID = $id", Read, ("$id", id));

    /// <summary>The nuclide's half-life in hours from the radionuclide table, or null when it is not there.</summary>
    public static double? HalfLifeHours(string? nuclide) => RadionuclideDataService.Get(nuclide) is { HalfLifeHours: > 0 } n ? n.HalfLifeHours : null;

    /// <summary>The day the planning hold ends (pure): sealed + half-lives × half-life, rounded up to the next whole day.</summary>
    public static DateTime HoldUntil(DateTime sealedDate, double halfLifeHours, int halfLives) =>
        sealedDate.Date.AddDays(Math.Ceiling(halfLifeHours * halfLives / 24));

    /// <summary>The fraction of the activity left after the hold (pure): 2^−n (10 half-lives leave about 0.1 %).</summary>
    public static double FractionLeft(int halfLives) => Math.Pow(2, -halfLives);

    /// <summary>The container's surface reading cannot be told from the background on the same meter (pure).</summary>
    public static bool AtBackground(double background, double surface) => surface <= background;

    /// <summary>Where a container stands on <paramref name="today"/> (pure).</summary>
    public static DecayState State(DecayItem item, double? halfLifeHours, DateTime today)
    {
        if (item.DisposedDate is not null) return DecayState.Disposed;
        if (item.SurveyDate is not null && item.Background is { } bg && item.Surface is { } surface)
            return AtBackground(bg, surface) ? DecayState.Releasable : DecayState.AboveBackground;
        if (halfLifeHours is { } h && today.Date >= HoldUntil(item.SealedDate, h, item.HoldHalfLives)) return DecayState.ReadyToSurvey;
        return DecayState.Holding;
    }

    public static string? Problem(string? label, string? nuclide, DateTime? sealedDate, int halfLives)
    {
        if (string.IsNullOrWhiteSpace(label)) return "Give the container a label (the number on its tag).";
        if (string.IsNullOrWhiteSpace(nuclide)) return "Choose the nuclide.";
        // 10 CFR 35.92(a): only byproduct material with a physical half-life of 120 days or less; a nuclide whose half-life isn't known can't be shown to qualify.
        if (HalfLifeHours(nuclide) is not { } h)
            return $"{nuclide.Trim()} isn't in the radionuclide table, so its half-life can't be checked against the 120-day limit of 10 CFR 35.92. Choose a nuclide from the list.";
        if (h / 24 > MaxHalfLifeDays)
            return $"{nuclide.Trim()} has a half-life over {MaxHalfLifeDays:0} days: 10 CFR 35.92 decay-in-storage is for 120 days or less. Dispose of it another way.";
        if (sealedDate is null) return "Enter the day the container was sealed.";
        if (sealedDate.Value.Date > DateTime.Today) return "The sealed day can't be in the future.";
        if (halfLives is < 1 or > 30) return "Hold for 1 to 30 half-lives.";
        return null;
    }

    public static int Save(int id, int siteId, string label, string nuclide, DateTime? sealedDate, int halfLives, string? notes)
    {
        if (Problem(label, nuclide, sealedDate, halfLives) is { } problem) throw new ArgumentException(problem);
        if (id != 0 && Get(id) is { } item)
        {
            if (item.DisposedDate is not null) throw new InvalidOperationException("That container was disposed of: its record is kept as it is (10 CFR 35.2092).");
            if (item.SurveyDate is { } surveyed && sealedDate!.Value.Date > surveyed.Date) throw new ArgumentException("The sealed day can't be after the release survey.");
        }

        return SafetyStore.Save(Table, Entity, id,
        [
            ("SiteID", siteId), ("Label", label.Trim()), ("Nuclide", nuclide.Trim()), ("SealedDate", sealedDate!.Value.ToIsoDay()), ("HoldHalfLives", halfLives), ("Notes", notes.NullIfBlank())
        ], $"{label.Trim()}, {nuclide.Trim()}");
    }

    public static string? SurveyProblem(DateTime? date, string? instrument, double? background, double? surface)
    {
        if (date is null) return "Enter the day of the release survey.";
        if (date.Value.Date > DateTime.Today) return "A survey can't be dated in the future.";
        if (string.IsNullOrWhiteSpace(instrument)) return "Name the survey meter (10 CFR 35.2092 asks for it).";
        if (background is not >= 0 || surface is not >= 0) return "Type the background and the surface reading, both on the meter's most sensitive scale.";
        return null;
    }

    /// <summary>Records the release survey at the container's surface (10 CFR 35.92(a)(1)).</summary>
    public static void Survey(int id, DateTime? date, string? instrument, double? background, double? surface, string? unit, string? by)
    {
        if (SurveyProblem(date, instrument, background, surface) is { } problem) throw new ArgumentException(problem);
        ClientAccess.EnsureCanEdit();
        var item = Get(id) ?? throw new InvalidOperationException("That container no longer exists.");
        if (item.DisposedDate is not null) throw new InvalidOperationException("That container was disposed of: its survey stays as it is.");
        if (date!.Value.Date < item.SealedDate.Date) throw new ArgumentException("The release survey can't be before the day the container was sealed.");
        SafetyStore.Save(Table, Entity, id,
        [
            ("SurveyDate", date!.Value.ToIsoDay()), ("Instrument", instrument!.Trim()), ("Background", background), ("SurfaceReading", surface),
            ("ReadingUnit", ReadingUnits.Contains(unit) ? unit : ReadingUnits[0]), ("SurveyedBy", by.NullIfBlank() ?? GlobalConfig.currentUser?.DisplayName)
        ], $"Release survey {date:yyyy-MM-dd}: background {background}, surface {surface}");
    }

    /// <summary>Disposes of a surveyed container whose reading is at background, once its labels are removed (10 CFR 35.92(a)(2)).</summary>
    public static void Dispose(int id, DateTime day, bool labelsRemoved)
    {
        ClientAccess.EnsureCanEdit();
        var item = Get(id) ?? throw new InvalidOperationException("That container no longer exists.");
        if (item.DisposedDate is not null) throw new InvalidOperationException("That container was already disposed of.");
        if (item.Background is not { } bg || item.Surface is not { } surface || item.SurveyDate is null)
            throw new InvalidOperationException("Survey the container's surface first (10 CFR 35.92(a)(1)).");
        if (!AtBackground(bg, surface)) throw new InvalidOperationException("The surface reading is above background: hold the container longer and survey again.");
        if (!labelsRemoved) throw new InvalidOperationException("Remove or obliterate the radiation labels first (10 CFR 35.92(a)(2)).");
        if (day.Date < item.SurveyDate.Value.Date) throw new ArgumentException("Disposal can't be before the release survey.");
        if (day.Date > DateTime.Today) throw new ArgumentException("Disposal can't be dated in the future.");
        SafetyStore.Save(Table, Entity, id, [("DisposedDate", day.ToIsoDay()), ("LabelsRemoved", 1)], $"Disposed {day:yyyy-MM-dd}");
    }

    /// <summary>An administrator deletes a container not yet disposed of; a disposal record is kept (sync refuses its delete too).</summary>
    public static void Delete(int id)
    {
        if (Get(id) is { DisposedDate: not null }) throw new InvalidOperationException("A disposal record is kept for 3 years (10 CFR 35.2092): it can't be deleted.");
        SafetyStore.Delete(Table, Entity, id, "Only an administrator deletes a decay-in-storage record. It is kept for 3 years (10 CFR 35.2092).");
    }
}
