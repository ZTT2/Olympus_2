using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Compliance;

/// <summary>Where a badge dose stands against the investigation levels (Q45).</summary>
public enum BadgeLevel { Below, Level1, Level2 }

/// <summary>
/// The investigation levels for staff badge results (Q45): Level I and Level II as percentages of the annual limits, and the annual limits themselves. The start is the usual
/// 10 % and 30 % of the annual limits of the US rule for occupational dose (whole body 50 mSv, lens of the eye 150 mSv, skin and extremities 500 mSv a year), shown with
/// <see cref="Source"/>, which the administrator may change together with the numbers. A synced, administrator-only setting (<c>AppSettings['BadgeInvestigationLevels']</c>, JSON).
/// The levels judge one badge period at a time; the period's dose is never scaled to a year.
/// </summary>
public sealed record BadgeLevels(double Level1Percent, double Level2Percent, double WholeBodyAnnualMsv, double LensAnnualMsv, double SkinAnnualMsv, string Source)
{
    public const string Key = "BadgeInvestigationLevels";

    public const string DefaultSource = "Annual limits: US occupational dose limits (10 CFR 20.1201): whole body 50 mSv (5 rem), lens of the eye 150 mSv (15 rem), skin and extremities 500 mSv (50 rem). " +
                                        "Levels: 10 % (Level I) and 30 % (Level II) of the annual limit, the usual start of an ALARA programme (NRC Regulatory Guide 8.10). Your state's rules or your radiation safety officer may set others: change them here.";

    public static BadgeLevels Default { get; } = new(10, 30, 50, 150, 500, DefaultSource);

    /// <summary>The setting, the default for what is not set or not sound.</summary>
    public static BadgeLevels Current() => Parse(AppSettings.Get(Key));

    public static BadgeLevels Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Default;
        try
        {
            var read = JsonSerializer.Deserialize<BadgeLevels>(json, Options);
            return read is not null && Problem(read) is null ? read : Default;
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static string? Problem(BadgeLevels levels) =>
        !(levels.Level1Percent > 0 && levels.Level1Percent <= 100) || !(levels.Level2Percent > 0 && levels.Level2Percent <= 100) ? "A level is a percentage from above 0 to 100."
        : levels.Level2Percent < levels.Level1Percent ? "Level II can't be lower than Level I."
        : !(levels.WholeBodyAnnualMsv > 0) || !(levels.LensAnnualMsv > 0) || !(levels.SkinAnnualMsv > 0) || levels.WholeBodyAnnualMsv > 100000 || levels.LensAnnualMsv > 100000 || levels.SkinAnnualMsv > 100000
            ? "An annual limit is a dose above 0 mSv."
        : levels.Source.Length > 1000 ? "Keep the source to 1000 characters." : null;

    public static void Save(BadgeLevels levels)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the investigation levels.");
        if (Problem(levels) is { } problem) throw new ArgumentException(problem);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, Key);
        var text = JsonSerializer.Serialize(levels with { Source = levels.Source.Trim() });
        if (before == text) return;
        AppSettings.Set(transaction, Key, text);
        AuditTrail.Record(transaction, "Setting", Key, AuditTrail.Changed, Key, before is null ? "(default)" : "(changed)", "(changed)");
        transaction.Commit();
    }

    /// <summary>The level a dose reaches: Level II from its percentage of the limit, Level I from its percentage. A dose at the level counts as reaching it.</summary>
    public BadgeLevel Judge(double? dose, double annualLimitMsv)
    {
        if (dose is not { } d || annualLimitMsv <= 0) return BadgeLevel.Below;
        if (d >= annualLimitMsv * Level2Percent / 100) return BadgeLevel.Level2;
        return d >= annualLimitMsv * Level1Percent / 100 ? BadgeLevel.Level1 : BadgeLevel.Below;
    }

    /// <summary>The highest level of the three doses of one result.</summary>
    public BadgeLevel Judge(double? deep, double? shallow, double? lens)
    {
        var worst = new[] { Judge(deep, WholeBodyAnnualMsv), Judge(shallow, SkinAnnualMsv), Judge(lens, LensAnnualMsv) };
        return worst.Max();
    }

    public string LevelsText => $"Level I {Level1Percent.ToString("0.##", CultureInfo.CurrentCulture)} % and Level II {Level2Percent.ToString("0.##", CultureInfo.CurrentCulture)} % of the annual limit " +
                                $"(whole body {WholeBodyAnnualMsv:0.##} mSv, lens {LensAnnualMsv:0.##} mSv, skin {SkinAnnualMsv:0.##} mSv)";
}
