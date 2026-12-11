using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// The level quantity of an exam type (glossary): the one result of a dose report that is compared with the exam type's
/// notification levels and drawn on the Dosimetry charts, in the unit the levels are set in. The stored results are in
/// mGy (or mGy·cm); <see cref="Factor"/> turns them into <see cref="Unit"/> (Fluoroscopy is shown in Gy).
/// </summary>
public sealed record DoseLevelQuantity(string ExamType, string Name, string Unit, double Factor, IReadOnlyList<string> ResultKeys)
{
    /// <summary>"Estimated skin dose (Gy)": the label of the levels field and of the chart's axis.</summary>
    public string Label => $"{Name} ({Unit})";

    /// <summary>The report's value of this quantity in <see cref="Unit"/>, or null when the report has none.</summary>
    public double? ValueOf(DoseReport report)
    {
        foreach (var key in ResultKeys)
            if (report.Results.TryGetValue(key, out var v) && v is { } x && double.IsFinite(x))
                return x * Factor;
        return null;
    }

    /// <summary>"1.8 Gy": a value with three significant figures and the unit.</summary>
    public string Format(double value) => $"{DoseWorksheet.F(value)} {Unit}";

    /// <summary>"1 Gy": a notification level as it was set (up to six significant figures) and the unit.</summary>
    public string FormatLevel(double level) => $"{level.ToString("G6", CultureInfo.CurrentCulture)} {Unit}";
}

/// <summary>How a report stands against its exam type's notification levels when the page is shown (the notification-levels decision).</summary>
public enum DoseLevelState
{
    /// <summary>The exam type has no notification level set.</summary>
    NoLevelSet,

    /// <summary>The report has no value of the level quantity (an incomplete or older report).</summary>
    NoValue,

    /// <summary>Below the lowest level.</summary>
    Below,

    /// <summary>At or above one level or more; <see cref="DoseLevelCheck.Level"/> is the highest one reached.</summary>
    Above
}

/// <summary>A report checked against the levels: the state, the level it is named by, and the text the page shows.</summary>
public sealed record DoseLevelCheck(DoseLevelState State, double? Value, double? Level, DoseLevelQuantity Quantity)
{
    public bool IsAbove => State == DoseLevelState.Above;

    /// <summary>The site whose own levels were used (DOS.11), or null for the practice's levels.</summary>
    public string? SiteLevelsOf { get; init; }

    /// <summary>The pill's tooltip: <see cref="ChipText"/> and whose levels it was checked against ("Above 1 Gy · Cedar Ridge's own level").</summary>
    public string Tip => SiteLevelsOf is { } site && State is DoseLevelState.Above or DoseLevelState.Below
        ? $"{ChipText} · {site}'s own level"
        : ChipText;

    /// <summary>The level as text ("1 Gy"), or null.</summary>
    public string? LevelText => Level is { } l ? Quantity.FormatLevel(l) : null;

    /// <summary>The short text of the list's Level column and the detail pane's chip.</summary>
    public string ChipText => State switch
    {
        DoseLevelState.Above => $"Above {LevelText}",
        DoseLevelState.Below => $"Below {LevelText}",
        DoseLevelState.NoValue => "No result",
        _ => "No level set"
    };

    /// <summary>The sentence of the detail pane's results.</summary>
    public string Sentence => State switch
    {
        DoseLevelState.Above => $"Above the {LevelText} notification level.",
        DoseLevelState.Below => $"Below the {LevelText} notification level.",
        DoseLevelState.NoValue => $"No {Quantity.Name.ToLowerInvariant()} on this report to compare with the notification levels.",
        _ => $"No notification level set for {Quantity.ExamType}."
    };
}

/// <summary>
/// The practice's dose notification levels (glossary: notification level; the notification-levels decision): practice-wide settings, one list per
/// exam type, set in Administration › Practice by an administrator and empty by default. A report is checked against the
/// levels in force when it is shown; its stored values never change. Table <c>DoseNotificationLevels</c>, one row per exam
/// type, the levels in the level quantity's unit as "; "-joined invariant numbers, lowest first. Never called the
/// "substantial radiation dose level" (an NCRP 168 term with fixed values).
/// </summary>
public static partial class DoseNotificationLevels
{
    /// <summary>The audit entity of an exam type's levels (the entity ID is the exam type), field <see cref="AuditField"/>.</summary>
    public const string AuditEntity = "DoseNotificationLevel";

    public const string AuditField = "Levels";

    /// <summary>At most this many levels per exam type.</summary>
    public const int MaxLevels = 5;

    public const string AdminMessage = "Only an administrator can change the dose notification levels.";

    /// <summary>The level quantity of each exam type, in <see cref="DoseReport.ExamTypes"/> order.</summary>
    public static readonly IReadOnlyList<DoseLevelQuantity> Quantities = new[]
    {
        new DoseLevelQuantity(DoseReport.Radiography, "Entrance surface dose", "mGy", 1, new[] { DoseWorksheet.EsdTotal, DoseWorksheet.EsdPerExposure }),
        new DoseLevelQuantity(DoseReport.Fluoroscopy, "Estimated skin dose", "Gy", 0.001, new[] { DoseWorksheet.SkinDose }),
        new DoseLevelQuantity(DoseReport.Ct, "Dose-length product", "mGy·cm", 1, new[] { DoseWorksheet.Dlp }),
        new DoseLevelQuantity(DoseReport.Fetal, "Fetal dose", "mGy", 1, new[] { DoseWorksheet.FetalDose })
    };

    /// <summary>The level quantity of an exam type (Radiography's for an unknown one).</summary>
    public static DoseLevelQuantity QuantityFor(string? examType) =>
        Quantities.FirstOrDefault(q => string.Equals(q.ExamType, examType, StringComparison.OrdinalIgnoreCase)) ?? Quantities[0];

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseNotificationLevels (
                                   ExamType  TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
                                   Levels  TEXT NOT NULL);
                               """);
        CreateSiteTable(connection);
    }

    /// <summary>Every exam type's levels, lowest first (an empty list when none is set).</summary>
    public static Dictionary<string, IReadOnlyList<double>> GetAll()
    {
        var result = DoseReport.ExamTypes.ToDictionary(t => t, _ => (IReadOnlyList<double>)Array.Empty<double>(), StringComparer.OrdinalIgnoreCase);
        foreach (var (type, text) in Db.Query("SELECT ExamType, Levels FROM DoseNotificationLevels", r => (r.Str(0) ?? string.Empty, r.Str(1))))
            if (result.ContainsKey(type)) result[type] = ParseStored(text);
        return result;
    }

    /// <summary>
    /// Sets an exam type's levels (an empty list removes them). Administrators only; the change is audited under
    /// <see cref="AuditEntity"/> keyed by the exam type, field <see cref="AuditField"/>, old and new as stored.
    /// </summary>
    public static void Set(string examType, IReadOnlyList<double> levels)
    {
        ClientAccess.EnsureCanEdit();
        ClientAccess.EnsureAdministrator(AdminMessage);
        var type = DoseReport.ExamTypes.FirstOrDefault(t => string.Equals(t, examType, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException("Choose an exam type.", nameof(examType));
        if (Problem(levels) is { } problem) throw new ArgumentException(problem, nameof(levels));
        var after = Store(levels);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = Db.Query(transaction, "SELECT Levels FROM DoseNotificationLevels WHERE ExamType = $t", r => r.Str(0), ("$t", type))
            .FirstOrDefault() ?? string.Empty;
        Db.Execute(transaction, """
                                INSERT INTO DoseNotificationLevels (ExamType, Levels, Uid) VALUES ($t, $l, $uid)
                                ON CONFLICT(ExamType) DO UPDATE SET Levels = excluded.Levels
                                """, ("$t", type), ("$l", after), ("$uid", SyncStore.NotificationLevelsUid(type)));
        AuditTrail.RecordChanges(transaction, AuditEntity, type, new (string, string?, string?)[]
        {
            (AuditField, before.NullIfBlank(), after.NullIfBlank())
        });
        transaction.Commit();
    }

    /// <summary>Why these levels can't be saved, or null: positive, finite, different from each other, at most <see cref="MaxLevels"/>.</summary>
    public static string? Problem(IReadOnlyList<double> levels)
    {
        if (levels.Count > MaxLevels) return $"Enter at most {MaxLevels} levels.";
        if (levels.Any(l => !double.IsFinite(l) || l <= 0)) return "Each level is a number above 0.";
        if (levels.Distinct().Count() != levels.Count) return "Enter each level once.";
        return null;
    }

    /// <summary>
    /// Reads levels as typed ("1; 3; 5", commas or spaces also separate them when they can't be decimal commas), in the
    /// current culture, then with a point. Sorted lowest first; null with <paramref name="problem"/> set when one isn't a number.
    /// </summary>
    public static IReadOnlyList<double>? ParseTyped(string? text, out string? problem)
    {
        problem = null;
        var separators = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == "," ? new[] { ';', ' ' } : new[] { ';', ',', ' ' };
        var levels = new List<double>();
        foreach (var part in (text ?? string.Empty).Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!DoseWorksheet.TryNumber(part, out var v))
            {
                problem = $"'{part}' is not a number.";
                return null;
            }

            levels.Add(v);
        }

        levels.Sort();
        problem = Problem(levels);
        return problem is null ? levels : null;
    }

    /// <summary>The levels as the Administration field shows them ("1; 3; 5"), current culture.</summary>
    public static string Display(IEnumerable<double> levels) =>
        string.Join("; ", levels.Select(l => l.ToString("G6", CultureInfo.CurrentCulture)));

    /// <summary>How a report stands against <paramref name="levels"/> (its exam type's, lowest first).</summary>
    public static DoseLevelCheck Check(DoseReport report, IReadOnlyList<double>? levels)
    {
        var quantity = QuantityFor(report.ExamType);
        var value = quantity.ValueOf(report);
        if (levels is not { Count: > 0 }) return new DoseLevelCheck(DoseLevelState.NoLevelSet, value, null, quantity);
        if (value is not { } v) return new DoseLevelCheck(DoseLevelState.NoValue, null, null, quantity);
        // Compared as shown (three significant figures), so a value shown as "1.00 Gy" is never "below 1 Gy".
        var shown = double.Parse(DoseWorksheet.F(v), NumberStyles.Float, CultureInfo.CurrentCulture);
        var reached = levels.Where(l => shown >= l).ToList();
        return reached.Count > 0
            ? new DoseLevelCheck(DoseLevelState.Above, v, reached.Max(), quantity)
            : new DoseLevelCheck(DoseLevelState.Below, v, levels.Min(), quantity);
    }

    private static string Store(IEnumerable<double> levels) =>
        string.Join("; ", levels.OrderBy(l => l).Select(l => l.ToString("R", CultureInfo.InvariantCulture)));

    private static IReadOnlyList<double> ParseStored(string? text) =>
        (text ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN)
        .Where(v => double.IsFinite(v) && v > 0).Distinct().OrderBy(v => v).ToList();
}
